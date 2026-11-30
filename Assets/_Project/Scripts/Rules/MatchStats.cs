using System;

namespace LocalBarsPool.Rules
{
    /// <summary>Статистика игрока за матч для экрана итогов.</summary>
    public sealed class PlayerStats
    {
        public int Shots;
        /// <summary>Удары без фола, после которых хоть один шар упал.</summary>
        public int ScoringShots;
        /// <summary>Шаров забито без фола.</summary>
        public int Balls;
        public int Fouls;
        /// <summary>Лучшая серия: больше всего шаров за один подход к столу.</summary>
        public int BestRun;

        /// <summary>Доля ударов с забитым шаром, 0–1.</summary>
        public double Accuracy => Shots > 0 ? (double)ScoringShots / Shots : 0;
    }

    /// <summary>Считает статистику по вердиктам ударов: удары, забитые шары, фолы, серии за подход.</summary>
    public sealed class MatchStats
    {
        private readonly PlayerStats[] players = { new PlayerStats(), new PlayerStats() };
        private int runner = -1, run;

        public PlayerStats Of(int player) => players[player];

        /// <summary>Удар игрока shooter судим, дальше бьёт nextShooter.</summary>
        public void Record(int shooter, Verdict verdict, int nextShooter)
        {
            if (verdict == null) throw new ArgumentNullException(nameof(verdict));
            var stats = players[shooter];
            stats.Shots++;
            if (verdict.Foul) stats.Fouls++;
            else if (verdict.Scored.Count > 0)
            {
                stats.ScoringShots++;
                stats.Balls += verdict.Scored.Count;
                if (runner != shooter)
                {
                    runner = shooter;
                    run = 0;
                }
                run += verdict.Scored.Count;
                stats.BestRun = Math.Max(stats.BestRun, run);
            }
            // Подход кончается фолом, переходом хода или концом партии.
            if (verdict.Foul || nextShooter != shooter || verdict.FrameOver) runner = -1;
        }
    }
}
