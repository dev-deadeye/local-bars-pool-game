using System;
using System.Linq;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    /// <summary>Судейство на настоящих ударах физики: позиции подобраны так, чтобы исход был однозначным.</summary>
    internal static class Play
    {
        /// <summary>16 шаров: указанные стоят, остальные убраны со стола.</summary>
        public static BallState[] Only(TableSpec t, params (int ball, double x, double y)[] placed)
        {
            var balls = new BallState[16];
            for (int i = 0; i < 16; i++) balls[i] = new BallState { Motion = BallMotion.Pocketed };
            foreach (var p in placed) balls[p.ball] = BallState.AtRest(p.x, p.y, t.BallRadius);
            return balls;
        }

        public static double Heading(BallState from, BallState to) =>
            Math.Atan2(to.Position.Y - from.Position.Y, to.Position.X - from.Position.X);

        public static Verdict Shoot(FrameRules rules, ShotSimulator sim, ShotCall call, double heading, double speed, double height = 0)
        {
            var cue = rules.Spec.Id.StartsWith("pyramid") ? CueSpec.Pyramid : CueSpec.Pool;
            var result = sim.Simulate(rules.Balls, call.CueBall, new ShotParams(heading, 0, 0, height, speed), cue);
            return rules.Judge(result, call);
        }

        public static Verdict At(FrameRules rules, ShotSimulator sim, int cueBall, int target, double speed, ShotCall call = null) =>
            Shoot(rules, sim, call ?? new ShotCall(cueBall), Heading(rules.Balls[cueBall], rules.Balls[target]), speed);
    }

    public class FreePyramidTests
    {
        private static readonly TableSpec T = TableSpec.Pyramid12Ft;
        private static ShotSimulator Sim() => new ShotSimulator(T, PhysicsParams.Pyramid);
        private static double L => T.PlayLength / 2;
        private static double W => T.PlayWidth / 2;

        [Test]
        public void StrongBreak_IsLegal_SoftBreak_IsPenalised()
        {
            var strong = new FreePyramid(T, 0, 3);
            var verdict = Play.Shoot(strong, Sim(), new ShotCall(0), 0, 6.0);
            Assert.IsFalse(verdict.Foul, verdict.Message);
            Assert.IsFalse(strong.IsBreak);

            var soft = new FreePyramid(T, 0, 3);
            verdict = Play.Shoot(soft, Sim(), new ShotCall(0), 0, 0.6);
            Assert.IsTrue(verdict.Foul);
            Assert.AreEqual(ChoiceKind.PenaltyBall, soft.Choice.Kind);
            Assert.AreEqual(1, soft.Choice.Chooser);
            soft.ChoosePenaltyBall(15);
            Assert.AreEqual(1, soft.Score(1));
            Assert.AreEqual(ChoiceKind.PyramidBreakFoul, soft.Choice.Kind);
            soft.Choose(ChoiceOption.RerackAndPassBreak);
            Assert.IsTrue(soft.IsBreak);
            Assert.AreEqual(0, soft.Shooter);
            Assert.AreEqual(CueBallPlacement.House, soft.Placement);
            Assert.AreEqual(15, soft.Balls.Count(b => b.InPlay));
        }

        [Test]
        public void PocketedBall_ScoresAndShooterContinues_WithAnyBallAsCueBall()
        {
            var rules = new FreePyramid(T, 0, 1);
            // Белый шар 5 — биток, шар 9 у угловой лузы 3 на её оси.
            rules.Arrange(Play.Only(T, (0, -1, 0), (5, L - 0.6, W - 0.6), (9, L - 0.3, W - 0.3)));
            Assert.IsTrue(rules.AnyCueBall);
            var verdict = Play.At(rules, Sim(), 5, 9, 1.5);
            Assert.IsFalse(verdict.Foul, verdict.Message);
            CollectionAssert.Contains(verdict.Scored, 9);
            Assert.AreEqual(1, rules.Score(0));
            Assert.AreEqual(0, rules.Shooter);
        }

        [Test]
        public void SoftTouchWithoutRails_BreaksRule20()
        {
            var rules = new FreePyramid(T, 0, 1);
            rules.Arrange(Play.Only(T, (0, 0.3, 0.2), (1, 0.5, 0.2)));
            var verdict = Play.At(rules, Sim(), 0, 1, 0.25);
            Assert.IsTrue(verdict.Foul, verdict.Message);
            StringAssert.Contains("п. 20", verdict.Message);
        }

        [Test]
        public void BallBouncingBetweenLongRails_CompletesTheShot()
        {
            var rules = new FreePyramid(T, 0, 1);
            rules.Arrange(Play.Only(T, (0, 0.6, -0.3), (1, 0.6, 0)));
            var verdict = Play.At(rules, Sim(), 0, 1, 3.0);
            Assert.IsFalse(verdict.Foul, verdict.Message);
            Assert.AreEqual(1, rules.Shooter, "ничего не забито — ход переходит");
        }

        [Test]
        public void BallCrossingCentreLineThenRail_CompletesTheShot()
        {
            // Прицельный пересекает центральную линию и доходит до правого короткого борта (п. 20, вариант 3а).
            var rules = new FreePyramid(T, 0, 1);
            rules.Arrange(Play.Only(T, (0, -0.6, 0.1), (1, -0.3, 0.1)));
            var verdict = Play.At(rules, Sim(), 0, 1, 2.0);
            Assert.IsFalse(verdict.Foul, verdict.Message);
        }

        [Test]
        public void MissingEveryBall_IsAFoul()
        {
            var rules = new FreePyramid(T, 0, 1);
            rules.Arrange(Play.Only(T, (0, 0, 0), (1, 0.5, 0.5)));
            var verdict = Play.Shoot(rules, Sim(), new ShotCall(0), Math.PI, 1.0);
            Assert.IsTrue(verdict.Foul);
            rules.ChoosePenaltyBall(1);
            Assert.AreEqual(ChoiceKind.WhoShoots, rules.Choice.Kind);
            rules.Choose(ChoiceOption.Pass);
            Assert.AreEqual(0, rules.Shooter, "соперник отдал удар нарушителю");
        }

        [Test]
        public void Snapshot_IsIndependentOfTheLiveFrame()
        {
            var rules = new FreePyramid(T, 0, 1);
            rules.Arrange(Play.Only(T, (0, L - 0.6, W - 0.6), (9, L - 0.3, W - 0.3)));
            var before = rules.Snapshot();
            Play.At(rules, Sim(), 0, 9, 1.5);
            Assert.AreEqual(1, rules.Score(0));
            Assert.AreEqual(0, ((FreePyramid)before).Score(0));
            Assert.IsTrue(before.Balls[9].InPlay);
        }

        [Test]
        public void BallInHand_SnapsToTheHouseAndAwayFromBalls()
        {
            var rules = new FreePyramid(T, 0, 1);
            // Тянем биток на середину стола — он упирается в линию дома.
            var p = rules.NearestPlace(0, 0.5, 0.1, true);
            Assert.Less(p.X, -T.PlayLength / 4);
            Assert.IsTrue(rules.CanPlace(0, p.X, p.Y));
            // Тянем в шар — встаёт рядом с ним.
            rules.Arrange(Play.Only(T, (0, -1.2, 0), (5, -1.0, 0)), CueBallPlacement.House);
            p = rules.NearestPlace(0, -1.0, 0, true);
            Assert.IsTrue(rules.CanPlace(0, p.X, p.Y));
            Assert.AreEqual(T.BallDiameter, (p - rules.Balls[5].Position).Length, 0.002);
        }

        [Test]
        public void Spotting_PutsBallsOnTheSpotLineTouchingEachOther()
        {
            var balls = Play.Only(T, (1, L / 2, 0));
            balls[2].Motion = BallMotion.Pocketed;
            balls[3].Motion = BallMotion.Pocketed;
            Spotting.Spot(T, balls, new[] { 2, 3 });
            double d = T.BallDiameter;
            Assert.Greater(balls[2].Position.X, L / 2 + d);
            Assert.AreEqual(0, balls[2].Position.Y, 1e-12);
            Assert.AreEqual(d, balls[3].Position.X - balls[2].Position.X, 1e-4);

            var single = Play.Only(T);
            Spotting.Spot(T, single, new[] { 4 });
            Assert.AreEqual(L / 2, single[4].Position.X, 1e-12);
        }
    }

    public class EightBallTests
    {
        private static readonly TableSpec T = TableSpec.Pool9Ft;
        private static ShotSimulator Sim() => new ShotSimulator(T, PhysicsParams.Pool);
        private static double L => T.PlayLength / 2;
        private static double W => T.PlayWidth / 2;

        private static EightBall Rules(GameKind kind, params (int, double, double)[] balls)
        {
            var rules = new EightBall(T, kind, 0, 1);
            rules.Arrange(Play.Only(T, balls));
            return rules;
        }

        [Test]
        public void Rack_HasEightInTheMiddleAndOneOfEachGroupInBackCorners()
        {
            var balls = Racks.EightBall(T, 5);
            var slots = Racks.Triangle(T, 5);
            Assert.AreEqual(slots[5].Position.X, balls[8].Position.X, 1e-12);
            var corners = Enumerable.Range(1, 15).Where(b => (balls[b].Position - slots[11].Position).Length < 1e-12 ||
                (balls[b].Position - slots[15].Position).Length < 1e-12).ToArray();
            Assert.AreEqual(2, corners.Length);
            Assert.AreNotEqual(EightBall.GroupOfBall(corners[0]), EightBall.GroupOfBall(corners[1]));
        }

        [Test]
        public void HardBreak_IsLegalAndLeavesTableOpen()
        {
            var rules = new EightBall(T, GameKind.EightBallWpa, 0, 3);
            var verdict = Play.Shoot(rules, Sim(), new ShotCall(0), 0, 8.0, 0.1);
            Assert.IsFalse(verdict.Foul, verdict.Message);
            Assert.IsTrue(rules.OpenTable);
        }

        [Test]
        public void HittingEightFirstOnOpenTable_GivesBallInHand()
        {
            var rules = Rules(GameKind.EightBallCallEight, (0, -0.5, 0), (8, 0, 0), (3, 0.6, 0.3));
            var verdict = Play.At(rules, Sim(), 0, 8, 0.5);
            Assert.IsTrue(verdict.Foul);
            Assert.AreEqual(1, rules.Shooter);
            Assert.AreEqual(CueBallPlacement.Anywhere, rules.Placement);
        }

        [Test]
        public void PocketingEightEarly_LosesTheRack()
        {
            var rules = Rules(GameKind.EightBallCallEight, (0, L - 0.6, W - 0.6), (8, L - 0.3, W - 0.3), (3, -0.6, 0.3));
            var verdict = Play.At(rules, Sim(), 0, 8, 1.5);
            Assert.IsTrue(verdict.FrameOver);
            Assert.AreEqual(1, verdict.Winner);
        }

        [Test]
        public void FirstPocketedBall_PicksTheGroup()
        {
            var rules = Rules(GameKind.EightBallCallEight, (0, L - 0.6, W - 0.6), (3, L - 0.3, W - 0.3), (8, -0.6, 0.3), (12, -0.6, -0.3));
            var verdict = Play.At(rules, Sim(), 0, 3, 1.5);
            Assert.IsFalse(verdict.Foul, verdict.Message);
            Assert.AreEqual(Group.Solids, rules.GroupOf(0));
            Assert.AreEqual(Group.Stripes, rules.GroupOf(1));
            Assert.AreEqual(0, rules.Shooter);
        }

        [Test]
        public void Wpa_CalledPocketMatters()
        {
            var made = Rules(GameKind.EightBallWpa, (0, L - 0.6, W - 0.6), (3, L - 0.3, W - 0.3), (8, -0.6, 0.3));
            Play.At(made, Sim(), 0, 3, 1.5, new ShotCall(0) { Ball = 3, Pocket = 3 });
            Assert.AreEqual(0, made.Shooter);

            var wrong = Rules(GameKind.EightBallWpa, (0, L - 0.6, W - 0.6), (3, L - 0.3, W - 0.3), (8, -0.6, 0.3));
            var verdict = Play.At(wrong, Sim(), 0, 3, 1.5, new ShotCall(0) { Ball = 3, Pocket = 5 });
            Assert.IsFalse(verdict.Foul);
            Assert.AreEqual(1, wrong.Shooter, "заказ не выполнен — ход переходит без фола");
        }

        [Test]
        public void NoRailAfterContact_IsFoulInWpaButNotInApa()
        {
            var wpa = Rules(GameKind.EightBallWpa, (0, 0.3, 0.2), (3, 0.5, 0.2), (8, -0.6, 0.3));
            Assert.IsTrue(Play.At(wpa, Sim(), 0, 3, 0.2, new ShotCall(0) { Ball = 3, Pocket = 3 }).Foul);
            var apa = Rules(GameKind.EightBallApa, (0, 0.3, 0.2), (3, 0.5, 0.2), (8, -0.6, 0.3));
            Assert.IsFalse(Play.At(apa, Sim(), 0, 3, 0.2).Foul);
        }

        [Test]
        public void EightInCalledPocketAfterGroup_WinsAndUncalledPocket_Loses()
        {
            var win = Rules(GameKind.EightBallCallEight, (0, L - 0.6, W - 0.6), (8, L - 0.3, W - 0.3));
            win.AssignGroups(0, Group.Solids);
            Assert.IsTrue(win.MustCallPocket);
            var verdict = Play.At(win, Sim(), 0, 8, 1.5, new ShotCall(0) { Ball = 8, Pocket = 3 });
            Assert.IsTrue(verdict.FrameOver);
            Assert.AreEqual(0, verdict.Winner);

            var lose = Rules(GameKind.EightBallCallEight, (0, L - 0.6, W - 0.6), (8, L - 0.3, W - 0.3));
            lose.AssignGroups(0, Group.Solids);
            verdict = Play.At(lose, Sim(), 0, 8, 1.5, new ShotCall(0) { Ball = 8, Pocket = 0 });
            Assert.AreEqual(1, verdict.Winner);
        }

        [Test]
        public void NoCallVariant_EightCountsInAnyPocket()
        {
            // Вариант «без заказа» (барный): восьмёрку не называют, она засчитывается в любую лузу.
            var rules = Rules(GameKind.EightBallApa, (0, L - 0.6, W - 0.6), (8, L - 0.3, W - 0.3));
            rules.AssignGroups(0, Group.Solids);
            Assert.IsTrue(rules.ShootingEight(0));
            Assert.IsFalse(rules.MustCallPocket);
            var verdict = Play.At(rules, Sim(), 0, 8, 1.5);
            Assert.IsTrue(verdict.FrameOver);
            Assert.AreEqual(0, verdict.Winner);
        }

        [Test]
        public void OnlyOwnBallsAndEightAfterGroupCanBeCalled()
        {
            var rules = Rules(GameKind.EightBallWpa, (0, -0.5, 0), (3, 0, 0), (11, 0.3, 0), (8, 0.6, 0));
            Assert.IsTrue(rules.Callable(0, 3));
            Assert.IsFalse(rules.Callable(0, 8), "на открытом столе восьмёрку не заказывают");
            Assert.IsFalse(rules.Callable(0, 0), "битком не заказывают");
            rules.AssignGroups(0, Group.Stripes);
            Assert.IsFalse(rules.Callable(0, 3));
            Assert.IsTrue(rules.Callable(0, 11));
            Assert.IsTrue(rules.Callable(1, 3));
        }

        [Test]
        public void Match_AlternatesBreaksAndEndsAtRaceTo()
        {
            var match = new Match(GameKind.EightBallApa, T, 2, 0, 9);
            Assert.AreEqual(0, match.Frame.Breaker);
            var frame = (EightBall)match.Frame;
            frame.Arrange(Play.Only(T, (0, L - 0.6, W - 0.6), (8, L - 0.3, W - 0.3)));
            frame.AssignGroups(0, Group.Stripes);
            Play.At(frame, Sim(), 0, 8, 1.5, new ShotCall(0) { Ball = 8, Pocket = 3 });
            match.NextFrame();
            Assert.AreEqual(1, match.Frames(0));
            Assert.AreEqual(1, match.Frame.Breaker);
            Assert.IsFalse(match.Over);
        }
    }
}
