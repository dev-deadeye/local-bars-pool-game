using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    /// <summary>
    /// Выставление шаров на линию от задней (у пула — нижней) отметки к заднему борту.
    /// Пирамида п. 25.2: один шар — на отметку, несколько — вплотную друг к другу к борту; мешающие шары не трогаем,
    /// к ним ставим как можно ближе, но не вплотную. Не хватает места к борту — на продолжение линии к центру.
    /// WPA 1.5 устроено так же.
    /// </summary>
    public static class Spotting
    {
        private const double Touch = 1e-5, Clearance = 0.0005;

        public static void Spot(TableSpec spec, BallState[] balls, IEnumerable<int> toSpot)
        {
            double R = spec.BallRadius, above = spec.NoseHeight - R;
            double limit = spec.PlayLength / 2 - Math.Sqrt(R * R - above * above);
            double spot = spec.PlayLength / 4;
            var placed = new List<int>();
            foreach (int ball in toSpot)
            {
                double x = Free(balls, ball, placed, spot, +1, limit, R);
                if (double.IsNaN(x)) x = Free(balls, ball, placed, spot, -1, 0, R);
                if (double.IsNaN(x)) throw new InvalidOperationException("Некуда выставить шар.");
                balls[ball] = BallState.AtRest(x, 0, R);
                placed.Add(ball);
            }
        }

        // Ближайшая к отметке свободная точка линии в направлении dir, не дальше limit.
        private static double Free(BallState[] balls, int self, List<int> placed, double start, int dir, double limit, double R)
        {
            double x = start;
            for (int guard = 0; guard < 64; guard++)
            {
                if (dir > 0 ? x > limit : x < limit) return double.NaN;
                int blocker = -1;
                double push = 0;
                for (int i = 0; i < balls.Length; i++)
                {
                    if (i == self || !balls[i].InPlay) continue;
                    // Выставленные этим же вызовом ставим вплотную, остальные — с зазором.
                    double need = 2 * R + (placed.Contains(i) ? Touch : Clearance);
                    double dy = balls[i].Position.Y, dx = x - balls[i].Position.X;
                    // Допуск на округление: шар, уже поставленный вплотную, не считается мешающим.
                    if (dx * dx + dy * dy >= need * need - 1e-12) continue;
                    double past = balls[i].Position.X + dir * Math.Sqrt(Math.Max(need * need - dy * dy, 0));
                    if (blocker < 0 || dir * (past - push) > 0)
                    {
                        blocker = i;
                        push = past;
                    }
                }
                if (blocker < 0) return x;
                x = push;
            }
            return double.NaN;
        }
    }
}
