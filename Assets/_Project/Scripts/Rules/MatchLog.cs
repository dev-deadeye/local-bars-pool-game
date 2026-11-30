using System;
using System.IO;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    public enum MatchActionType : byte { Start, Place, Shot, Choose, Penalty, NextFrame, Timeout, Resign }

    /// <summary>
    /// Одно действие сетевого матча. Матч целиком — это Start (настройки, зерно, жребий) и действия по порядку:
    /// одинаковый журнал на двух компьютерах даёт одинаковый матч, поэтому по сети ходит только он.
    /// </summary>
    public sealed class MatchAction
    {
        private const byte Version = 1;

        public MatchActionType Type;
        /// <summary>Кто сделал: 0 — хост, 1 — гость.</summary>
        public int Seat;

        // Start
        public GameKind Kind;
        public string TableId = "";
        public int RaceTo = 1;
        public int Breaker;
        public uint Seed;
        /// <summary>Время на ход, с; 0 — без таймера.</summary>
        public int TurnSeconds;
        public string HostName = "", GuestName = "";

        // Place и Shot
        public int CueBall;
        public double X, Y;

        // Shot
        public ShotParams Shot;
        public int CallBall = -1, CallPocket = -1;
        public bool Safety;
        /// <summary>Удар, посчитанный хостом (ShotRecord).</summary>
        public byte[] Result = Array.Empty<byte>();

        // Choose и Penalty
        public ChoiceOption Option;
        public int Ball;

        public ShotCall Call => new ShotCall(CueBall) { Ball = CallBall, Pocket = CallPocket, Safety = Safety };

        public byte[] ToBytes()
        {
            using var memory = new MemoryStream();
            using (var w = new BinaryWriter(memory))
            {
                w.Write(Version);
                w.Write((byte)Type);
                w.Write(Seat);
                w.Write((byte)Kind);
                w.Write(TableId ?? "");
                w.Write(RaceTo);
                w.Write(Breaker);
                w.Write(Seed);
                w.Write(TurnSeconds);
                w.Write(HostName ?? "");
                w.Write(GuestName ?? "");
                w.Write(CueBall);
                w.Write(X);
                w.Write(Y);
                w.Write(Shot.Heading);
                w.Write(Shot.Elevation);
                w.Write(Shot.SideOffset);
                w.Write(Shot.HeightOffset);
                w.Write(Shot.Speed);
                w.Write(CallBall);
                w.Write(CallPocket);
                w.Write(Safety);
                w.Write((int)Option);
                w.Write(Ball);
                w.Write(Result.Length);
                w.Write(Result);
            }
            return memory.ToArray();
        }

        public static MatchAction FromBytes(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadByte() != Version) throw new InvalidDataException("Действие записано другой версией игры.");
            var a = new MatchAction
            {
                Type = (MatchActionType)r.ReadByte(),
                Seat = r.ReadInt32(),
                Kind = (GameKind)r.ReadByte(),
                TableId = r.ReadString(),
                RaceTo = r.ReadInt32(),
                Breaker = r.ReadInt32(),
                Seed = r.ReadUInt32(),
                TurnSeconds = r.ReadInt32(),
                HostName = r.ReadString(),
                GuestName = r.ReadString(),
                CueBall = r.ReadInt32(),
                X = r.ReadDouble(),
                Y = r.ReadDouble(),
            };
            a.Shot = new ShotParams(r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
            a.CallBall = r.ReadInt32();
            a.CallPocket = r.ReadInt32();
            a.Safety = r.ReadBoolean();
            a.Option = (ChoiceOption)r.ReadInt32();
            a.Ball = r.ReadInt32();
            int length = r.ReadInt32();
            if (length < 0 || length > 16 << 20) throw new InvalidDataException("Неверный размер записи удара.");
            a.Result = r.ReadBytes(length);
            return a;
        }
    }

    /// <summary>Проверка и применение действий сетевого матча к правилам. Хост проверяет, применяют все одинаково.</summary>
    public static class MatchLog
    {
        /// <summary>Чей сейчас ход: кто выбирает после фола, иначе кто бьёт.</summary>
        public static int Actor(FrameRules frame) => frame.Choice != null ? frame.Choice.Chooser : frame.Shooter;

        /// <summary>Пусто — действие допустимо; иначе — почему нет. Хост проверяет так всё, что прислал гость.</summary>
        public static string Validate(Match match, MatchAction a)
        {
            if (match.Over) return "матч окончен";
            var frame = match.Frame;
            if (a.Type == MatchActionType.Resign) return a.Seat == 0 || a.Seat == 1 ? null : "нет такого игрока";
            if (a.Type == MatchActionType.NextFrame) return frame.Over ? null : "партия ещё идёт";
            if (frame.Over) return "партия окончена";
            if (a.Seat != Actor(frame)) return "сейчас не твой ход";
            switch (a.Type)
            {
                case MatchActionType.Place:
                    if (!Ball(frame, a.CueBall) || !frame.CanPlace(a.CueBall, a.X, a.Y)) return "сюда биток ставить нельзя";
                    return null;
                case MatchActionType.Shot:
                    if (frame.Choice != null) return "сначала нужно решение";
                    if (!Ball(frame, a.CueBall) || !frame.Balls[a.CueBall].InPlay) return "такого битка нет";
                    if (!frame.AnyCueBall && a.CueBall != frame.DefaultCueBall) return "бить можно только битком";
                    var s = a.Shot;
                    if (!Finite(s.Heading) || !Finite(s.Elevation) || !Finite(s.SideOffset) || !Finite(s.HeightOffset)) return "неверный удар";
                    if (!(s.Speed > 0 && s.Speed <= 12) || Math.Abs(s.SideOffset) > 1 || Math.Abs(s.HeightOffset) > 1) return "неверный удар";
                    if (a.CallPocket < -1 || a.CallPocket >= frame.Geometry.Drops.Count || a.CallBall < -1 || a.CallBall >= frame.Balls.Length) return "неверный заказ";
                    if (frame.MustCallPocket && a.CallPocket < 0) return "нужно заказать лузу";
                    return null;
                case MatchActionType.Choose:
                    if (frame.Choice == null || frame.Choice.Kind == ChoiceKind.PenaltyBall) return "решать нечего";
                    foreach (var o in frame.Choice.Options)
                        if (o == a.Option) return null;
                    return "такого варианта нет";
                case MatchActionType.Penalty:
                    if (frame.Choice == null || frame.Choice.Kind != ChoiceKind.PenaltyBall) return "штрафной шар сейчас не снимают";
                    return Ball(frame, a.Ball) && frame.Balls[a.Ball].InPlay ? null : "такого шара нет";
                case MatchActionType.Timeout:
                    return null;
                default:
                    return "неизвестное действие";
            }
        }

        /// <summary>
        /// Применить проверенное действие. shot — удар этого действия (для Shot — прочитанный из a.Result, для Timeout —
        /// «удара не было»), null — прочитать из записи. Возвращает решение судьи (Shot и Timeout) или null.
        /// </summary>
        public static Verdict Apply(Match match, MatchAction a, BallModel model, ShotResult shot = null)
        {
            var frame = match.Frame;
            switch (a.Type)
            {
                case MatchActionType.Place:
                    frame.PlaceCueBall(a.CueBall, a.X, a.Y);
                    return null;
                case MatchActionType.Shot:
                    return frame.Judge(shot ?? ShotRecord.Read(a.Result, model), a.Call);
                case MatchActionType.Choose:
                    frame.Choose(a.Option);
                    return null;
                case MatchActionType.Penalty:
                    frame.ChoosePenaltyBall(a.Ball);
                    return null;
                case MatchActionType.NextFrame:
                    match.NextFrame();
                    return null;
                case MatchActionType.Timeout:
                    // Не выбрал — первый вариант; не снял штрафной — первый шар на столе; не ударил — как удар мимо.
                    if (frame.Choice != null)
                    {
                        if (frame.Choice.Kind == ChoiceKind.PenaltyBall) frame.ChoosePenaltyBall(FirstOnTable(frame));
                        else frame.Choose(frame.Choice.Options[0]);
                        return null;
                    }
                    return frame.Judge(shot ?? ShotRecord.Still(model, frame.Balls), new ShotCall(TimeoutCueBall(frame)));
                default:
                    return null;
            }
        }

        /// <summary>Каким шаром «не ударил» игрок, у которого вышло время.</summary>
        public static int TimeoutCueBall(FrameRules frame) =>
            frame.Balls[frame.DefaultCueBall].InPlay || !frame.AnyCueBall ? frame.DefaultCueBall : FirstOnTable(frame);

        private static int FirstOnTable(FrameRules frame)
        {
            for (int i = 1; i < frame.Balls.Length; i++)
                if (frame.Balls[i].InPlay) return i;
            return 0;
        }

        private static bool Ball(FrameRules frame, int ball) => ball >= 0 && ball < frame.Balls.Length;

        private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
