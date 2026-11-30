using System;

namespace LocalBarsPool.Bots
{
    public enum BotLevel { Novice, Amateur, Pro }

    /// <summary>Удар, который бот пробует: скорость кия (м/с) и точка удара по битку (в радиусах).</summary>
    public readonly struct Stroke
    {
        public readonly double Speed, Side, Height;

        public Stroke(double speed, double side, double height)
        {
            Speed = speed;
            Side = side;
            Height = height;
        }
    }

    /// <summary>
    /// Чем уровни отличаются: ошибка исполнения (как у живого игрока — прицел, сила, винт), ширина перебора
    /// и насколько бот думает о позиции после удара.
    /// </summary>
    public sealed class BotSkill
    {
        /// <summary>Разброс курса кия (σ), рад.</summary>
        public double AimError { get; private set; }
        /// <summary>Разброс силы (σ), доля скорости.</summary>
        public double SpeedError { get; private set; }
        /// <summary>Разброс точки удара (σ), в радиусах шара.</summary>
        public double SpinError { get; private set; }
        /// <summary>Сколько лучших прямых ударов проверять симуляцией.</summary>
        public int Candidates { get; private set; }
        /// <summary>Какие силы и винты пробовать для каждого удара.</summary>
        public Stroke[] Strokes { get; private set; }
        /// <summary>Сколько лучших планов перепроверять с ошибкой исполнения.</summary>
        public int Robust { get; private set; }
        /// <summary>Сколько отыгрышей пробовать (0 — бот всегда бьёт на шар).</summary>
        public int Safeties { get; private set; }
        /// <summary>Сколько мест для битка с руки проверять.</summary>
        public int Placements { get; private set; }
        /// <summary>Вес позиции после удара: 0 — о выходе и о том, что останется сопернику, не думает.</summary>
        public double Foresight { get; private set; }
        /// <summary>Разбой: смещения по ширине стола (доли полуширины), по шару (доли диаметра) и доли полной силы.</summary>
        public double[] BreakSpots { get; private set; }
        public double[] BreakOffsets { get; private set; }
        public double[] BreakPowers { get; private set; }
        /// <summary>Предел симуляций на один ход: бот не думает дольше секунды-двух.</summary>
        public int MaxSimulations { get; private set; }

        public static BotSkill For(BotLevel level)
        {
            switch (level)
            {
                case BotLevel.Novice:
                    return new BotSkill
                    {
                        AimError = 0.55 * Math.PI / 180, SpeedError = 0.15, SpinError = 0.1,
                        Candidates = 4, Strokes = new[] { new Stroke(2.2, 0, 0), new Stroke(3.5, 0, 0.3) },
                        Robust = 2, Safeties = 0, Placements = 1, Foresight = 0.25,
                        BreakSpots = new[] { 0.0 }, BreakOffsets = new[] { 0.0 }, BreakPowers = new[] { 0.85 },
                        MaxSimulations = 60,
                    };
                case BotLevel.Amateur:
                    return new BotSkill
                    {
                        AimError = 0.25 * Math.PI / 180, SpeedError = 0.08, SpinError = 0.05,
                        Candidates = 6, Strokes = Grid(new[] { 1.6, 3.0 }, new[] { -0.4, 0, 0.4 }),
                        Robust = 4, Safeties = 12, Placements = 3, Foresight = 0.7,
                        BreakSpots = new[] { 0.0, 0.35 }, BreakOffsets = new[] { 0.0, 0.4 }, BreakPowers = new[] { 0.95 },
                        MaxSimulations = 200,
                    };
                default:
                    return new BotSkill
                    {
                        AimError = 0.1 * Math.PI / 180, SpeedError = 0.04, SpinError = 0.03,
                        Candidates = 8, Strokes = Grid(new[] { 1.3, 2.2, 3.5 }, new[] { -0.45, -0.15, 0.2, 0.45 }),
                        Robust = 6, Safeties = 30, Placements = 4, Foresight = 1,
                        BreakSpots = new[] { 0.0, 0.35, -0.35 }, BreakOffsets = new[] { 0.0, 0.4, -0.4, 0.8, -0.8 },
                        BreakPowers = new[] { 0.85, 1.0 },
                        MaxSimulations = 450,
                    };
            }
        }

        private static Stroke[] Grid(double[] speeds, double[] heights)
        {
            var strokes = new Stroke[speeds.Length * heights.Length];
            int n = 0;
            foreach (double s in speeds)
                foreach (double h in heights)
                    strokes[n++] = new Stroke(s, 0, h);
            return strokes;
        }
    }
}
