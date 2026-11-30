using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Начальные расстановки. Индекс 0 — биток, 1–15 — прицельные шары по рядам треугольника.
    /// Задняя отметка (вершина пирамиды) на +X, передняя (биток) на −X: по четверти длины от центра.
    /// </summary>
    public static class Racks
    {
        // Шары в треугольнике стоят не идеально плотно: зазор и разброс в микронах, как у живой расстановки.
        private const double Gap = 5e-5, Jitter = 1e-5;

        public static BallState[] Triangle(TableSpec spec, uint seed)
        {
            double r = spec.BallRadius, apex = spec.PlayLength / 4;
            var balls = new BallState[16];
            balls[0] = BallState.AtRest(-apex, 0, r);
            int n = 1;
            for (int row = 0; row < 5; row++)
                for (int k = 0; k <= row; k++)
                    balls[n++] = BallState.AtRest(apex + row * (Math.Sqrt(3) * r + Gap) + Noise(ref seed),
                        (k - row / 2.0) * (2 * r + Gap) + Noise(ref seed), r);
            return balls;
        }

        /// <summary>
        /// Расстановка 8-ball по WPA 4.2: индекс шара — его номер (0 — биток). Восьмёрка в центре третьего ряда,
        /// в задних углах по одному шару из каждой группы, остальные вперемешку.
        /// </summary>
        public static BallState[] EightBall(TableSpec spec, uint seed)
        {
            var slots = Triangle(spec, seed);
            var order = new int[16];
            var solids = new System.Collections.Generic.List<int> { 1, 2, 3, 4, 5, 6, 7 };
            var stripes = new System.Collections.Generic.List<int> { 9, 10, 11, 12, 13, 14, 15 };
            int Take(System.Collections.Generic.List<int> list)
            {
                seed = seed * 1664525 + 1013904223;
                int i = (int)((seed >> 8) % (uint)list.Count);
                int n = list[i];
                list.RemoveAt(i);
                return n;
            }
            // Слоты треугольника по рядам: 1 | 2 3 | 4 5 6 | 7–10 | 11–15.
            order[5] = 8;
            bool solidLeft = (seed & 1) == 0;
            order[11] = solidLeft ? Take(solids) : Take(stripes);
            order[15] = solidLeft ? Take(stripes) : Take(solids);
            var rest = new System.Collections.Generic.List<int>();
            rest.AddRange(solids);
            rest.AddRange(stripes);
            for (int slot = 1; slot <= 15; slot++)
                if (order[slot] == 0) order[slot] = Take(rest);
            var balls = new BallState[16];
            balls[0] = slots[0];
            for (int slot = 1; slot <= 15; slot++) balls[order[slot]] = slots[slot];
            return balls;
        }

        /// <summary>Передняя отметка (пирамида) или головная (пул): сюда возвращается биток.</summary>
        public static Vec3 CueSpot(TableSpec spec) => new Vec3(-spec.PlayLength / 4, 0, spec.BallRadius);

        private static double Noise(ref uint seed)
        {
            seed = seed * 1664525 + 1013904223;
            return ((seed >> 8) / 16777216.0 - 0.5) * 2 * Jitter;
        }
    }
}
