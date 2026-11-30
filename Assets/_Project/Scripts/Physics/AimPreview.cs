using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    /// <summary>Линия подсказки: путь центра шара или направление после касания.</summary>
    public readonly struct AimPath
    {
        public readonly int Ball;
        public readonly IReadOnlyList<Vec3> Points;

        public AimPath(int ball, IReadOnlyList<Vec3> points)
        {
            Ball = ball;
            Points = points;
        }
    }

    /// <summary>
    /// Подсказка прицела: идеальный удар в центр по линии прицела — путь битка до первого касания, призрак битка
    /// и короткие направления обоих шаров после касания. Считается той же симуляцией, что и удар, поэтому сама
    /// учитывает губки, лузы и борта. Точную траекторию с винтом и силой не показываем намеренно.
    /// </summary>
    public sealed class AimPreview
    {
        /// <summary>Длина направления после касания при полной передаче скорости, м.</summary>
        public const double RayLength = 0.3;
        /// <summary>Скорость кия идеального удара. Направления сразу после касания от силы почти не зависят.</summary>
        public const double IdealSpeed = 3;
        /// <summary>Выше этого наклона кий бьёт массе или прыжок — такой удар не доворачиваем (Steer).</summary>
        public const double MaxSteerElevation = 10 * Math.PI / 180;
        /// <summary>Самый большой доворот кия в Steer, рад. Больше — это уже не поправка, а другой удар.</summary>
        public const double MaxSteer = 2 * Math.PI / 180;

        private readonly List<AimPath> paths = new List<AimPath>();

        public IReadOnlyList<AimPath> Paths => paths;
        /// <summary>Где биток коснётся первого шара или борта (центр битка).</summary>
        public Vec3? Ghost { get; private set; }
        /// <summary>Первый шар, которого коснётся биток, иначе −1.</summary>
        public int Target { get; private set; } = -1;

        public static AimPreview Build(ShotSimulator simulator, IReadOnlyList<BallState> balls, int cueBall, double heading, CueSpec cue)
        {
            var preview = new AimPreview();
            var r = simulator.Simulate(balls, cueBall, new ShotParams(heading, 0, 0, 0, IdealSpeed), cue);

            int first = FirstContact(r, cueBall);
            double hit = first >= 0 ? r.Events[first].Time : r.Duration;
            // Удар в центр горизонтальным кием идёт по прямой: хватает начала и конца.
            preview.Add(cueBall, new List<Vec3> { balls[cueBall].Position, r.Sample(cueBall, hit).Position });
            if (first < 0) return preview;

            var e = r.Events[first];
            if (e.Type == ShotEventType.Pocketed || e.Type == ShotEventType.OffTable) return preview;
            preview.Ghost = r.Sample(cueBall, hit).Position;
            int target = e.Type == ShotEventType.BallBall ? (e.Ball == cueBall ? e.Other : e.Ball) : -1;
            preview.Target = target;

            double before = r.Sample(cueBall, Math.Max(hit - 1e-6, 0)).Velocity.Horizontal.Length;
            preview.Add(cueBall, Ray(r, cueBall, hit, before));
            if (target >= 0) preview.Add(target, Ray(r, target, hit, before));
            return preview;
        }

        /// <summary>
        /// Помощь с винтом: чуть доворачивает кий, чтобы биток с этим винтом, наклоном и силой пришёл в призрак
        /// подсказки у прицельного шара. Снос и подкрутка траектории (swerve) до касания гасятся, после касания винт
        /// работает как обычно. Массе, прыжки и случаи без прицельного шара возвращаются без изменений.
        /// </summary>
        public static ShotParams Steer(ShotSimulator simulator, IReadOnlyList<BallState> balls, int cueBall, ShotParams shot,
                                       CueSpec cue, double aimHeading)
        {
            if (shot.Elevation > MaxSteerElevation) return shot;
            var preview = Build(simulator, balls, cueBall, aimHeading, cue);
            if (preview.Target < 0) return shot;

            var start = balls[cueBall].Position;
            var aim = new Vec3(Math.Cos(aimHeading), Math.Sin(aimHeading), 0);
            double reach = Vec3.Dot(preview.Ghost.Value - start, aim);
            var alone = new[] { balls[cueBall] };
            double Offset(double heading) =>
                Miss(simulator, alone, new ShotParams(heading, shot.Elevation, shot.SideOffset, shot.HeightOffset, shot.Speed), cue,
                     start, aim, reach);

            // Секущие: промах почти линеен по углу, на первом шаге наклон ≈ расстояние до призрака.
            double h0 = shot.Heading, f0 = Offset(h0);
            if (double.IsNaN(f0)) return shot;
            double h = h0 - f0 / reach, f = Offset(h), hPrev = h0, fPrev = f0;
            for (int i = 0; i < 6 && !double.IsNaN(f) && Math.Abs(f) > 1e-5; i++)
            {
                double slope = (f - fPrev) / (h - hPrev);
                if (!(Math.Abs(slope) > 1e-9)) slope = reach;
                hPrev = h;
                fPrev = f;
                h -= f / slope;
                f = Offset(h);
            }
            if (double.IsNaN(f) || Math.Abs(f) > 1e-4 || Math.Abs(h - h0) > MaxSteer) return shot;
            return new ShotParams(h, shot.Elevation, shot.SideOffset, shot.HeightOffset, shot.Speed);
        }

        // Насколько левее точки reach на линии прицела проходит биток, один на столе, м. NaN — не дошёл до неё.
        private static double Miss(ShotSimulator simulator, BallState[] alone, in ShotParams shot, CueSpec cue, Vec3 start, Vec3 aim,
                                   double reach)
        {
            var r = simulator.Simulate(alone, 0, shot, cue);
            int first = FirstContact(r, 0);
            double end = first >= 0 ? r.Events[first].Time : r.Duration;
            double Along(double t) => Vec3.Dot(r.Sample(0, t).Position - start, aim);
            // До первого касания биток идёт вперёд по линии прицела: ищем момент, когда он дошёл до reach.
            double lo = 0, hi = -1;
            for (double t = 0.002; ; t += 0.002)
            {
                double tt = Math.Min(t, end);
                if (Along(tt) >= reach)
                {
                    hi = tt;
                    break;
                }
                lo = tt;
                if (tt >= end) return double.NaN;
            }
            for (int i = 0; i < 40; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (Along(mid) >= reach) hi = mid;
                else lo = mid;
            }
            var d = r.Sample(0, hi).Position - start;
            return aim.X * d.Y - aim.Y * d.X;
        }

        private void Add(int ball, List<Vec3> points)
        {
            if (points.Count >= 2 && (points[1] - points[0]).Length > 1e-6) paths.Add(new AimPath(ball, points));
        }

        private static int FirstContact(ShotResult r, int ball)
        {
            for (int i = 0; i < r.Events.Count; i++)
            {
                var e = r.Events[i];
                switch (e.Type)
                {
                    case ShotEventType.BallBall:
                        if (e.Ball == ball || e.Other == ball) return i;
                        break;
                    case ShotEventType.Cushion:
                    case ShotEventType.Jaw:
                    case ShotEventType.Pocketed:
                    case ShotEventType.OffTable:
                        if (e.Ball == ball) return i;
                        break;
                }
            }
            return -1;
        }

        // Направление шара сразу после касания; длина — доля скорости битка до касания.
        private static List<Vec3> Ray(ShotResult r, int ball, double time, double incoming)
        {
            var s = r.Sample(ball, time);
            var v = s.Velocity.Horizontal;
            double speed = v.Length;
            var points = new List<Vec3> { s.Position };
            if (speed > 1e-9 && incoming > 1e-9 && s.InPlay)
                points.Add(s.Position + v * (RayLength * Math.Min(speed / incoming, 1) / speed));
            return points;
        }
    }
}
