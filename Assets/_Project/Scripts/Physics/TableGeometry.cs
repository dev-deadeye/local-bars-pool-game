using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    /// <summary>Прямой участок носа борта или губки лузы, в плане на высоте носа.</summary>
    public readonly struct CushionLine
    {
        public readonly Vec3 Start;
        /// <summary>Единичный вектор от начала к концу.</summary>
        public readonly Vec3 Direction;
        public readonly double Length;
        /// <summary>Единичная нормаль в сторону игровой зоны.</summary>
        public readonly Vec3 Normal;
        /// <summary>Номер лузы, если это губка; −1 для борта.</summary>
        public readonly int Pocket;

        public CushionLine(Vec3 start, Vec3 end, Vec3 normal, int pocket)
        {
            var d = end - start;
            Start = start;
            Length = d.Length;
            Direction = d / Length;
            Normal = normal;
            Pocket = pocket;
        }

        public Vec3 End => Start + Direction * Length;
    }

    /// <summary>Закругление резины на входе в лузу: дуга носа борта вокруг Center.</summary>
    public readonly struct CushionArc
    {
        public readonly Vec3 Center;
        public readonly double Radius;
        public readonly int Pocket;

        public CushionArc(Vec3 center, double radius, int pocket)
        {
            Center = center;
            Radius = radius;
            Pocket = pocket;
        }
    }

    /// <summary>
    /// Борта, губки и лузы для физики. Начало координат в центре поля, X вдоль длинной стороны, Z = 0.
    /// Лузы: 0 — (−X, −Y), 1 — средняя при −Y, 2 — (+X, −Y), 3 — (+X, +Y), 4 — средняя при +Y, 5 — (−X, +Y).
    /// Борта 0–5 идут против часовой стрелки от лузы 0: 0 — от лузы 0 до 1, 1 — от 1 до 2 и так далее.
    /// </summary>
    public sealed class TableGeometry
    {
        internal readonly CushionLine[] lines;
        internal readonly CushionArc[] arcs;
        internal readonly CushionLine[] drops;

        /// <summary>Губки на концах борта: у борта i губка RailJaws[i, 0] в начале и RailJaws[i, 1] в конце (линия 6 + j, дуга j).</summary>
        public static readonly int[,] RailJaws = { { 0, 2 }, { 3, 4 }, { 5, 7 }, { 6, 9 }, { 8, 10 }, { 11, 1 } };

        /// <summary>Борт, на конце которого стоит губка jaw (0–11).</summary>
        public static int RailOfJaw(int jaw)
        {
            for (int rail = 0; rail < 6; rail++)
                if (RailJaws[rail, 0] == jaw || RailJaws[rail, 1] == jaw) return rail;
            throw new ArgumentOutOfRangeException(nameof(jaw));
        }

        public TableSpec Spec { get; }
        /// <summary>Сначала 6 бортов, затем губки: у лузы p это 6 + 2p и 7 + 2p.</summary>
        public IReadOnlyList<CushionLine> Lines => lines;
        /// <summary>Закругления губок: у лузы p это 2p и 2p + 1.</summary>
        public IReadOnlyList<CushionArc> Arcs => arcs;
        /// <summary>
        /// Линии падения: срез плиты поперёк оси лузы p, нормаль смотрит на поле. Центр шара за линией — шар в лузе.
        /// </summary>
        public IReadOnlyList<CushionLine> Drops => drops;

        public TableGeometry(TableSpec spec)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            double hl = spec.PlayLength / 2, hw = spec.PlayWidth / 2;

            // У угловой лузы губка 2p стоит на длинном борту, 2p + 1 — на коротком. У средней 2p — со стороны −X.
            var jaws = new Jaw[12];
            drops = new CushionLine[6];
            Corner(0, -1, -1);
            Side(1, -1);
            Corner(2, 1, -1);
            Corner(3, 1, 1);
            Side(4, 1);
            Corner(5, -1, 1);

            lines = new CushionLine[18];
            for (int i = 0; i < 6; i++) lines[i] = Rail(jaws[RailJaws[i, 0]], jaws[RailJaws[i, 1]]);

            arcs = new CushionArc[12];
            for (int i = 0; i < 12; i++)
            {
                var jaw = jaws[i];
                var shape = i / 2 == 1 || i / 2 == 4 ? spec.SidePocket : spec.CornerPocket;
                // Губку тянем за край отверстия: к этому месту шар уже упал.
                double length = shape.Shelf + 2 * spec.BallDiameter;
                lines[6 + i] = new CushionLine(jaw.JawStart, jaw.JawStart + jaw.JawDir * length, jaw.JawNormal, i / 2);
                arcs[i] = new CushionArc(jaw.ArcCenter, shape.JawRadius, i / 2);
            }

            void Corner(int p, int sx, int sy)
            {
                var shape = spec.CornerPocket;
                double c = shape.Mouth / Math.Sqrt(2);
                var onLong = new Vec3(sx * (hl - c), sy * hw, 0);
                var onShort = new Vec3(sx * hl, sy * (hw - c), 0);
                jaws[2 * p] = new Jaw(onLong, new Vec3(sx, 0, 0), new Vec3(0, sy, 0), shape);
                jaws[2 * p + 1] = new Jaw(onShort, new Vec3(0, sy, 0), new Vec3(sx, 0, 0), shape);
                drops[p] = Drop(p, (onLong + onShort) * 0.5, new Vec3(sx, sy, 0) / Math.Sqrt(2), shape);
            }

            void Side(int p, int sy)
            {
                var shape = spec.SidePocket;
                var left = new Vec3(-shape.Mouth / 2, sy * hw, 0);
                var right = new Vec3(shape.Mouth / 2, sy * hw, 0);
                jaws[2 * p] = new Jaw(left, new Vec3(1, 0, 0), new Vec3(0, sy, 0), shape);
                jaws[2 * p + 1] = new Jaw(right, new Vec3(-1, 0, 0), new Vec3(0, sy, 0), shape);
                drops[p] = Drop(p, new Vec3(0, sy * hw, 0), new Vec3(0, sy, 0), shape);
            }

            // Срез плиты на глубине полки между губками. Концы с запасом уходят под резину:
            // центр шара туда всё равно не достанет, зато щелей нет.
            CushionLine Drop(int p, Vec3 mouthCenter, Vec3 axis, PocketShape shape)
            {
                var center = mouthCenter + axis * shape.Shelf;
                var across = new Vec3(-axis.Y, axis.X, 0);
                var jaw = jaws[2 * p];
                double along = Vec3.Dot(center - jaw.JawStart, axis) / Vec3.Dot(jaw.JawDir, axis);
                double half = Math.Abs(Vec3.Dot(jaw.JawStart + jaw.JawDir * along - center, across))
                              + shape.JawRadius + spec.BallRadius;
                return new CushionLine(center - across * half, center + across * half, -axis, p);
            }
        }

        private static CushionLine Rail(in Jaw from, in Jaw to) => new CushionLine(from.RailEnd, to.RailEnd, -from.RubberNormal, -1);

        /// <summary>
        /// Точка, где нос борта поворачивает в лузу: конец прямого борта, дуга закругления и начало губки.
        /// </summary>
        private readonly struct Jaw
        {
            public readonly Vec3 RubberNormal;
            public readonly Vec3 RailEnd;
            public readonly Vec3 ArcCenter;
            public readonly Vec3 JawStart;
            public readonly Vec3 JawDir;
            public readonly Vec3 JawNormal;

            /// <param name="corner">Точка пересечения линии носа борта с линией губки.</param>
            /// <param name="inward">Направление вдоль борта к лузе.</param>
            /// <param name="rubberNormal">Нормаль борта в сторону резины (от поля).</param>
            public Jaw(Vec3 corner, Vec3 inward, Vec3 rubberNormal, PocketShape shape)
            {
                double turn = Math.PI - shape.CutAngleDeg * Math.PI / 180;
                double tangent = shape.JawRadius * Math.Tan(turn / 2);
                RubberNormal = rubberNormal;
                RailEnd = corner - inward * tangent;
                ArcCenter = RailEnd + rubberNormal * shape.JawRadius;
                JawDir = inward * Math.Cos(turn) + rubberNormal * Math.Sin(turn);
                JawStart = corner + JawDir * tangent;
                JawNormal = inward * Math.Sin(turn) - rubberNormal * Math.Cos(turn);
            }
        }
    }
}
