using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Шары на экране: позиции из физики, вращение интегрируется по угловой скорости, чтобы номера и блики крутились.
    /// Забитый шар не пропадает сразу: из створа по дуге падает в лузу. В пирамиде лежит в сетке горкой с другими,
    /// пока его не выставят или не начнётся новая партия; в пуле после падения уходит из виду (как в чашку и дальше).
    /// </summary>
    public sealed class BallsView : MonoBehaviour
    {
        [Tooltip("Лаковый материал шаров (Complex Lit с прозрачным лаком); текстура у каждого шара своя.")]
        [SerializeField] private Material material;

        private Transform[] balls = new Transform[0];
        private float radius;
        // Где лежит забитый шар: луза и место в ней; места в лузе занимаются по очереди.
        private readonly Dictionary<int, (int pocket, int slot)> pocketed = new Dictionary<int, (int, int)>();
        private readonly int[] filled = new int[6];
        private ShotResult eventsOf;
        private readonly Dictionary<int, (double time, int pocket)> drops = new Dictionary<int, (double, int)>();
        private readonly Dictionary<int, double> flights = new Dictionary<int, double>();

        /// <summary>Сколько вылетевший шар летит и катится по полу после вылета, с.</summary>
        public const double FlightSeconds = 1.6;

        /// <summary>Насколько дольше показывать удар, чтобы вылетевший со стола шар успел упасть на пол.</summary>
        public static double Extra(ShotResult result)
        {
            double extra = 0;
            foreach (var e in result.Events)
                if (e.Type == ShotEventType.OffTable) extra = System.Math.Max(extra, e.Time + FlightSeconds - result.Duration);
            return extra;
        }

        public void Build(int count, double radius)
        {
            foreach (var b in balls)
                if (b != null) Destroy(b.gameObject);
            balls = new Transform[count];
            this.radius = (float)radius;
            ClearPockets();
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.GetComponent<MeshFilter>().sharedMesh = BallArt.Sphere();
                go.name = i == 0 ? "CueBall" : $"Ball{i}";
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * (float)(2 * radius);
                go.transform.localRotation = Random.rotation;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                balls[i] = go.transform;
            }
        }

        private MaterialPropertyBlock block;

        /// <summary>Раскраска набором шаров (скин); биток — шар 0.</summary>
        public void Paint(BallSet set)
        {
            colors = new Color[balls.Length];
            for (int i = 0; i < balls.Length; i++)
            {
                colors[i] = Color.white;
                var r = balls[i].GetComponent<MeshRenderer>();
                block ??= new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetTexture("_BaseMap", set.Balls[i]);
                r.SetPropertyBlock(block);
                Tint(i, colors[i]);
            }
        }

        /// <summary>Подсветка шара: красный — сюда нельзя, иначе свой цвет.</summary>
        public void Mark(int ball, bool bad) => Tint(ball, bad ? new Color(0.9f, 0.15f, 0.15f) : colors[ball]);

        public void ClearMarks()
        {
            for (int i = 0; i < colors.Length; i++) Tint(i, colors[i]);
        }

        private Color[] colors = new Color[0];

        private void Tint(int ball, Color color)
        {
            var r = balls[ball].GetComponent<MeshRenderer>();
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            r.SetPropertyBlock(block);
        }

        public void Show(IReadOnlyList<BallState> states)
        {
            bool all = true;
            for (int i = 0; i < balls.Length; i++) all &= states[i].InPlay;
            // Новая партия или расстановка с нуля — лузы пустые.
            if (all) ClearPockets();
            for (int i = 0; i < balls.Length; i++)
            {
                if (states[i].Motion == BallMotion.Pocketed)
                {
                    var (pocket, slot) = Slot(i, NearestPocket(states[i].Position));
                    balls[i].gameObject.SetActive(KeepInPockets);
                    balls[i].localPosition = Rest(pocket, slot);
                    continue;
                }
                if (states[i].InPlay) pocketed.Remove(i);
                Place(i, states[i]);
            }
        }

        /// <summary>Кадр повтора удара: состояние в момент time, поворот за dt по текущей угловой скорости.</summary>
        public void Play(ShotResult result, double time, float dt)
        {
            if (result != eventsOf)
            {
                eventsOf = result;
                drops.Clear();
                flights.Clear();
                foreach (var e in result.Events)
                {
                    if (e.Type == ShotEventType.Pocketed && !drops.ContainsKey(e.Ball)) drops[e.Ball] = (e.Time, e.Other);
                    if (e.Type == ShotEventType.OffTable && !flights.ContainsKey(e.Ball)) flights[e.Ball] = e.Time;
                }
            }
            for (int i = 0; i < balls.Length; i++)
            {
                var s = result.Sample(i, time);
                if (s.Motion == BallMotion.Pocketed && drops.TryGetValue(i, out var drop))
                {
                    Fall(i, result, drop.time, drop.pocket, time, dt);
                    continue;
                }
                if (s.Motion == BallMotion.OffTable && flights.TryGetValue(i, out double off))
                {
                    Fly(i, result, off, time, dt);
                    continue;
                }
                Place(i, s);
                // Физика правая с Z вверх, Unity левая с Y вверх: псевдовектор при отражении меняет знак.
                var w = -PhysicsSpace.ToUnity(s.AngularVelocity);
                float speed = w.magnitude;
                if (speed > 1e-4f) balls[i].localRotation = Quaternion.AngleAxis(speed * dt * Mathf.Rad2Deg, w / speed) * balls[i].localRotation;
            }
        }

        private void Place(int i, in BallState s)
        {
            balls[i].gameObject.SetActive(s.InPlay);
            if (s.InPlay) balls[i].localPosition = PhysicsSpace.ToUnity(s.Position);
        }

        // Падение в лузу: по горизонтали быстро к месту в лузе, по вертикали — с ускорением, как под силой тяжести.
        private void Fall(int i, ShotResult result, double dropTime, int pocket, double time, float dt)
        {
            var (_, slot) = Slot(i, pocket);
            var target = Rest(pocket, slot);
            var start = result.Sample(i, dropTime - 1e-6);
            var from = PhysicsSpace.ToUnity(start.Position);
            float depth = Mathf.Max(0.01f, from.y - target.y);
            float duration = Mathf.Sqrt(2 * depth / 9.81f) + 0.12f;
            float u = Mathf.Clamp01((float)(time - dropTime) / duration);
            float across = 1 - (1 - u) * (1 - u);
            balls[i].gameObject.SetActive(u < 1 || KeepInPockets);
            balls[i].localPosition = new Vector3(Mathf.Lerp(from.x, target.x, across), Mathf.Lerp(from.y, target.y, u * u), Mathf.Lerp(from.z, target.z, across));
            if (u >= 1) return;
            var w = -PhysicsSpace.ToUnity(start.AngularVelocity);
            float speed = w.magnitude;
            if (speed > 1e-4f) balls[i].localRotation = Quaternion.AngleAxis(speed * dt * Mathf.Rad2Deg, w / speed) * balls[i].localRotation;
        }

        // Вылет со стола: шар летит дальше по баллистике, падает на пол зала, пару раз подпрыгивает и катится.
        private void Fly(int i, ShotResult result, double offTime, double time, float dt)
        {
            var start = result.Sample(i, offTime - 1e-6);
            var p = PhysicsSpace.ToUnity(start.Position);
            var v = PhysicsSpace.ToUnity(start.Velocity);
            float floorY = -(float)Table.Spec.Frame.BedHeight + radius;
            // Шар не улетает сквозь стены зала: горизонтальная скорость не больше 2,2 м/с, дальше 1,2 м от поля — упор.
            var flat = new Vector2(v.x, v.z);
            if (flat.magnitude > 2.2f)
            {
                flat = flat.normalized * 2.2f;
                v.x = flat.x;
                v.z = flat.y;
            }
            float limitX = (float)Table.Spec.PlayLength / 2 + 1.2f, limitZ = (float)Table.Spec.PlayWidth / 2 + 1.2f;
            const float step = 1 / 240f;
            for (double t = 0; t < System.Math.Min(time - offTime, FlightSeconds); t += step)
            {
                v.y -= 9.81f * step;
                p += v * step;
                if (p.y < floorY)
                {
                    p.y = floorY;
                    v.y = -v.y * 0.35f;
                    v.x *= 0.8f;
                    v.z *= 0.8f;
                    if (v.y < 0.3f) v.y = 0;
                }
                if (Mathf.Abs(p.x) > limitX)
                {
                    p.x = Mathf.Sign(p.x) * limitX;
                    v.x = -v.x * 0.2f;
                }
                if (Mathf.Abs(p.z) > limitZ)
                {
                    p.z = Mathf.Sign(p.z) * limitZ;
                    v.z = -v.z * 0.2f;
                }
                if (p.y <= floorY + 1e-4f)
                {
                    v.x *= 1 - 1.5f * step;
                    v.z *= 1 - 1.5f * step;
                }
            }
            balls[i].gameObject.SetActive(true);
            balls[i].localPosition = p;
            float speed = new Vector2(v.x, v.z).magnitude;
            if (speed > 1e-3f) balls[i].localRotation = Quaternion.AngleAxis(speed / radius * dt * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, new Vector3(v.x, 0, v.z) / speed)) * balls[i].localRotation;
        }

        private (int pocket, int slot) Slot(int ball, int pocket)
        {
            if (pocketed.TryGetValue(ball, out var place)) return place;
            place = (pocket, filled[pocket]++);
            pocketed[ball] = place;
            return place;
        }

        private void ClearPockets()
        {
            pocketed.Clear();
            System.Array.Clear(filled, 0, filled.Length);
        }

        private TableView Table => table != null ? table : table = GetComponentInParent<TableView>();

        // Пирамида: забитые шары лежат в сетках; пул: после падения не видны.
        private bool KeepInPockets => Table.Spec.Id.StartsWith("pyramid");
        private TableView table;

        private int NearestPocket(Vec3 p)
        {
            var drops = Table.Shape.Geometry.Drops;
            int best = 0;
            double bestDistance = double.MaxValue;
            for (int k = 0; k < drops.Count; k++)
            {
                double d = ((drops[k].Start + drops[k].End) * 0.5 - p).Horizontal.Length;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = k;
                }
            }
            return best;
        }

        // Место в лузе: дно сетки (пирамида) или чашки (пул) под серединой проёма; шары ложатся по два в слой,
        // слой выше — поперёк нижнего.
        private Vector3 Rest(int pocket, int slot)
        {
            var opening = Table.Shape.Opening(pocket);
            var centre = Vector3.zero;
            foreach (var v in opening) centre += PhysicsSpace.ToUnity(v);
            centre /= opening.Length;
            var outward = new Vector3(centre.x, 0, centre.z).normalized;
            var side = Vector3.Cross(Vector3.up, outward);
            int layer = slot / 2;
            var across = layer % 2 == 0 ? side : outward;
            var offset = across * (radius * (slot % 2 == 0 ? 1f : -1f));
            return new Vector3(centre.x, Table.PocketBottom + radius * (1 + 1.6f * layer), centre.z) + offset + outward * (radius * 0.4f);
        }
    }
}
