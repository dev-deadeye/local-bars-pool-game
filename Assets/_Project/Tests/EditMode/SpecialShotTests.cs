using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class SpecialShotTests
    {
        private static readonly TableSpec Table = TableSpec.Pool9Ft;

        [Test]
        public void Masse_CurvesToTheSideOfTheHit()
        {
            // Кий почти вертикально, удар правее центра: шар заворачивает вправо (к −Y).
            var r = new ShotSimulator(Table, PhysicsParams.Pool).Simulate(new[] { Shots.At(Table, -0.8, 0.2) }, 0,
                new ShotParams(0, Shots.Deg(70), 0.4, 0, 2.5), CueSpec.Pool);
            var rolling = Shots.KnotAfter(r, 0, 0, BallMotion.Rolling).State.Velocity;
            Assert.Less(Shots.AngleDeg(rolling), -20);
        }

        [Test]
        public void JumpShot_FliesOverTheBlockingBall()
        {
            var r = new ShotSimulator(Table, PhysicsParams.Pool).Simulate(
                new[] { Shots.At(Table, -0.6, 0), Shots.At(Table, -0.35, 0) }, 0,
                new ShotParams(0, Shots.Deg(50), 0, 0, 3.5), CueSpec.Pool);
            double landing = r.Events.First(e => e.Type == ShotEventType.TableBounce && e.Time > 0).Time;
            Assert.IsFalse(r.Events.Any(e => e.Type == ShotEventType.BallBall && e.Time < landing));
            Assert.Greater(r.Sample(0, landing).Position.X, -0.35 + Table.BallDiameter);
        }
    }
}
