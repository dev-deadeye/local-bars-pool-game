using System;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class CollisionTests
    {
        private static readonly TableSpec Table = TableSpec.Pool9Ft;
        private static readonly double R = Table.BallRadius;

        private static ShotSimulator Sim() => new ShotSimulator(Table, PhysicsParams.Pool);

        // Половина шара: центр битка смещён на радиус от линии удара, линия центров под −30°.
        private static ShotResult HalfBallStun(double speed, double spinZ = 0)
        {
            var cue = Shots.Stun(Table, -Math.Sqrt(3) * R - 0.001, R, speed, 0);
            cue.AngularVelocity = new Vec3(0, 0, spinZ);
            return Sim().Simulate(new[] { cue, Shots.At(Table, 0, 0) });
        }

        [Test]
        public void StunHeadOn_CueBallStopsAndObjectBallTakesItsSpeed()
        {
            var r = Sim().Simulate(new[] { Shots.Stun(Table, -0.2, 0, 1.0, 0), Shots.At(Table, -0.2 + 2 * R + 0.001, 0) });
            var hit = Shots.First(r, ShotEventType.BallBall);
            double impactX = Shots.After(r, 0, hit.Time).Position.X;
            Assert.AreEqual(0.5 * (1 + PhysicsParams.Pool.BallRestitution) * hit.Speed, Shots.After(r, 1, hit.Time).Velocity.X, 1e-9);
            Assert.Less(r.FinalStates[0].Position.X - impactX, 0.015);
        }

        [Test]
        public void HeadOnCollision_KeepsMomentum()
        {
            var r = Sim().Simulate(new[] { Shots.Stun(Table, -0.2, 0, 1.0, 0), Shots.At(Table, -0.2 + 2 * R + 0.001, 0) });
            double t = Shots.First(r, ShotEventType.BallBall).Time;
            double before = r.Sample(0, t - 1e-12).Velocity.X;
            double after = Shots.After(r, 0, t).Velocity.X + Shots.After(r, 1, t).Velocity.X;
            Assert.AreEqual(before, after, 1e-9);
        }

        [Test]
        public void DrawShot_CueBallComesBack()
        {
            var r = Sim().Simulate(new[] { Shots.At(Table, -0.5, 0), Shots.At(Table, 0, 0) }, 0,
                new ShotParams(0, 0, 0, -0.5, 3.0), CueSpec.Pool);
            var hit = Shots.First(r, ShotEventType.BallBall);
            Assert.Less(Shots.KnotAfter(r, 0, hit.Time, BallMotion.Rolling).State.Velocity.X, -0.3);
        }

        [Test]
        public void FollowShot_CueBallFollowsThrough()
        {
            var r = Sim().Simulate(new[] { Shots.At(Table, -0.5, 0), Shots.At(Table, 0, 0) }, 0,
                new ShotParams(0, 0, 0, 0.5, 2.0), CueSpec.Pool);
            var hit = Shots.First(r, ShotEventType.BallBall);
            Assert.Greater(Shots.KnotAfter(r, 0, hit.Time, BallMotion.Rolling).State.Velocity.X, 0.2);
        }

        [Test]
        public void RollingCueBall_HalfBallHit_DeflectsAboutThirtyDegrees()
        {
            var r = Sim().Simulate(new[] { Shots.Rolling(Table, -0.4, R, 1.0, 0), Shots.At(Table, 0, 0) });
            var hit = Shots.First(r, ShotEventType.BallBall);
            double angle = Shots.AngleDeg(Shots.KnotAfter(r, 0, hit.Time, BallMotion.Rolling).State.Velocity);
            Assert.That(angle, Is.InRange(27.0, 36.0));
        }

        [Test]
        public void StunCueBall_CutShot_BallsSeparateAtAboutNinetyDegrees()
        {
            var r = HalfBallStun(1.0);
            double t = Shots.First(r, ShotEventType.BallBall).Time;
            var cue = Shots.After(r, 0, t).Velocity.Normalized();
            var obj = Shots.After(r, 1, t).Velocity.Normalized();
            Assert.That(Math.Acos(Vec3.Dot(cue, obj)) * 180 / Math.PI, Is.InRange(80.0, 90.0));
        }

        [Test]
        public void StunCutShot_ThrowsObjectBallTowardTheCueBallPath()
        {
            var r = HalfBallStun(1.0);
            double t = Shots.First(r, ShotEventType.BallBall).Time;
            double thrown = Shots.AngleDeg(Shots.After(r, 1, t).Velocity) + 30;
            Assert.That(thrown, Is.InRange(2.5, 5.5));
        }

        [Test]
        public void GearingOutsideEnglish_RemovesThrow()
        {
            // Боковой винт подобран так, что точка касания не проскальзывает.
            var r = HalfBallStun(1.0, -0.5 / R);
            double t = Shots.First(r, ShotEventType.BallBall).Time;
            Assert.AreEqual(-30, Shots.AngleDeg(Shots.After(r, 1, t).Velocity), 0.2);
        }
    }
}
