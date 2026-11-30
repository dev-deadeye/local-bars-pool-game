using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class MotionTests
    {
        private static readonly TableSpec Table = TableSpec.Pool9Ft;
        private static readonly PhysicsParams P = PhysicsParams.Pool;

        private static ShotResult Run(BallState ball) => new ShotSimulator(Table, P).Simulate(new[] { ball });

        [Test]
        public void StunBall_StartsRollingAtFiveSeventhsOfItsSpeed()
        {
            var r = Run(Shots.Stun(Table, 0, 0, 0.5, 0));
            var roll = Shots.KnotAfter(r, 0, 0, BallMotion.Rolling);
            Assert.AreEqual(2 * 0.5 / (7 * P.SlidingFriction * P.Gravity), roll.Time, 1e-12);
            Assert.AreEqual(0.5 * 5 / 7, roll.State.Velocity.Length, 1e-12);
        }

        [Test]
        public void RollingBall_StopsAfterTextbookDistance()
        {
            var r = Run(Shots.Rolling(Table, 0, 0, 0.4, 0));
            Assert.AreEqual(BallMotion.Stationary, r.FinalStates[0].Motion);
            Assert.AreEqual(0.4 * 0.4 / (2 * P.RollingFriction * P.Gravity), r.FinalStates[0].Position.X, 1e-9);
        }

        [Test]
        public void SideSpinInPlace_DiesOutAtConstantRate()
        {
            var ball = Shots.At(Table, 0, 0);
            ball.AngularVelocity = new Vec3(0, 0, 20);
            var r = Run(ball);
            Assert.AreEqual(BallMotion.Spinning, r.Trajectory(0)[0].State.Motion);
            Assert.AreEqual(20 / P.SpinDeceleration, r.Duration, 1e-9);
            Assert.AreEqual(BallMotion.Stationary, r.FinalStates[0].Motion);
        }

        [Test]
        public void BackspinWithoutSpeed_PullsBallBackward()
        {
            var ball = Shots.At(Table, 0, 0);
            ball.AngularVelocity = new Vec3(0, -20, 0);
            var r = Run(ball);
            Assert.Less(r.FinalStates[0].Position.X, -0.01);
        }
    }
}
