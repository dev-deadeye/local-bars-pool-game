using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Прицел и удар мышью, точка удара, наклон кия и камеры. О правилах ничего не знает:
    /// режим игры даёт позицию и биток (Begin) и получает удар (Struck).
    /// </summary>
    public sealed class AimControl : MonoBehaviour
    {
        [SerializeField] private CueView cue;
        [SerializeField] private CameraRig cameras;

        [Header("Управление")]
        [Tooltip("Радиан прицела на пиксель мыши; с Shift в 10 раз точнее.")]
        [SerializeField] private float aimPerPixel = 0.0025f;
        [Tooltip("Метров хода кия на пиксель движения мыши. Кий ходит ровно за рукой, скорость удара — скорость кия.")]
        [SerializeField] private float pullPerPixel = 0.0012f;
        [Tooltip("Градусов наклона камеры на пиксель движения мыши вверх-вниз.")]
        [SerializeField] private float pitchPerPixel = 0.12f;

        private const float MaxPull = 0.3f;
        private const double MaxOffset = 0.85, SpeedWindow = 0.06, FollowThrough = 0.12;

        private TableSpec spec;
        private IReadOnlyList<BallState> balls;
        private int cueBall;
        private double maxSpeed = 8;
        private double heading, elevation, minElevation, side, height, lookHeading;
        private double pull, strikeSpeed, strokeTime, sinceStrike = 10;
        private bool stroking, holding, presenting, clearanceDirty = true;
        private readonly List<(double time, double pull)> stroke = new List<(double, double)>();

        /// <summary>Можно целиться и бить. Иначе мышь только водит камерой.</summary>
        public bool Aiming { get; private set; }
        /// <summary>Ввод игрока: в меню и на паузе выключен (кий и камера дорисовываются, но мышь и клавиши не слушаем).</summary>
        public bool Interactive { get; set; } = true;
        /// <summary>Насколько отведён кий, 0..1 — для индикатора силы.</summary>
        public float Pull => (float)(pull / MaxPull);
        /// <summary>Если не пусто, удар запрещён, а эта строка — объяснение для игрока.</summary>
        public string Blocked { get; set; }
        /// <summary>Куда смотрит камера, пока шары катятся (физические координаты).</summary>
        public Vec3 Focus { get; set; }
        /// <summary>Линия прицела, рад. Кий с боковым винтом повёрнут относительно неё вокруг мостика.</summary>
        public double Heading => heading;
        public double Elevation => elevation;
        public double MinElevation => minElevation;
        public double Side => side;
        public double Height => height;
        public CameraRig Cameras => cameras;

        public event Action<ShotParams> Struck;

        public void Begin(TableSpec table, IReadOnlyList<BallState> position, int cue, double maxCueSpeed)
        {
            spec = table;
            balls = position;
            cueBall = cue;
            maxSpeed = maxCueSpeed;
            pull = 0;
            stroking = false;
            holding = false;
            presenting = false;
            clearanceDirty = true;
            Aiming = true;
            Focus = position[cue].Position;
        }

        /// <summary>Точка удара — в центр битка (каждый новый удар начинается без винта).</summary>
        public void CentreSpin()
        {
            side = 0;
            height = 0;
        }

        public void Stop()
        {
            Aiming = false;
            presenting = false;
        }

        /// <summary>
        /// Показать чужой удар (бота): кий у битка по готовым параметрам и отведён на cuePull, камера за кием.
        /// Ввод игрока не трогает удар.
        /// </summary>
        public void Present(TableSpec table, IReadOnlyList<BallState> position, int cue, in ShotParams shot, double cuePull)
        {
            spec = table;
            balls = position;
            cueBall = cue;
            side = shot.SideOffset;
            height = shot.HeightOffset;
            elevation = shot.Elevation;
            // Линия прицела такая, чтобы кий, повёрнутый вокруг мостика, лёг ровно по удару.
            heading = shot.Heading + Math.Asin(side * spec.BallRadius / ShotParams.Bridge);
            pull = cuePull;
            Aiming = false;
            stroking = false;
            holding = false;
            presenting = true;
        }

        /// <summary>Только камера: смотрит на стол и точку focus, без кия и прицела.</summary>
        public void Watch(TableSpec table, IReadOnlyList<BallState> position, Vec3 focus)
        {
            spec = table;
            balls = position;
            Aiming = false;
            stroking = false;
            presenting = false;
            Focus = focus;
        }

        /// <summary>Направить кий на точку стола (например, на прицельный шар).</summary>
        public void AimAt(Vec3 target)
        {
            var from = balls[cueBall].Position;
            heading = Math.Atan2(target.Y - from.Y, target.X - from.X);
            clearanceDirty = true;
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            float dt = Time.deltaTime;
            sinceStrike += dt;

            bool input = Interactive && cameras.Mode != CameraMode.Showcase;
            if (input)
            {
                if (Controls.Pressed(Act.CameraCue)) cameras.Mode = CameraMode.Cue;
                if (Controls.Pressed(Act.CameraTop)) cameras.Mode = CameraMode.Top;
                if (Controls.Pressed(Act.CameraFree)) cameras.Mode = CameraMode.Free;
            }
            // После удара вид от кия держится, пока зажата ЛКМ; отпустил — кий убирается, камера плавно к битку.
            if (holding && !mouse.leftButton.isPressed)
            {
                holding = false;
                cameras.Blend();
            }
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            // С видимым курсором (заказ, выбор) камеру крутят зажатой ПКМ, свободную — ещё и СКМ.
            if (input && !holding && (locked || mouse.rightButton.isPressed || mouse.scroll.ReadValue().y != 0 || cameras.Mode == CameraMode.Free))
                CameraInput(mouse, Controls.Held(Act.Fine), locked);

            if (input && Aiming && locked)
            {
                if (stroking) StrokeInput(mouse, dt);
                else
                {
                    AimInput(mouse, dt);
                    if (mouse.leftButton.wasPressedThisFrame && cameras.Mode != CameraMode.Free && string.IsNullOrEmpty(Blocked))
                    {
                        stroking = true;
                        stroke.Clear();
                        strokeTime = 0;
                    }
                }
            }
            bool cueUp = Aiming || presenting;
            if (cueUp) lookHeading = heading;

            bool showCue = balls != null && (cueUp || holding);
            cue.gameObject.SetActive(showCue);
            if (showCue)
            {
                double cuePull = cueUp ? pull : -Math.Min(strikeSpeed * sinceStrike, FollowThrough);
                cue.Aim(balls[cueBall].Position, spec.BallRadius, CueHeading, elevation, side, height, 0.004 + cuePull);
            }
            // Пока кий у шара, камера выше кия; после удара вид свободный.
            if (cueUp) cameras.CuePitch = Mathf.Max(cameras.CuePitch, (float)(elevation * 180 / Math.PI) + 4f);
            if (spec != null)
                cameras.Follow(PhysicsSpace.ToUnity(cueUp || holding ? balls[cueBall].Position : Focus),
                    (float)(holding ? heading : lookHeading), (float)spec.PlayLength, dt);
        }

        private void AimInput(Mouse mouse, float dt)
        {
            bool fine = Controls.Held(Act.Fine);
            if (cameras.Mode != CameraMode.Free)
            {
                // В кадр нажатия ЛКМ рука дёргает мышь: пиксель — это ~4 мм на полутора метрах, прицел не трогаем.
                double dx = mouse.leftButton.wasPressedThisFrame ? 0 : mouse.delta.ReadValue().x;
                if (Controls.Held(Act.AimLeft)) dx -= 40 * dt;
                if (Controls.Held(Act.AimRight)) dx += 40 * dt;
                if (dx != 0)
                {
                    heading -= dx * aimPerPixel * GameSettings.Current.AimSensitivity * (fine ? 0.1 : 1);
                    clearanceDirty = true;
                }
            }

            double spin = (fine ? 0.25 : 0.9) * dt;
            double ds = (Controls.Held(Act.SpinRight) ? spin : 0) - (Controls.Held(Act.SpinLeft) ? spin : 0);
            double dh = (Controls.Held(Act.SpinUp) ? spin : 0) - (Controls.Held(Act.SpinDown) ? spin : 0);
            if (Controls.Pressed(Act.ResetSpin))
            {
                side = height = 0;
                clearanceDirty = true;
            }
            if (ds != 0 || dh != 0)
            {
                side += ds;
                height += dh;
                double r = Math.Sqrt(side * side + height * height);
                if (r > MaxOffset)
                {
                    side *= MaxOffset / r;
                    height *= MaxOffset / r;
                }
                clearanceDirty = true;
            }

            if (clearanceDirty)
            {
                minElevation = CueClearance.MinElevation(spec, balls, cueBall, CueHeading, side, height);
                clearanceDirty = false;
            }
            double tilt = (Controls.Held(Act.TiltUp) ? 1 : 0) - (Controls.Held(Act.TiltDown) ? 1 : 0);
            elevation += tilt * (fine ? 5 : 25) * Math.PI / 180 * dt;
            elevation = Math.Min(Math.Max(elevation, minElevation), CueClearance.MaxElevation);
        }

        // ЛКМ зажата: мышь на себя отводит кий, от себя — бьёт. Скорость удара — средняя скорость кия за 60 мс до касания.
        private void StrokeInput(Mouse mouse, float dt)
        {
            if (!mouse.leftButton.isPressed)
            {
                stroking = false;
                pull = 0;
                return;
            }
            strokeTime += dt;
            double before = pull;
            pull = Math.Min(Math.Max(pull - mouse.delta.ReadValue().y * pullPerPixel * GameSettings.Current.StrokeSensitivity, 0), MaxPull);
            stroke.Add((strokeTime, pull));
            while (stroke.Count > 2 && stroke[1].time < strokeTime - SpeedWindow) stroke.RemoveAt(0);
            if (!(pull <= 0 && before > 0)) return;
            var first = stroke[0];
            double span = strokeTime - first.time;
            double speed = span > 0 ? (first.pull - pull) / span : 0;
            if (speed <= 0.02) return;
            strikeSpeed = Math.Min(speed, maxSpeed);
            stroking = false;
            Aiming = false;
            holding = true;
            sinceStrike = 0;
            Struck?.Invoke(new ShotParams(CueHeading, elevation, side, height, strikeSpeed));
        }

        // Винт — поворотом кия вокруг мостика, а не сдвигом: линия прицела и камера стоят, кий поворачивается.
        private double CueHeading => ShotParams.PivotHeading(heading, side, spec.BallRadius);

        private void CameraInput(Mouse mouse, bool fine, bool locked)
        {
            var delta = mouse.delta.ReadValue();
            if (GameSettings.Current.InvertY) delta.y = -delta.y;
            float wheel = mouse.scroll.ReadValue().y;
            float slow = fine ? 0.1f : 1f;
            if (cameras.Mode == CameraMode.Cue)
            {
                bool look = locked || mouse.rightButton.isPressed;
                if (!stroking && look) cameras.CuePitch = Mathf.Clamp(cameras.CuePitch - delta.y * pitchPerPixel * slow, 2, 80);
                // Пока шары катятся или идёт заказ, мышь влево-вправо облетает биток.
                if (!Aiming && look) lookHeading -= delta.x * aimPerPixel * slow;
                if (wheel != 0) cameras.CueDistance = Mathf.Clamp(cameras.CueDistance * (wheel > 0 ? 0.9f : 1.1f), 0.25f, 3f);
            }
            else if (cameras.Mode == CameraMode.Free)
            {
                var mouseNow = Mouse.current;
                if (mouseNow.rightButton.isPressed)
                {
                    cameras.FreeYaw += delta.x * 0.2f;
                    cameras.FreePitch = Mathf.Clamp(cameras.FreePitch - delta.y * 0.2f, 3, 89);
                }
                if (mouseNow.middleButton.isPressed)
                {
                    var flat = Quaternion.Euler(0, cameras.FreeYaw, 0);
                    cameras.FreeTarget -= flat * new Vector3(delta.x, 0, delta.y) * 0.002f * cameras.FreeDistance;
                }
                if (wheel != 0) cameras.FreeDistance = Mathf.Clamp(cameras.FreeDistance * (wheel > 0 ? 0.9f : 1.1f), 0.3f, 10f);
            }
        }
    }
}
