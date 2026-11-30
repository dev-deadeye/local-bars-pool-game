using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LocalBarsPool.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Подсказка прицела (AimPreview): считает её в фоновом потоке и рисует линии по сукну и призрак битка в точке касания.
    /// </summary>
    public sealed class AimGuide
    {
        // Толщина растёт с удалением камеры, иначе сверху линию не видно.
        private const float WidthPerMetre = 0.002f, MinWidth = 0.0018f, MaxWidth = 0.008f;

        private readonly Transform root;
        private readonly double radius;
        private readonly Material cueLine, targetLine;
        private readonly Transform ghost;
        private readonly List<LineRenderer> lines = new List<LineRenderer>();
        private int used;
        // Фоновый расчёт: пока идёт один, новый не начинаем; generation отсекает результат, устаревший после Hide.
        private Task<AimPreview> pending;
        private (double heading, int cueBall) pendingKey, shownKey;
        private int generation, pendingGeneration;

        /// <summary>Подсказка, которая сейчас на экране (null — нет).</summary>
        public AimPreview Preview { get; private set; }

        public AimGuide(Transform parent, double ballRadius)
        {
            root = new GameObject("AimGuide").transform;
            root.SetParent(parent, false);
            radius = ballRadius;
            cueLine = Arrow.Transparent(new Color(1f, 1f, 1f, 0.7f));
            targetLine = Arrow.Transparent(new Color(1f, 0.85f, 0.2f, 0.6f));
            ghost = Ball("Ghost", new Color(1f, 1f, 1f, 0.22f));
        }

        /// <summary>
        /// Вызывать каждый кадр, пока игрок целится. Пересчитывает подсказку в фоне, когда сменилась линия прицела.
        /// simulator — отдельный экземпляр только для подсказки: он работает в другом потоке.
        /// </summary>
        public void Track(ShotSimulator simulator, IReadOnlyList<BallState> balls, int cueBall, double heading, CueSpec cue)
        {
            if (pending != null && pending.IsCompleted)
            {
                if (pending.IsFaulted) Debug.LogException(pending.Exception);
                else if (pendingGeneration == generation)
                {
                    Preview = pending.Result;
                    shownKey = pendingKey;
                    Draw(Preview, pendingKey.cueBall);
                }
                pending = null;
            }
            var key = (heading, cueBall);
            if (pending != null || (Preview != null && key.Equals(shownKey))) return;
            var position = balls.ToArray();
            pendingKey = key;
            pendingGeneration = generation;
            pending = Task.Run(() => AimPreview.Build(simulator, position, cueBall, heading, cue));
        }

        private void Draw(AimPreview preview, int cueBall)
        {
            used = 0;
            foreach (var path in preview.Paths)
            {
                var line = Line();
                line.sharedMaterial = path.Ball == cueBall ? cueLine : targetLine;
                line.positionCount = path.Points.Count;
                for (int i = 0; i < path.Points.Count; i++) line.SetPosition(i, OnCloth(path.Points[i]));
            }
            for (int i = used; i < lines.Count; i++) lines[i].gameObject.SetActive(false);
            Place(ghost, preview.Ghost);
        }

        public void Hide()
        {
            generation++;
            Preview = null;
            foreach (var line in lines) line.gameObject.SetActive(false);
            ghost.gameObject.SetActive(false);
        }

        /// <summary>Подстроить толщину линий под камеру.</summary>
        public void Fit(Camera view, Vector3 focus)
        {
            float width = Mathf.Clamp(Vector3.Distance(view.transform.position, root.TransformPoint(focus)) * WidthPerMetre, MinWidth, MaxWidth);
            foreach (var line in lines)
            {
                line.widthMultiplier = width;
                // Лента линии повёрнута к камере и при взгляде вдоль стола уходит краем в сукно: поднимаем на полширины.
                line.transform.localPosition = Vector3.up * (0.6f * width + 0.0005f);
            }
        }

        // Путь центра шара, опущенный на сукно.
        private Vector3 OnCloth(Vec3 p) => PhysicsSpace.ToUnity(new Vec3(p.X, p.Y, p.Z - radius));

        private void Place(Transform ball, Vec3? at)
        {
            ball.gameObject.SetActive(at.HasValue);
            if (at.HasValue) ball.localPosition = PhysicsSpace.ToUnity(at.Value);
        }

        private LineRenderer Line()
        {
            if (used == lines.Count)
            {
                var line = new GameObject("Line").AddComponent<LineRenderer>();
                line.transform.SetParent(root, false);
                line.useWorldSpace = false;
                line.numCapVertices = 2;
                line.numCornerVertices = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                lines.Add(line);
            }
            var next = lines[used++];
            next.gameObject.SetActive(true);
            return next;
        }

        private Transform Ball(string name, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.localScale = Vector3.one * (float)(2 * radius);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Arrow.Transparent(color);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(false);
            return go.transform;
        }
    }
}
