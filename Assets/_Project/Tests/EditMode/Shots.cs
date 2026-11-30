using System;
using System.Linq;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Tests
{
    /// <summary>Заготовки шаров и выборки из результата для тестов физики.</summary>
    internal static class Shots
    {
        public static double Deg(double degrees) => degrees * Math.PI / 180;

        public static double AngleDeg(Vec3 v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;

        public static BallState At(TableSpec t, double x, double y) => BallState.AtRest(x, y, t.BallRadius);

        /// <summary>Шар катится без проскальзывания.</summary>
        public static BallState Rolling(TableSpec t, double x, double y, double vx, double vy, double spinZ = 0)
        {
            var s = At(t, x, y);
            s.Velocity = new Vec3(vx, vy, 0);
            s.AngularVelocity = new Vec3(-vy / t.BallRadius, vx / t.BallRadius, spinZ);
            return s;
        }

        /// <summary>Шар скользит без вращения, как после удара в центр.</summary>
        public static BallState Stun(TableSpec t, double x, double y, double vx, double vy)
        {
            var s = At(t, x, y);
            s.Velocity = new Vec3(vx, vy, 0);
            return s;
        }

        public static ShotEvent First(ShotResult r, ShotEventType type) => r.Events.First(e => e.Type == type);

        /// <summary>Состояние шара сразу после события в момент time.</summary>
        public static BallState After(ShotResult r, int ball, double time) =>
            r.Trajectory(ball).Last(k => k.Time <= time).State;

        /// <summary>Первый узел траектории позже time, где шар в режиме motion.</summary>
        public static TrajectoryKnot KnotAfter(ShotResult r, int ball, double time, BallMotion motion) =>
            r.Trajectory(ball).First(k => k.Time > time && k.State.Motion == motion);

        public static int PocketOf(ShotResult r, int ball) =>
            r.Events.Where(e => e.Type == ShotEventType.Pocketed && e.Ball == ball).Select(e => e.Other)
                .DefaultIfEmpty(-1).First();
    }
}
