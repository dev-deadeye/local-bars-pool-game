using System;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class CueStrikeTests
    {
        private static readonly TableSpec Table = TableSpec.Pool9Ft;

        private static ShotResult Strike(ShotParams shot) =>
            new ShotSimulator(Table, PhysicsParams.Pool).Simulate(new[] { Shots.At(Table, 0, 0) }, 0, shot, CueSpec.Pool);

        [Test]
        public void CenterHit_SendsBallStraightWithoutSpin()
        {
            var s = Strike(new ShotParams(0, 0, 0, 0, 2.0)).Trajectory(0)[0].State;
            var cue = CueSpec.Pool;
            Assert.AreEqual((1 + cue.TipRestitution) * 2.0 / (1 + Table.BallMass / cue.Mass), s.Velocity.X, 1e-12);
            Assert.AreEqual(0, s.Velocity.Y, 1e-12);
            Assert.AreEqual(0, s.AngularVelocity.Length, 1e-12);
            Assert.AreEqual(BallMotion.Sliding, s.Motion);
        }

        [Test]
        public void HitTwoFifthsAboveCenter_RollsRightAway()
        {
            var s = Strike(new ShotParams(0, 0, 0, 0.4, 1.0)).Trajectory(0)[0].State;
            Assert.AreEqual(BallMotion.Rolling, s.Motion);
        }

        [Test]
        public void RightEnglish_SquirtsLeftAndSpinsCounterClockwise()
        {
            var s = Strike(new ShotParams(0, 0, 0.5, 0, 2.0)).Trajectory(0)[0].State;
            double m = Table.BallMass, me = CueSpec.Pool.EndMass;
            double squirt = 2.5 * 0.5 * Math.Sqrt(0.75) / (1 + m / me + 2.5 * 0.75);
            Assert.AreEqual(squirt, s.Velocity.Y / s.Velocity.X, 1e-12);
            Assert.Greater(s.AngularVelocity.Z, 0);
        }

        [Test]
        public void HitTooFarFromCenter_Miscues()
        {
            var r = Strike(new ShotParams(0, 0, 0.7, 0, 2.0));
            Assert.IsTrue(r.Miscue);
            Assert.AreEqual(0, r.Trajectory(0)[0].State.AngularVelocity.Length, 1e-12);
        }

        [Test]
        public void ElevatedCue_BouncesBallOffTheSlate()
        {
            var r = Strike(new ShotParams(0, Shots.Deg(30), 0, 0, 3.0));
            Assert.AreEqual(BallMotion.Airborne, r.Trajectory(0)[0].State.Motion);
            Assert.AreEqual(ShotEventType.TableBounce, r.Events[1].Type);
            Assert.AreEqual(0, r.Events[1].Time);
        }

        [Test]
        public void ShotOutsideTheBall_IsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Strike(new ShotParams(0, 0, 0.8, 0.8, 2.0)));
        }
    }
}
