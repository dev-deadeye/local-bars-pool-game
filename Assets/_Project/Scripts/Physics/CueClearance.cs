using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Наименьший наклон кия, при котором он не задевает рельс и другие шары.
    /// У шара у борта или с шаром позади кий приходится поднимать, как за настоящим столом.
    /// </summary>
    public static class CueClearance
    {
        public const double CueLength = 1.45, TipRadius = 0.0065, ButtRadius = 0.015;
        public const double MaxElevation = 85 * Math.PI / 180;
        private const double AngleStep = 0.25 * Math.PI / 180, Sample = 0.01, Gap = 0.003;

        public static double MinElevation(TableSpec spec, IReadOnlyList<BallState> balls, int cueBall,
            double heading, double sideOffset, double heightOffset)
        {
            for (double elevation = 0; elevation < MaxElevation; elevation += AngleStep)
                if (Clear(spec, balls, cueBall, heading, elevation, sideOffset, heightOffset))
                    return elevation;
            return MaxElevation;
        }

        public static bool Clear(TableSpec spec, IReadOnlyList<BallState> balls, int cueBall,
            double heading, double elevation, double sideOffset, double heightOffset)
        {
            double R = spec.BallRadius;
            double hl = spec.PlayLength / 2, hw = spec.PlayWidth / 2, rail = spec.Frame.RailWidth;
            double railTop = spec.RailTop;
            var tip = TipPoint(balls[cueBall].Position, R, heading, elevation, sideOffset, heightOffset);
            var back = new Vec3(-Math.Cos(elevation) * Math.Cos(heading), -Math.Cos(elevation) * Math.Sin(heading), Math.Sin(elevation));
            for (double s = Sample; s <= CueLength; s += Sample)
            {
                var p = tip + back * s;
                double radius = TipRadius + (ButtRadius - TipRadius) * s / CueLength;
                bool overRail = (Math.Abs(p.X) > hl || Math.Abs(p.Y) > hw) && Math.Abs(p.X) <= hl + rail && Math.Abs(p.Y) <= hw + rail;
                if (overRail && p.Z - radius < railTop) return false;
                if (p.Z - radius < 0) return false;
                for (int i = 0; i < balls.Count; i++)
                {
                    if (i == cueBall || !balls[i].InPlay) continue;
                    if ((balls[i].Position - p).Length < R + radius) return false;
                }
            }
            return true;
        }

        /// <summary>Где стоит конец наклейки перед ударом: в точке контакта, отведённый на несколько миллиметров.</summary>
        public static Vec3 TipPoint(Vec3 centre, double radius, double heading, double elevation, double sideOffset, double heightOffset)
        {
            double ch = Math.Cos(heading), sh = Math.Sin(heading), ce = Math.Cos(elevation), se = Math.Sin(elevation);
            var d = new Vec3(ce * ch, ce * sh, -se);
            var right = new Vec3(sh, -ch, 0);
            var up = Vec3.Cross(right, d);
            double a = sideOffset * radius, h = heightOffset * radius;
            double depth = Math.Sqrt(Math.Max(radius * radius - a * a - h * h, 0));
            return centre + right * a + up * h - d * (depth + Gap);
        }
    }
}
