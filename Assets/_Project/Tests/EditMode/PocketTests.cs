using System;
using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class PocketTests
    {
        private static ShotResult Roll(TableSpec t, PhysicsParams p, double x, double y, double vx, double vy) =>
            new ShotSimulator(t, p).Simulate(new[] { Shots.Rolling(t, x, y, vx, vy) });

        // Шар катится по оси угловой лузы 3 (+X, +Y), смещённый поперёк оси на offset.
        private static ShotResult IntoCorner(TableSpec t, PhysicsParams p, double offset)
        {
            double s = Math.Sqrt(0.5);
            return Roll(t, p, t.PlayLength / 2 - 0.5 - offset * s, t.PlayWidth / 2 - 0.5 + offset * s, 0.7, 0.7);
        }

        [Test]
        public void Pool_StraightIntoCorner_IsPocketed()
        {
            Assert.AreEqual(3, Shots.PocketOf(IntoCorner(TableSpec.Pool9Ft, PhysicsParams.Pool, 0), 0));
        }

        [Test]
        public void Pool_StraightIntoSide_IsPocketed()
        {
            Assert.AreEqual(4, Shots.PocketOf(Roll(TableSpec.Pool9Ft, PhysicsParams.Pool, 0, 0, 0, 1.0), 0));
        }

        [Test]
        public void Pyramid_StraightIntoCorner_IsPocketed()
        {
            Assert.AreEqual(3, Shots.PocketOf(IntoCorner(TableSpec.Pyramid12Ft, PhysicsParams.Pyramid, 0), 0));
        }

        [Test]
        public void Pyramid_StraightIntoMiddle_IsPocketed()
        {
            Assert.AreEqual(4, Shots.PocketOf(Roll(TableSpec.Pyramid12Ft, PhysicsParams.Pyramid, 0, 0, 0, 1.0), 0));
        }

        // «По борту в угол»: шар касается верхнего борта и катится вдоль него к лузе 3.
        private static ShotResult AlongTheRail(TableSpec t, PhysicsParams p, double speed, double spinZ)
        {
            var sim = new ShotSimulator(t, p);
            return sim.Simulate(new[] { Shots.Rolling(t, t.PlayLength / 2 - 0.6, t.PlayWidth / 2 - sim.ContactDistance, speed, 0, spinZ) });
        }

        [Test]
        public void Pyramid_AlongTheRailWithoutSpin_CatchesTheJaw()
        {
            // На правильном столе для пирамиды шар без винта вдоль борта в угол не идёт: цепляет губки.
            var r = AlongTheRail(TableSpec.Pyramid12Ft, PhysicsParams.Pyramid, 0.8, 0);
            Assert.AreEqual(-1, Shots.PocketOf(r, 0));
            Assert.IsTrue(r.Events.Any(e => e.Type == ShotEventType.Jaw && e.Other == 3));
        }

        [Test]
        public void Pyramid_AlongTheRailWithSideSpin_Drops()
        {
            // «Куркуль»: тот же шар с боковым винтом в сторону лузы заходит.
            Assert.AreEqual(3, Shots.PocketOf(AlongTheRail(TableSpec.Pyramid12Ft, PhysicsParams.Pyramid, 0.8, -60), 0));
        }

        [Test]
        public void AmateurPyramid_AlongTheRailWithoutSpin_Drops()
        {
            // Любительские лузы шире: тот же шар без винта по борту заходит, как на барном столе.
            Assert.AreEqual(3, Shots.PocketOf(AlongTheRail(TableSpec.Pyramid12FtAmateur, PhysicsParams.Pyramid, 0.8, 0), 0));
        }

        [Test]
        public void Pool_AlongTheRailWithoutSpin_Drops()
        {
            Assert.AreEqual(3, Shots.PocketOf(AlongTheRail(TableSpec.Pool9Ft, PhysicsParams.Pool, 0.8, 0), 0));
        }

        [Test]
        public void Pyramid_BallOffTheAxis_RattlesOutOfTheJaws()
        {
            var r = IntoCorner(TableSpec.Pyramid12Ft, PhysicsParams.Pyramid, 0.010);
            Assert.AreEqual(-1, Shots.PocketOf(r, 0));
            Assert.IsTrue(r.Events.Any(e => e.Type == ShotEventType.Jaw && e.Other == 3));
        }
    }
}
