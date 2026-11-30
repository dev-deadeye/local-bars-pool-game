using System;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class CueClearanceTests
    {
        private static readonly TableSpec Table = TableSpec.Pyramid12Ft;

        [Test]
        public void FreeBall_AllowsLevelCue()
        {
            var balls = new[] { Shots.At(Table, 0, 0) };
            Assert.AreEqual(0, CueClearance.MinElevation(Table, balls, 0, 0, 0, 0));
        }

        [Test]
        public void BallFrozenToRail_ForcesCueOverTheRail()
        {
            // Шар прижат к нижнему борту, бьём от борта: кий проходит над рельсом.
            var sim = new ShotSimulator(Table, PhysicsParams.Pyramid);
            var balls = new[] { Shots.At(Table, 0, -Table.PlayWidth / 2 + sim.ContactDistance) };
            double min = CueClearance.MinElevation(Table, balls, 0, Math.PI / 2, 0, 0);
            Assert.Greater(min, 3 * Math.PI / 180);
            Assert.IsTrue(CueClearance.Clear(Table, balls, 0, Math.PI / 2, min, 0, 0));
        }

        [Test]
        public void BallRightBehind_ForcesSteepCue()
        {
            var balls = new[] { Shots.At(Table, 0, 0), Shots.At(Table, -Table.BallDiameter - 0.002, 0) };
            Assert.Greater(CueClearance.MinElevation(Table, balls, 0, 0, 0, 0), 20 * Math.PI / 180);
        }

        [Test]
        public void Racks_PlaceSixteenBallsWithoutOverlaps()
        {
            var balls = Racks.Triangle(Table, 7);
            Assert.AreEqual(16, balls.Length);
            for (int i = 0; i < balls.Length; i++)
                for (int j = i + 1; j < balls.Length; j++)
                    Assert.Greater((balls[i].Position - balls[j].Position).Length, Table.BallDiameter);
        }
    }
}
