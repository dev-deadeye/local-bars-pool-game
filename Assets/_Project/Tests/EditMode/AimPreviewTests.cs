using System;
using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class AimPreviewTests
    {
        private static readonly TableSpec T = TableSpec.Pool9Ft;
        private static readonly ShotSimulator Sim = new ShotSimulator(T, PhysicsParams.Pool);

        private static AimPreview Build(BallState[] balls, double heading) => AimPreview.Build(Sim, balls, 0, heading, CueSpec.Pool);

        private static double Angle(Vec3 a, Vec3 b) =>
            Math.Acos(Vec3.Dot(a, b) / (a.Length * b.Length)) * 180 / Math.PI;

        private static Vec3 Direction(AimPath p) => p.Points[p.Points.Count - 1] - p.Points[0];

        [Test]
        public void StraightShot_GhostTouchesTarget()
        {
            var p = Build(new[] { Shots.At(T, -0.5, 0), Shots.At(T, 0.5, 0) }, 0);
            Assert.AreEqual(1, p.Target);
            Assert.AreEqual(0.5 - 2 * T.BallRadius, p.Ghost.Value.X, 1e-4);
            Assert.AreEqual(0, p.Ghost.Value.Y, 1e-9);
            Assert.IsTrue(p.Paths[0].Points.All(q => Math.Abs(q.Y) < 1e-9));
        }

        [Test]
        public void CutShot_SplitNearRightAngle()
        {
            var balls = new[] { Shots.At(T, -0.5, 0.03), Shots.At(T, 0.5, 0) };
            var p = Build(balls, 0);
            Assert.AreEqual(1, p.Target);
            var cue = p.Paths.Last(q => q.Ball == 0);
            var target = p.Paths.Single(q => q.Ball == 1);
            // Биток в центр уходит по касательной, прицельный — по линии центров.
            Assert.That(Angle(Direction(cue), Direction(target)), Is.InRange(80.0, 92.0));
            Assert.Less(Angle(Direction(target), balls[1].Position - p.Ghost.Value), 2.0);
        }

        [Test]
        public void IntoEmptyPocket_EndsAtPocketWithoutGhost()
        {
            double x = T.PlayLength / 2 - 0.5, y = T.PlayWidth / 2 - 0.5;
            var p = Build(new[] { Shots.At(T, x, y) }, Math.PI / 4);
            Assert.IsNull(p.Ghost);
            var line = p.Paths.Single().Points;
            var corner = new Vec3(T.PlayLength / 2, T.PlayWidth / 2, T.BallRadius);
            Assert.Less((line[line.Count - 1] - corner).Horizontal.Length, 0.12);
        }

        [Test]
        public void BackHandEnglish_KeepsCueBallNearAimLine()
        {
            double Deviation(double heading)
            {
                var r = Sim.Simulate(new[] { Shots.At(T, 0, 0) }, 0, new ShotParams(heading, 0, 0.5, 0, 3), CueSpec.Pool);
                return Math.Abs(Shots.AngleDeg(Shots.After(r, 0, 0).Velocity));
            }
            // Кий сдвинут параллельно — биток сносит на ~3°; повёрнут вокруг мостика — меньше градуса.
            Assert.Greater(Deviation(0), 2.5);
            Assert.Less(Deviation(ShotParams.PivotHeading(0, 0.5, T.BallRadius)), 1.0);
        }

        // Где биток на самом деле коснулся прицельного шара (центр битка), null — не коснулся.
        private static Vec3? ContactAt(BallState[] balls, in ShotParams shot)
        {
            var r = Sim.Simulate(balls, 0, shot, CueSpec.Pool);
            foreach (var e in r.Events)
                if (e.Type == ShotEventType.BallBall && (e.Ball == 0 || e.Other == 0)) return r.Sample(0, e.Time).Position;
            return null;
        }

        [Test]
        public void Steer_BringsSpinShotIntoTheGhost()
        {
            var balls = new[] { Shots.At(T, -0.9, 0), Shots.At(T, 0.6, 0.3) };
            // Почти краешек: линия прицела проходит в 0,9·2R от центра прицельного шара.
            double distance = Math.Sqrt(1.5 * 1.5 + 0.3 * 0.3);
            double aim = Math.Atan2(0.3, 1.5) - Math.Asin(0.9 * 2 * T.BallRadius / distance);
            var ghost = Build(balls, aim).Ghost.Value;
            foreach (double side in new[] { -0.5, 0.5 })
                foreach (double speed in new[] { 1.0, 4.0 })
                {
                    string at = $"side {side} speed {speed}";
                    var shot = new ShotParams(ShotParams.PivotHeading(aim, side, T.BallRadius), 3 * Math.PI / 180, side, 0, speed);
                    var raw = ContactAt(balls, shot);
                    var steered = ContactAt(balls, AimPreview.Steer(Sim, balls, 0, shot, CueSpec.Pool, aim));
                    Assert.IsNotNull(steered, at);
                    Assert.Less((steered.Value - ghost).Horizontal.Length, 0.0015, at);
                    // Без помощи медленный биток с винтом заметно уходит от призрака (подкрутка траектории).
                    if (speed < 2) Assert.IsTrue(raw == null || (raw.Value - ghost).Horizontal.Length > 0.003, at);
                }
        }

        [Test]
        public void Steer_LeavesMasseAlone()
        {
            var balls = new[] { Shots.At(T, -0.9, 0), Shots.At(T, 0.6, 0) };
            var shot = new ShotParams(0, 40 * Math.PI / 180, 0.4, 0, 3);
            Assert.AreEqual(shot.Heading, AimPreview.Steer(Sim, balls, 0, shot, CueSpec.Pool, 0).Heading);
        }
    }
}
