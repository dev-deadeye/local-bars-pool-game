using System;
using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class CushionTests
    {
        private static readonly TableSpec Table = TableSpec.Pool9Ft;

        private static ShotResult Run(BallState ball) => new ShotSimulator(Table, PhysicsParams.Pool).Simulate(new[] { ball });

        private static Vec3 ReboundVelocity(BallState ball)
        {
            var r = Run(ball);
            return Shots.After(r, 0, Shots.First(r, ShotEventType.Cushion).Time).Velocity;
        }

        [Test]
        public void HeadOnRollingBall_ComesBackSlower()
        {
            var v = ReboundVelocity(Shots.Rolling(Table, 0.6, 0, 0, 1.0));
            Assert.That(-v.Y, Is.InRange(0.5, 0.95));
            Assert.AreEqual(0, v.X, 1e-9);
        }

        [Test]
        public void RunningEnglish_WidensAndReverseEnglish_NarrowsTheRebound()
        {
            // Шар идёт вправо-вверх в верхний борт. Винт против часовой стрелки (сверху) — накатный.
            double Angle(double spinZ)
            {
                var v = ReboundVelocity(Shots.Rolling(Table, 0.3, 0.3, 0.7, 0.7, spinZ));
                return Math.Atan2(Math.Abs(v.X), Math.Abs(v.Y));
            }
            double plain = Angle(0);
            Assert.Greater(Angle(30), plain);
            Assert.Less(Angle(-30), plain);
        }

        [Test]
        public void HardShotIntoCushion_KeepsBallOnTheCloth()
        {
            var r = Run(Shots.Rolling(Table, 0.6, 0, 0, 5.0));
            Assert.IsTrue(r.Events.Any(e => e.Type == ShotEventType.Cushion));
            Assert.IsFalse(r.Trajectory(0).Any(k => k.State.Motion == BallMotion.Airborne));
        }
    }
}
