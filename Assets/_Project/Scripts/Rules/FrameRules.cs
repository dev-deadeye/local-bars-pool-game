using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    public enum GameKind
    {
        /// <summary>Свободная пирамида (МКП/ФБСР): до 8 очков, битком может быть любой шар.</summary>
        FreePyramid,
        /// <summary>8-ball по WPA: заказ шара и лузы на каждом ударе.</summary>
        EightBallWpa,
        /// <summary>8-ball с заказом только восьмёрки.</summary>
        EightBallCallEight,
        /// <summary>8-ball по лиге APA: восьмёрка с разбоя — победа, биток в лузу при игре восьмёрки — поражение.</summary>
        EightBallApa,
    }

    /// <summary>Где можно поставить биток рукой перед ударом.</summary>
    public enum CueBallPlacement { None, House, BehindHeadString, Anywhere }

    public enum ChoiceKind
    {
        None,
        /// <summary>Пирамида: соперник нарушителя снимает любой шар себе на полку.</summary>
        PenaltyBall,
        /// <summary>Пирамида: соперник решает, бить самому или отдать удар нарушителю.</summary>
        WhoShoots,
        /// <summary>Пирамида, неправильный разбой (п. 13.2).</summary>
        PyramidBreakFoul,
        /// <summary>8-ball: разбой без 4 шаров у бортов (WPA 4.3d).</summary>
        IllegalBreak,
        /// <summary>8-ball: восьмёрка на правильном разбое (WPA 4.3e), решает разбивавший.</summary>
        EightOnBreak,
        /// <summary>8-ball: восьмёрка на разбое с фолом (WPA 4.3f).</summary>
        EightOnBreakFoul,
        /// <summary>8-ball: прочий фол на разбое (WPA 4.3g, h).</summary>
        BreakFoul,
    }

    public enum ChoiceOption
    {
        Shoot,
        Pass,
        AcceptAndShoot,
        AcceptAndPass,
        RerackAndBreak,
        RerackAndPassBreak,
        SpotEightAndShoot,
        Rebreak,
        BallInHandBehindHeadString,
    }

    /// <summary>Решение, которое должен принять игрок Chooser перед следующим ударом.</summary>
    public sealed class PendingChoice
    {
        public ChoiceKind Kind { get; }
        public int Chooser { get; }
        public IReadOnlyList<ChoiceOption> Options { get; }

        public PendingChoice(ChoiceKind kind, int chooser, params ChoiceOption[] options)
        {
            Kind = kind;
            Chooser = chooser;
            Options = options;
        }
    }

    /// <summary>Объявление перед ударом: каким шаром бьём и (если нужно) какой шар в какую лузу.</summary>
    public sealed class ShotCall
    {
        public int CueBall;
        public int Ball = -1;
        public int Pocket = -1;
        public bool Safety;

        public ShotCall(int cueBall) => CueBall = cueBall;
    }

    /// <summary>Итог удара для интерфейса: фол, причина, очки, кто бьёт дальше.</summary>
    public sealed class Verdict
    {
        public bool Foul;
        /// <summary>Объяснение по-русски для экрана и подсказки.</summary>
        public string Message = "";
        public readonly List<int> Scored = new List<int>();
        public bool FrameOver;
        public int Winner = -1;
    }

    /// <summary>
    /// Одна партия. Держит позицию шаров, очередь, ограничения на удар и ожидающие решения игроков.
    /// Порядок: Setup → (если надо) PlaceCueBall → удар в физике → Judge → (если надо) Choose / ChoosePenaltyBall.
    /// </summary>
    public abstract class FrameRules
    {
        protected readonly uint seed;

        protected FrameRules(TableSpec spec, int breaker, uint seed)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            Geometry = new TableGeometry(spec);
            Breaker = breaker;
            Shooter = breaker;
            this.seed = seed;
        }

        public TableSpec Spec { get; }
        public TableGeometry Geometry { get; }
        public BallState[] Balls { get; protected set; }
        public int Breaker { get; protected set; }
        public int Shooter { get; protected set; }
        public bool IsBreak { get; protected set; } = true;
        public CueBallPlacement Placement { get; protected set; }
        public PendingChoice Choice { get; protected set; }
        public bool Over { get; protected set; }
        public int Winner { get; protected set; } = -1;
        public Verdict LastVerdict { get; protected set; }

        public int Opponent(int player) => 1 - player;

        /// <summary>Шар, которым бить, если его не выбирает игрок (в пуле — всегда 0).</summary>
        public virtual int DefaultCueBall => 0;
        /// <summary>Можно ли бить любым шаром (свободная пирамида после разбоя).</summary>
        public virtual bool AnyCueBall => false;
        /// <summary>Нужно ли перед ударом назвать лузу (и шар).</summary>
        public virtual bool MustCallPocket => false;

        /// <summary>Судит удар и меняет позицию, очередь и ожидающие решения.</summary>
        public abstract Verdict Judge(ShotResult result, ShotCall call);

        public abstract void Choose(ChoiceOption option);

        public virtual void ChoosePenaltyBall(int ball) =>
            throw new InvalidOperationException("Штрафной шар в этой игре не снимают.");

        /// <summary>Можно ли поставить биток рукой в точку (x, y): в разрешённой зоне и не вплотную к шарам.</summary>
        public bool CanPlace(int cueBall, double x, double y)
        {
            if (Placement == CueBallPlacement.None) return false;
            // Линия дома не входит в дом (п. 11 общих правил пирамиды), Head String — не входит в зону над ней (WPA).
            if (Placement != CueBallPlacement.Anywhere && !(x < -Spec.PlayLength / 4)) return false;
            return Fits(cueBall, x, y);
        }

        /// <summary>
        /// Ближайшая к (x, y) точка, куда можно поставить шар: внутри поля и разрешённой зоны (если zone),
        /// не вплотную к другим шарам. Шар как бы упирается в границы и в соседей. NaN, если места нет.
        /// </summary>
        public Vec3 NearestPlace(int ball, double x, double y, bool zone)
        {
            double R = Spec.BallRadius, above = Spec.NoseHeight - R, inset = Math.Sqrt(R * R - above * above);
            double minX = -(Spec.PlayLength / 2 - inset), maxX = Spec.PlayLength / 2 - inset, maxY = Spec.PlayWidth / 2 - inset;
            // Дом и зона за Head String — левее линии на четверти длины (сама линия не входит).
            if (zone && Placement != CueBallPlacement.Anywhere) maxX = -Spec.PlayLength / 4 - 1e-4;
            double need = 2 * R + 0.0006;
            for (int iter = 0; iter < 12; iter++)
            {
                x = Math.Max(Math.Min(x, maxX), minX);
                y = Math.Max(Math.Min(y, maxY), -maxY);
                bool moved = false;
                for (int i = 0; i < Balls.Length; i++)
                {
                    if (i == ball || !Balls[i].InPlay) continue;
                    double dx = x - Balls[i].Position.X, dy = y - Balls[i].Position.Y, d = Math.Sqrt(dx * dx + dy * dy);
                    if (d >= need) continue;
                    if (d < 1e-9) { dx = -1; dy = 0; d = 1; }
                    x = Balls[i].Position.X + dx / d * need;
                    y = Balls[i].Position.Y + dy / d * need;
                    moved = true;
                }
                // Отталкивание от соседа ставит ровно на границу: проверяем годность после каждого прохода.
                if (zone ? CanPlace(ball, x, y) : Fits(ball, x, y)) return new Vec3(x, y, R);
                if (!moved) break;
            }
            return new Vec3(double.NaN, double.NaN, R);
        }

        /// <summary>Шар ball поместится в точку (x, y): на поле и не вплотную к другим шарам.</summary>
        public bool Fits(int ball, double x, double y)
        {
            double R = Spec.BallRadius, above = Spec.NoseHeight - R, inset = Math.Sqrt(R * R - above * above);
            if (Math.Abs(x) > Spec.PlayLength / 2 - inset || Math.Abs(y) > Spec.PlayWidth / 2 - inset) return false;
            for (int i = 0; i < Balls.Length; i++)
            {
                if (i == ball || !Balls[i].InPlay) continue;
                double dx = Balls[i].Position.X - x, dy = Balls[i].Position.Y - y;
                if (dx * dx + dy * dy < (2 * R + 0.0005) * (2 * R + 0.0005)) return false;
            }
            return true;
        }

        public void PlaceCueBall(int cueBall, double x, double y)
        {
            if (!CanPlace(cueBall, x, y)) throw new InvalidOperationException("Сюда биток ставить нельзя.");
            Balls[cueBall] = BallState.AtRest(x, y, Spec.BallRadius);
        }

        protected void RequireNoChoice()
        {
            if (Choice != null) throw new InvalidOperationException("Сначала нужно принять решение: " + Choice.Kind);
            if (Over) throw new InvalidOperationException("Партия окончена.");
        }

        protected void RequireChoice(ChoiceKind kind, ChoiceOption option)
        {
            if (Choice == null || Choice.Kind != kind) throw new InvalidOperationException("Сейчас такое решение не нужно.");
            foreach (var o in Choice.Options)
                if (o == option) return;
            throw new ArgumentException("Такого варианта нет: " + option, nameof(option));
        }

        /// <summary>
        /// Расстановка шаров руками (тренировка): позиция заменяется, разбой и ожидающие решения сбрасываются.
        /// </summary>
        public void Arrange(BallState[] balls, CueBallPlacement placement = CueBallPlacement.None)
        {
            if (balls == null || balls.Length != Balls.Length) throw new ArgumentException("Нужно столько же шаров.", nameof(balls));
            Balls = (BallState[])balls.Clone();
            IsBreak = false;
            Choice = null;
            Placement = placement;
        }

        /// <summary>Полная копия партии для отмены удара.</summary>
        public FrameRules Snapshot()
        {
            var copy = (FrameRules)MemberwiseClone();
            copy.Balls = (BallState[])Balls.Clone();
            copy.CopyState();
            return copy;
        }

        /// <summary>Наследники копируют здесь свои массивы, чтобы копия не делила их с оригиналом.</summary>
        protected virtual void CopyState() { }

        /// <summary>Конечная позиция удара: где шары остановились.</summary>
        protected void TakeFinalPosition(ShotResult result)
        {
            for (int i = 0; i < Balls.Length; i++) Balls[i] = result.FinalStates[i];
        }

        public static FrameRules Create(GameKind kind, TableSpec spec, int breaker, uint seed) =>
            kind == GameKind.FreePyramid
                ? new FreePyramid(spec, breaker, seed)
                : (FrameRules)new EightBall(spec, kind, breaker, seed);
    }
}
