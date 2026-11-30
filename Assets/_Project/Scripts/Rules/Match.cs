using System;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    /// <summary>Матч до N побед: партии по очереди, разбивают по очереди (МКП п. 14.1, WPA 1.3).</summary>
    public sealed class Match
    {
        private int[] frames = new int[2];
        private uint seed;

        public Match(GameKind kind, TableSpec spec, int raceTo, int firstBreaker, uint seed)
        {
            if (raceTo < 1) throw new ArgumentOutOfRangeException(nameof(raceTo));
            Kind = kind;
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            RaceTo = raceTo;
            this.seed = seed;
            Frame = FrameRules.Create(kind, spec, firstBreaker, seed);
        }

        public GameKind Kind { get; }
        public TableSpec Spec { get; }
        public int RaceTo { get; }
        public FrameRules Frame { get; private set; }
        public int Frames(int player) => frames[player];
        public bool Over => Winner >= 0;
        public int Winner => frames[0] >= RaceTo ? 0 : frames[1] >= RaceTo ? 1 : -1;

        /// <summary>Полная копия матча для отмены удара.</summary>
        public Match Snapshot()
        {
            var copy = (Match)MemberwiseClone();
            copy.frames = (int[])frames.Clone();
            copy.Frame = Frame.Snapshot();
            return copy;
        }

        /// <summary>Засчитывает оконченную партию и начинает следующую; разбивает другой игрок.</summary>
        public void NextFrame()
        {
            if (!Frame.Over) throw new InvalidOperationException("Партия ещё идёт.");
            if (Over) throw new InvalidOperationException("Матч окончен.");
            frames[Frame.Winner]++;
            if (Over) return;
            seed = seed * 1664525 + 1013904223;
            Frame = FrameRules.Create(Kind, Spec, 1 - Frame.Breaker, seed);
        }
    }
}
