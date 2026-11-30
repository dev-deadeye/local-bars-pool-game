using System.Reflection;
using LocalBarsPool.Bots;
using LocalBarsPool.Game;
using UnityEngine;

// Проверка бота агентом в Play Mode:
//   unity command script run --file AgentScripts/BotCheck.cs --entry BotCheck.Enable --args '[2]'   — бот-соперник уровня 0–2
//   --entry BotCheck.State — режим, сообщение, чей ход; --entry BotCheck.Bench --args '[3]' — время раздумья на текущей позиции
public static class BotCheck
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    public static string Enable(int level)
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        t.GetField("vsBot", Any).SetValue(mode, true);
        t.GetField("botLevel", Any).SetValue(mode, (BotLevel)level);
        t.GetMethod("NewBot", Any).Invoke(mode, null);
        t.GetMethod("StartTurn", Any).Invoke(mode, null);
        return State();
    }

    public static string State()
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        return $"{t.GetField("mode", Any).GetValue(mode)} | бьёт {frame.Shooter + 1} | {t.GetField("message", Any).GetValue(mode)}";
    }

    public static string Bench(int n)
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        var bot = (Bot)t.GetField("bot", Any).GetValue(mode);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int sims = 0;
        for (int i = 0; i < n; i++) sims = bot.Think(frame.Snapshot()).Simulations;
        return $"{watch.Elapsed.TotalMilliseconds / n:F0} ms, {sims} симуляций";
    }

    // Сменить игру (0 — пирамида, 1–3 — 8-ball) и начать новый матч.
    public static string Game(int kind)
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        t.GetField("kind", Any).SetValue(mode, (LocalBarsPool.Rules.GameKind)kind);
        t.GetMethod("NewMatch", Any).Invoke(mode, null);
        return State();
    }

    // Замедлить игру (для снимков агентом: команды CLI идут по секунде).
    public static string Slow(float scale)
    {
        Time.timeScale = scale;
        return State();
    }

    // Досмотреть текущий удар мгновенно: следующий кадр уже судит.
    public static string SkipRoll()
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var current = (LocalBarsPool.Physics.ShotResult)t.GetField("current", Any).GetValue(mode);
        if (current != null) t.GetField("time", Any).SetValue(mode, current.Duration);
        return State();
    }

    public static string Next()
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        typeof(TrainingMode).GetMethod("NextFrame", Any).Invoke(mode, null);
        return State();
    }

    // Ход за игрока 1 вторым ботом-профи (для прогона матча агентом), затем удар катится мгновенно.
    public static string AutoTurn()
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        string state = t.GetField("mode", Any).GetValue(mode).ToString();
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        if (state == "Rolling" || state == "Replay") return SkipRoll();
        if (state == "FrameOver")
        {
            t.GetMethod("NextFrame", Any).Invoke(mode, null);
            return State();
        }
        int actor = frame.Choice?.Chooser ?? frame.Shooter;
        if (actor != 0 || state == "BotThink" || state == "BotAim" || state == "Results" || state == "Setup") return State();
        var spec = frame.Spec;
        bool pool = frame is LocalBarsPool.Rules.EightBall;
        var helper = new Bot(spec, pool ? LocalBarsPool.Physics.PhysicsParams.Pool : LocalBarsPool.Physics.PhysicsParams.Pyramid,
            pool ? LocalBarsPool.Physics.CueSpec.Pool : LocalBarsPool.Physics.CueSpec.Pyramid, pool ? 8.5 : 7.0, BotLevel.Pro, 7);
        var move = helper.Think(frame);
        if (frame.Choice != null)
        {
            if (move.PenaltyBall >= 0) frame.ChoosePenaltyBall(move.PenaltyBall);
            else frame.Choose(move.Option.Value);
            t.GetMethod("StartTurn", Any).Invoke(mode, null);
            return "решение | " + State();
        }
        if (move.Place.HasValue) frame.PlaceCueBall(move.Call.CueBall, move.Place.Value.X, move.Place.Value.Y);
        t.GetField("cueBall", Any).SetValue(mode, move.Call.CueBall);
        t.GetField("call", Any).SetValue(mode, move.Call);
        t.GetMethod("Strike", Any).Invoke(mode, new object[] { helper.Execute(move.Shot) });
        return "удар | " + SkipRoll();
    }

    public static string Setup(int kind, int level, int race)
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        t.GetField("kind", Any).SetValue(mode, (LocalBarsPool.Rules.GameKind)kind);
        t.GetField("botLevel", Any).SetValue(mode, (BotLevel)level);
        t.GetField("raceTo", Any).SetValue(mode, race);
        t.GetMethod("NewMatch", Any).Invoke(mode, null);
        return State();
    }

    // Как выбор в меню «Соперник: нет — тренировка» с лузами пирамиды и «Играть».
    public static string Training(int kind, bool amateur)
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        t.GetField("kind", Any).SetValue(mode, (LocalBarsPool.Rules.GameKind)kind);
        t.GetField("practice", Any).SetValue(mode, true);
        t.GetField("vsBot", Any).SetValue(mode, false);
        t.GetField("amateurPockets", Any).SetValue(mode, amateur);
        t.GetMethod("NewMatch", Any).Invoke(mode, null);
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        return State() + " | стол " + frame.Spec.Id + ", угловая луза " + frame.Spec.CornerPocket.Mouth * 1000 + " мм";
    }
}
