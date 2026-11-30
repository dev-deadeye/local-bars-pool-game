using System.Linq;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    /// <summary>Сетевой матч: удар в байтах туда-обратно и одинаковый матч у хоста и гостя по одному журналу.</summary>
    public class MatchLogTests
    {
        private static void AssertSame(ShotResult a, ShotResult b)
        {
            Assert.AreEqual(a.BallCount, b.BallCount);
            Assert.AreEqual(a.Duration, b.Duration);
            Assert.AreEqual(a.Miscue, b.Miscue);
            CollectionAssert.AreEqual(a.Events.Select(e => e.ToString()), b.Events.Select(e => e.ToString()));
            for (int i = 0; i < a.BallCount; i++)
            {
                Assert.AreEqual(a.FinalStates[i].Position.X, b.FinalStates[i].Position.X);
                Assert.AreEqual(a.FinalStates[i].Position.Y, b.FinalStates[i].Position.Y);
                Assert.AreEqual(a.FinalStates[i].Motion, b.FinalStates[i].Motion);
                Assert.AreEqual(a.Trajectory(i).Count, b.Trajectory(i).Count);
                foreach (double t in new[] { 0.0, 0.1, 0.37, a.Duration / 2, a.Duration })
                {
                    var pa = a.Sample(i, t).Position;
                    var pb = b.Sample(i, t).Position;
                    Assert.AreEqual(pa.X, pb.X);
                    Assert.AreEqual(pa.Y, pb.Y);
                    Assert.AreEqual(pa.Z, pb.Z);
                }
            }
        }

        [Test]
        public void ShotRecord_RoundTrip_SameShotAndSameVerdict()
        {
            foreach (var (spec, kind, physics, cue) in new[]
                     {
                         (TableSpec.Pool9Ft, GameKind.EightBallWpa, PhysicsParams.Pool, CueSpec.Pool),
                         (TableSpec.Pyramid12Ft, GameKind.FreePyramid, PhysicsParams.Pyramid, CueSpec.Pyramid),
                     })
            {
                var sim = new ShotSimulator(spec, physics);
                var host = FrameRules.Create(kind, spec, 0, 7);
                var guest = FrameRules.Create(kind, spec, 0, 7);
                var shot = sim.Simulate(host.Balls, 0, new ShotParams(0.004, 0.05, 0.1, 0.2, 8), cue);
                byte[] bytes = ShotRecord.Write(shot);
                Assert.Less(bytes.Length, 200_000, "удар разбоя должен быть компактным");
                var copy = ShotRecord.Read(bytes, sim.Model);
                AssertSame(shot, copy);
                var a = host.Judge(shot, new ShotCall(0));
                var b = guest.Judge(copy, new ShotCall(0));
                Assert.AreEqual(a.Message, b.Message);
                Assert.AreEqual(host.Shooter, guest.Shooter);
                for (int i = 0; i < 16; i++) Assert.AreEqual(host.Balls[i].Position.X, guest.Balls[i].Position.X);
            }
        }

        [Test]
        public void SameLog_SameMatch_OnBothPeers()
        {
            var spec = TableSpec.Pool9Ft;
            var sim = new ShotSimulator(spec, PhysicsParams.Pool);
            var start = new MatchAction { Type = MatchActionType.Start, Kind = GameKind.EightBallApa, TableId = spec.Id, RaceTo = 2, Breaker = 0, Seed = 42 };
            var host = new Match(start.Kind, spec, start.RaceTo, start.Breaker, start.Seed);
            var guest = new Match(start.Kind, spec, start.RaceTo, start.Breaker, start.Seed);

            // Хост: разбой, потом у следующего игрока выходит время, потом пара ударов того, чей ход.
            for (int step = 0; step < 6; step++)
            {
                var frame = host.Frame;
                MatchAction a;
                if (step == 1)
                    a = new MatchAction { Type = MatchActionType.Timeout, Seat = MatchLog.Actor(frame) };
                else if (frame.Choice != null)
                    a = new MatchAction { Type = MatchActionType.Choose, Seat = frame.Choice.Chooser, Option = frame.Choice.Options[0] };
                else if (frame.Placement != CueBallPlacement.None && step % 2 == 0)
                {
                    var at = frame.NearestPlace(0, -0.6, 0.1, true);
                    a = new MatchAction { Type = MatchActionType.Place, Seat = frame.Shooter, CueBall = 0, X = at.X, Y = at.Y };
                }
                else
                {
                    var shot = new ShotParams(0.01 + step * 0.3, 0.05, 0, 0, step == 0 ? 8 : 3);
                    a = new MatchAction { Type = MatchActionType.Shot, Seat = frame.Shooter, CueBall = 0, Shot = shot };
                    a.Result = ShotRecord.Write(sim.Simulate(frame.Balls, 0, shot, CueSpec.Pool));
                }
                Assert.IsNull(MatchLog.Validate(host, a), $"шаг {step}: {a.Type}");
                var hostVerdict = MatchLog.Apply(host, a, sim.Model);
                // Гость получает действие байтами.
                var received = MatchAction.FromBytes(a.ToBytes());
                var guestVerdict = MatchLog.Apply(guest, received, sim.Model);
                Assert.AreEqual(hostVerdict?.Message, guestVerdict?.Message, $"шаг {step}");
                Assert.AreEqual(host.Frame.Shooter, guest.Frame.Shooter);
                Assert.AreEqual(host.Frame.Placement, guest.Frame.Placement);
                Assert.AreEqual(host.Frame.Choice?.Kind, guest.Frame.Choice?.Kind);
                for (int i = 0; i < 16; i++)
                {
                    Assert.AreEqual(host.Frame.Balls[i].Position.X, guest.Frame.Balls[i].Position.X);
                    Assert.AreEqual(host.Frame.Balls[i].Motion, guest.Frame.Balls[i].Motion);
                }
            }
        }

        [Test]
        public void Validate_RejectsWrongSeatAndBadShots()
        {
            var spec = TableSpec.Pool9Ft;
            var match = new Match(GameKind.EightBallCallEight, spec, 1, 0, 5);
            var good = new MatchAction { Type = MatchActionType.Shot, Seat = 0, CueBall = 0, Shot = new ShotParams(0, 0.05, 0, 0, 6) };
            Assert.IsNull(MatchLog.Validate(match, good));
            Assert.IsNotNull(MatchLog.Validate(match, new MatchAction { Type = MatchActionType.Shot, Seat = 1, CueBall = 0, Shot = good.Shot }));
            Assert.IsNotNull(MatchLog.Validate(match, new MatchAction { Type = MatchActionType.Shot, Seat = 0, CueBall = 0, Shot = new ShotParams(double.NaN, 0, 0, 0, 6) }));
            Assert.IsNotNull(MatchLog.Validate(match, new MatchAction { Type = MatchActionType.Shot, Seat = 0, CueBall = 0, Shot = new ShotParams(0, 0, 0, 0, 40) }));
            Assert.IsNotNull(MatchLog.Validate(match, new MatchAction { Type = MatchActionType.Shot, Seat = 0, CueBall = 3, Shot = good.Shot }));
            Assert.IsNotNull(MatchLog.Validate(match, new MatchAction { Type = MatchActionType.NextFrame, Seat = 0 }));
            Assert.IsNotNull(MatchLog.Validate(match, new MatchAction { Type = MatchActionType.Choose, Seat = 0, Option = ChoiceOption.Shoot }));
        }

        [Test]
        public void Timeout_OnOpenTable_IsAFoulAndPassesTheTurn()
        {
            var spec = TableSpec.Pool9Ft;
            var sim = new ShotSimulator(spec, PhysicsParams.Pool);
            var match = new Match(GameKind.EightBallApa, spec, 1, 0, 9);
            var breakShot = new MatchAction { Type = MatchActionType.Shot, Seat = 0, CueBall = 0, Shot = new ShotParams(0.003, 0.05, 0, 0, 8) };
            breakShot.Result = ShotRecord.Write(sim.Simulate(match.Frame.Balls, 0, breakShot.Shot, CueSpec.Pool));
            MatchLog.Apply(match, breakShot, sim.Model);
            if (match.Frame.Choice != null) MatchLog.Apply(match, new MatchAction { Type = MatchActionType.Choose, Seat = match.Frame.Choice.Chooser, Option = match.Frame.Choice.Options[0] }, sim.Model);
            int shooter = match.Frame.Shooter;
            var verdict = MatchLog.Apply(match, new MatchAction { Type = MatchActionType.Timeout, Seat = shooter }, sim.Model);
            Assert.IsTrue(verdict.Foul, verdict.Message);
            Assert.AreEqual(1 - shooter, match.Frame.Shooter);
            Assert.AreEqual(CueBallPlacement.Anywhere, match.Frame.Placement);
        }
    }
}
