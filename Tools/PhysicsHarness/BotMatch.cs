using System;
using System.Diagnostics;
using LocalBarsPool.Bots;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using LocalBarsPool.Tests;

// Матч ботов: ./test.sh bots <игра 0–3> <уровень A 0–2> <уровень B 0–2> <партий>
// Печатает победы, средние ходы за партию, среднее и худшее время раздумья бота.
public static class BotMatch
{
    public static void Run(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var kind = (GameKind)int.Parse(args[1]);
        var levels = new[] { (BotLevel)int.Parse(args[2]), (BotLevel)int.Parse(args[3]) };
        int frames = int.Parse(args[4]);
        var spec = kind == GameKind.FreePyramid ? TableSpec.Pyramid12Ft : TableSpec.Pool9Ft;
        var simulator = new ShotSimulator(spec, kind == GameKind.FreePyramid ? PhysicsParams.Pyramid : PhysicsParams.Pool);
        var cue = kind == GameKind.FreePyramid ? CueSpec.Pyramid : CueSpec.Pool;
        int[] wins = new int[2];
        int unfinished = 0, totalMoves = 0, thinks = 0;
        // По уровню: удары, удары с забитым шаром, фолы, удары-отыгрыши.
        var reasons = new System.Collections.Generic.Dictionary<string, int>();
        var shots = new int[2]; var made = new int[2]; var fouls = new int[2]; var safeties = new int[2]; var tries = new int[2]; var ideal = new int[2];
        double thinkTotal = 0, thinkWorst = 0;
        var clock = Stopwatch.StartNew();
        for (int f = 0; f < frames; f++)
        {
            // Уровни меняются местами через партию, чтобы разбой доставался обоим.
            int swap = f % 2;
            var bots = new[]
            {
                BotTests.NewBot(kind, spec, levels[swap], 100 + f),
                BotTests.NewBot(kind, spec, levels[1 - swap], 200 + f),
            };
            var frame = FrameRules.Create(kind, spec, 0, (uint)(1000 + f));
            int moves = 0;
            for (; moves < 600 && !frame.Over; moves++)
            {
                var bot = bots[frame.Choice?.Chooser ?? frame.Shooter];
                var watch = Stopwatch.StartNew();
                var move = bot.Think(frame);
                double ms = watch.Elapsed.TotalMilliseconds;
                thinkTotal += ms;
                thinkWorst = Math.Max(thinkWorst, ms);
                thinks++;
                if (frame.Choice != null)
                {
                    if (move.PenaltyBall >= 0) frame.ChoosePenaltyBall(move.PenaltyBall);
                    else frame.Choose(move.Option.Value);
                    continue;
                }
                if (move.Place.HasValue) frame.PlaceCueBall(move.Call.CueBall, move.Place.Value.X, move.Place.Value.Y);
                int me = frame.Shooter == 0 ? swap : 1 - swap;
                if (move.Call.Ball >= 0 && !frame.IsBreak)
                {
                    // Задуманный удар без ошибки исполнения: забивает ли он вообще.
                    tries[me]++;
                    var nominal = simulator.Simulate(frame.Balls, move.Call.CueBall, move.Shot, cue);
                    foreach (var e in nominal.Events)
                        if (e.Type == ShotEventType.Pocketed && e.Ball == move.Call.Ball && e.Other == move.Call.Pocket) { ideal[me]++; break; }
                }
                bool nominalFoul;
                {
                    var check = frame.Snapshot();
                    nominalFoul = check.Judge(simulator.Simulate(frame.Balls, move.Call.CueBall, move.Shot, cue), move.Call).Foul;
                }
                var result = simulator.Simulate(frame.Balls, move.Call.CueBall, bot.Execute(move.Shot), cue);
                int who = frame.Shooter == 0 ? swap : 1 - swap;
                var verdict = frame.Judge(result, move.Call);
                shots[who]++;
                if (verdict.Scored.Count > 0 && !verdict.Foul) made[who]++;
                if (verdict.Foul)
                {
                    fouls[who]++;
                    string reason = levels[who] + " " + (move.Call.Safety ? "отыгрыш" : move.Call.Ball >= 0 ? "в лузу" : "разбой") +
                                    (nominalFoul ? " (и задуманный с фолом)" : "") + ": " + verdict.Message.Split('.')[0];
                    reasons[reason] = reasons.TryGetValue(reason, out int n) ? n + 1 : 1;
                }
                if (move.Call.Safety) safeties[who]++;
            }
            totalMoves += moves;
            if (!frame.Over) unfinished++;
            else wins[frame.Winner == 0 ? swap : 1 - swap]++;
        }
        Console.WriteLine($"{kind}: {levels[0]} {wins[0]} — {wins[1]} {levels[1]}, не доиграно {unfinished}; " +
                          $"ходов за партию {(double)totalMoves / frames:F0}; раздумье среднее {thinkTotal / thinks:F0} мс, худшее {thinkWorst:F0} мс; " +
                          $"всего {clock.Elapsed.TotalSeconds:F0} с");
        foreach (var pair in reasons) Console.WriteLine($"  фол «{pair.Key}»: {pair.Value}");
        for (int i = 0; i < 2; i++)
            Console.WriteLine($"  {levels[i]}: ударов {shots[i]}, с забитым {made[i]} ({100.0 * made[i] / Math.Max(shots[i], 1):F0} %), " +
                              $"фолов {fouls[i]}, отыгрышей {safeties[i]}, задуманный удар забивает {ideal[i]} из {tries[i]}");
    }
}
