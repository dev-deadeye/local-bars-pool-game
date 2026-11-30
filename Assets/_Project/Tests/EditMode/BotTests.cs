using System;
using System.Linq;
using LocalBarsPool.Bots;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class BotTests
    {
        private static readonly TableSpec Pool = TableSpec.Pool9Ft;

        public static Bot NewBot(GameKind kind, TableSpec spec, BotLevel level, int seed) =>
            kind == GameKind.FreePyramid
                ? new Bot(spec, PhysicsParams.Pyramid, CueSpec.Pyramid, 7.0, level, seed)
                : new Bot(spec, PhysicsParams.Pool, CueSpec.Pool, 8.5, level, seed);

        /// <summary>Ход бота целиком: решение или удар с ошибкой исполнения, удар судится по правилам.</summary>
        public static void Play(FrameRules frame, Bot bot, ShotSimulator simulator, CueSpec cue)
        {
            var move = bot.Think(frame);
            if (frame.Choice != null)
            {
                if (move.PenaltyBall >= 0) frame.ChoosePenaltyBall(move.PenaltyBall);
                else frame.Choose(move.Option.Value);
                return;
            }
            if (move.Place.HasValue) frame.PlaceCueBall(move.Call.CueBall, move.Place.Value.X, move.Place.Value.Y);
            var result = simulator.Simulate(frame.Balls, move.Call.CueBall, bot.Execute(move.Shot), cue);
            frame.Judge(result, move.Call);
        }

        /// <summary>Партия бот против бота; возвращает победителя (−1 — не доиграли за maxMoves ходов).</summary>
        public static int PlayFrame(GameKind kind, TableSpec spec, Bot[] bots, uint seed, int maxMoves, out int moves)
        {
            bool pyramid = kind == GameKind.FreePyramid;
            var frame = FrameRules.Create(kind, spec, (int)(seed % 2), seed);
            var simulator = new ShotSimulator(spec, pyramid ? PhysicsParams.Pyramid : PhysicsParams.Pool);
            var cue = pyramid ? CueSpec.Pyramid : CueSpec.Pool;
            for (moves = 0; moves < maxMoves && !frame.Over; moves++)
                Play(frame, bots[frame.Choice?.Chooser ?? frame.Shooter], simulator, cue);
            return frame.Over ? frame.Winner : -1;
        }

        private static BallState[] Only(TableSpec spec, params (int ball, double x, double y)[] placed)
        {
            var balls = new BallState[16];
            for (int i = 0; i < 16; i++) balls[i] = new BallState { Position = new Vec3(0, 0, spec.BallRadius), Motion = BallMotion.Pocketed };
            foreach (var (ball, x, y) in placed) balls[ball] = Shots.At(spec, x, y);
            return balls;
        }

        [Test]
        public void EasyStraightShot_IsCalledAndPotted()
        {
            double x = Pool.PlayLength / 2 - 0.4, y = Pool.PlayWidth / 2 - 0.4;
            var frame = FrameRules.Create(GameKind.EightBallWpa, Pool, 0, 1);
            frame.Arrange(Only(Pool, (0, x - 0.5, y - 0.5), (1, x, y), (8, -0.8, -0.3)));
            var bot = NewBot(GameKind.EightBallWpa, Pool, BotLevel.Pro, 1);
            var move = bot.Think(frame);
            Assert.AreEqual(1, move.Call.Ball);
            Assert.AreEqual(3, move.Call.Pocket);
            var r = new ShotSimulator(Pool, PhysicsParams.Pool).Simulate(frame.Balls, 0, move.Shot, CueSpec.Pool);
            Assert.AreEqual(3, Shots.PocketOf(r, 1));
            Assert.AreEqual(-1, Shots.PocketOf(r, 0), "биток не должен упасть");
        }

        [Test]
        public void BallInHand_PlacesAndPots()
        {
            var frame = FrameRules.Create(GameKind.EightBallCallEight, Pool, 0, 2);
            frame.Arrange(Only(Pool, (0, -0.6, 0), (3, 0.3, 0.2), (12, 0.7, -0.4), (8, -0.2, -0.45)), CueBallPlacement.Anywhere);
            var bot = NewBot(GameKind.EightBallCallEight, Pool, BotLevel.Pro, 2);
            var move = bot.Think(frame);
            Assert.IsTrue(move.Place.HasValue);
            frame.PlaceCueBall(0, move.Place.Value.X, move.Place.Value.Y);
            var r = new ShotSimulator(Pool, PhysicsParams.Pool).Simulate(frame.Balls, 0, move.Shot, CueSpec.Pool);
            Assert.IsTrue(r.Events.Any(e => e.Type == ShotEventType.Pocketed && e.Ball == move.Call.Ball && e.Ball != 0 && e.Ball != 8));
        }

        [Test]
        public void Pyramid_PenaltyAndWhoShoots_AreDecided()
        {
            var spec = TableSpec.Pyramid12Ft;
            var frame = FrameRules.Create(GameKind.FreePyramid, spec, 0, 3);
            frame.Arrange(Only(spec, (0, -1.0, 0), (1, 0.5, 0.3), (2, 0.9, -0.5), (3, 1.2, 0.6)));
            // Игрок 1 бьёт мимо всех шаров — штраф, игрок 2 снимает шар и решает, кто бьёт.
            var miss = new ShotSimulator(spec, PhysicsParams.Pyramid).Simulate(frame.Balls, 0, new ShotParams(Math.PI, 0.05, 0, 0, 0.5), CueSpec.Pyramid);
            frame.Judge(miss, new ShotCall(0));
            Assert.AreEqual(ChoiceKind.PenaltyBall, frame.Choice.Kind);
            var bot = NewBot(GameKind.FreePyramid, spec, BotLevel.Amateur, 3);
            var take = bot.Think(frame);
            Assert.IsTrue(take.PenaltyBall >= 0 && frame.Balls[take.PenaltyBall].InPlay);
            frame.ChoosePenaltyBall(take.PenaltyBall);
            var who = bot.Think(frame);
            Assert.IsTrue(who.Option == ChoiceOption.Shoot || who.Option == ChoiceOption.Pass);
        }

        [Test]
        public void NoviceBots_FinishFramesOfEveryGame()
        {
            foreach (GameKind kind in Enum.GetValues(typeof(GameKind)))
            {
                var spec = kind == GameKind.FreePyramid ? TableSpec.Pyramid12Ft : Pool;
                var bots = new[] { NewBot(kind, spec, BotLevel.Novice, 10), NewBot(kind, spec, BotLevel.Novice, 11) };
                int winner = PlayFrame(kind, spec, bots, 5, 600, out int moves);
                Assert.That(winner, Is.InRange(0, 1), $"{kind}: не доиграли за {moves} ходов");
            }
        }
    }
}
