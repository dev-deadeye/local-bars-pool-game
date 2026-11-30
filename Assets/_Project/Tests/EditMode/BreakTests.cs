using System;
using System.Collections.Generic;
using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class BreakTests
    {
        // Биток (индекс 0) на передней отметке, 15 шаров треугольником с вершиной на задней.
        // Между шарами зазор gap и разброс до ±jitter: в живой пирамиде шары не стоят идеально плотно.
        private static BallState[] Rack(TableSpec t, double gap, double jitter)
        {
            double R = t.BallRadius, apex = t.PlayLength / 4;
            var balls = new List<BallState> { Shots.At(t, -t.PlayLength / 4, 0) };
            uint seed = 12345;
            double Noise()
            {
                seed = seed * 1664525 + 1013904223;
                return ((seed >> 8) / 16777216.0 - 0.5) * 2 * jitter;
            }
            for (int row = 0; row < 5; row++)
                for (int k = 0; k <= row; k++)
                    balls.Add(Shots.At(t, apex + row * (Math.Sqrt(3) * R + gap) + Noise(), (k - row / 2.0) * (2 * R + gap) + Noise()));
            return balls.ToArray();
        }

        private static ShotResult PyramidBreak(ShotSimulator sim, double gap = 1e-4, double jitter = 2e-5) =>
            sim.Simulate(Rack(sim.Geometry.Spec, gap, jitter), 0, new ShotParams(0, Shots.Deg(5), 0, 0, 6.0), CueSpec.Pyramid);

        private static ShotResult PoolBreak(ShotSimulator sim) =>
            sim.Simulate(Rack(sim.Geometry.Spec, 1e-4, 2e-5), 0, new ShotParams(0, Shots.Deg(5), 0, 0.1, 8.0), CueSpec.Pool);

        private static ShotSimulator PyramidSim() => new ShotSimulator(TableSpec.Pyramid12Ft, PhysicsParams.Pyramid);
        private static ShotSimulator PoolSim() => new ShotSimulator(TableSpec.Pool9Ft, PhysicsParams.Pool);

        private static void AssertSettled(ShotSimulator sim, ShotResult r)
        {
            Assert.IsFalse(r.Truncated, "сработал предохранитель");
            var t = sim.Geometry.Spec;
            var final = r.FinalStates;
            for (int i = 0; i < final.Count; i++)
            {
                if (!final[i].InPlay) continue;
                Assert.AreEqual(BallMotion.Stationary, final[i].Motion);
                Assert.LessOrEqual(Math.Abs(final[i].Position.X), t.PlayLength / 2 + t.BallRadius);
                Assert.LessOrEqual(Math.Abs(final[i].Position.Y), t.PlayWidth / 2 + t.BallRadius);
                for (int j = i + 1; j < final.Count; j++)
                    if (final[j].InPlay)
                        Assert.GreaterOrEqual((final[i].Position - final[j].Position).Length, t.BallDiameter - 1e-9);
            }
        }

        [Test]
        public void PyramidBreak_SettlesWithoutOverlaps()
        {
            var sim = PyramidSim();
            AssertSettled(sim, PyramidBreak(sim));
        }

        [Test]
        public void PoolBreak_SettlesWithoutOverlaps()
        {
            var sim = PoolSim();
            AssertSettled(sim, PoolBreak(sim));
        }

        [Test]
        public void PerfectlyTightRack_DoesNotHang()
        {
            var sim = PyramidSim();
            AssertSettled(sim, PyramidBreak(sim, 0, 0));
        }

        [Test]
        public void SameBreak_GivesBitIdenticalResult()
        {
            var a = PoolBreak(PoolSim());
            var b = PoolBreak(PoolSim());
            Assert.AreEqual(a.Events.Count, b.Events.Count);
            for (int i = 0; i < a.FinalStates.Count; i++)
            {
                Assert.AreEqual(a.FinalStates[i].Position.X, b.FinalStates[i].Position.X);
                Assert.AreEqual(a.FinalStates[i].Position.Y, b.FinalStates[i].Position.Y);
                Assert.AreEqual(a.FinalStates[i].Motion, b.FinalStates[i].Motion);
            }
        }

        [Test]
        public void Break_NeverGainsEnergy()
        {
            var sim = PoolSim();
            var r = PoolBreak(sim);
            double previous = double.PositiveInfinity;
            foreach (double time in r.Events.Select(e => e.Time).Distinct())
            {
                double energy = Energy(r, sim.Model, time);
                Assert.LessOrEqual(energy, previous + 1e-6, $"t = {time}");
                previous = energy;
            }
        }

        private static double Energy(ShotResult r, BallModel m, double time)
        {
            double sum = 0;
            for (int i = 0; i < r.BallCount; i++)
            {
                var s = r.Sample(i, time);
                if (!s.InPlay) continue;
                sum += 0.5 * m.Mass * s.Velocity.LengthSquared + 0.5 * m.Inertia * s.AngularVelocity.LengthSquared
                       + m.Mass * m.Params.Gravity * (s.Position.Z - m.Radius);
            }
            return sum;
        }
    }
}
