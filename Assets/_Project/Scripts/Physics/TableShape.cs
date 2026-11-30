using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    public enum TableSurface : byte { Cloth, Wood }

    /// <summary>
    /// Точка профиля борта в разрезе: Offset — от носа вглубь резины, Height — над сукном.
    /// Surface — материал полосы от этой точки до следующей.
    /// </summary>
    public readonly struct ProfilePoint
    {
        public readonly double Offset;
        public readonly double Height;
        public readonly TableSurface Surface;

        public ProfilePoint(double offset, double height, TableSurface surface)
        {
            Offset = offset;
            Height = height;
            Surface = surface;
        }
    }

    /// <summary>Кусок крышки над лузой: половина «на ус» со стороны борта Rail (дерево продолжает рисунок этого борта).</summary>
    public readonly struct CapPiece
    {
        public readonly Vec3[] Outline;
        public readonly int[] Triangles;
        public readonly int Rail;

        public CapPiece(Vec3[] outline, int[] triangles, int rail)
        {
            Outline = outline;
            Triangles = triangles;
            Rail = rail;
        }
    }

    /// <summary>
    /// Форма стола для отрисовки, из той же геометрии, что и физика: нос борта на модели проходит ровно там,
    /// где его видит симуляция. Каждый борт — профиль, протянутый вдоль пути «губка — закругление — борт —
    /// закругление — губка» со сдвигом вглубь резины. Сукно — многоугольник по носам бортов, обрезанный
    /// линиями падения луз. Координаты физические: Z вверх, сукно на Z = 0.
    /// </summary>
    public sealed class TableShape
    {
        /// <summary>Шагов на каждое закругление губки.</summary>
        public const int ArcSteps = 8;

        /// <summary>
        /// Радиус скругления внешнего края рельса, м. Верх бортов и крышек кончается на столько раньше внешнего края,
        /// дальше идёт скругление и лицевая грань (их строит отрисовка).
        /// </summary>
        public const double EdgeRadius = 0.012;

        /// <summary>Скругление углов стола в плане, м (по внешнему краю рельса).</summary>
        public const double CornerRadius = 0.035;

        /// <summary>
        /// Центр скругления угла между внешними линиями (сдвинутыми к полю на inset) двух бортов и точки касания
        /// на них. Радиус — CornerRadius − inset.
        /// </summary>
        public static Vec3 CornerCentre(in CushionLine a, in CushionLine b, double inset, out Vec3 onA, out Vec3 onB)
        {
            double radius = CornerRadius - inset;
            var corner = Intersect(a, b);
            var centre = corner + (a.Normal + b.Normal) * radius;
            onA = centre - a.Normal * radius;
            onB = centre - b.Normal * radius;
            return centre;
        }

        private readonly ProfilePoint[] profile;
        private readonly Vec3[][][] rails;

        public TableGeometry Geometry { get; }
        public IReadOnlyList<ProfilePoint> Profile => profile;
        /// <summary>Сукно: вершины против часовой стрелки (вид сверху) и треугольники по ним.</summary>
        public Vec3[] BedOutline { get; }

        /// <summary>
        /// Край выреза в сукне у лузы p: неглубокая дуга от губки к губке, выгнутая к полю — дыра круглая
        /// (только вид — шар падает по линии падения).
        /// </summary>
        public Vec3[] BedArc(int pocket) => bedArcs[pocket];

        /// <summary>Насколько дуга выреза в сукне выгнута к полю, доля полуширины проёма.</summary>
        public const double BedArcBulge = 0.18;

        // Глубина выреза в сукне за линией падения, м (только вид). Пирамида: ровно там, где кончается резина губки
        // (начало полукруга накладки) — сукно и губка обрываются в одной точке. Пул: дыра сразу за створом, как у
        // настоящих столов с чашками, — иначе длинная полка сукна до самой чашки.
        private readonly double[] holeDepth = new double[6];

        /// <summary>Насколько дыра в сукне пула задвинута за линию падения, м.</summary>
        public const double PoolHoleSetback = 0.01;
        private readonly Vec3[][] bedArcs = new Vec3[6][];
        public int[] BedTriangles { get; }

        /// <summary>
        /// Полосы борта rail: Rail(rail)[k][j] — точка j пути на уровне профиля k.
        /// У всех уровней одинаковое число точек, соседние уровни сшиваются четырёхугольниками.
        /// </summary>
        public Vec3[][] Rail(int rail) => rails[rail];

        /// <summary>
        /// Полосы резины (уровни профиля до верха резины): как Rail, но губки обрезаны там, где начинается
        /// полукруг выреза, — резина не залезает в проём лузы.
        /// </summary>
        public Vec3[][] Cushion(int rail) => cushions[rail];

        /// <summary>
        /// Крышка рельса над лузой p на высоте верха рельса: закрывает проход сквозь угол, оставляя
        /// вырез — прямой проём от губок и полукруг сзади. Вершины против часовой стрелки.
        /// </summary>
        public Vec3[] CapOutline(int pocket) => caps[pocket];
        public int[] CapTriangles(int pocket) => capTriangles[pocket];

        /// <summary>
        /// Крышка лузы, разрезанная «на ус» по оси лузы: кусок 0 — со стороны губки A, 1 — губки B. У каждого свой борт,
        /// как у настоящего стола, где угол собран из двух брусков.
        /// </summary>
        public CapPiece[] CapPieces(int pocket) => pieces[pocket];
        /// <summary>
        /// Край выреза в дереве: полукруг от губки A к губке B. Начинается и кончается на носу губки там, где резина
        /// обрезана (срез поперёк губки) — до этого места резина с сукном идёт до самой лузы.
        /// </summary>
        public Vec3[] CapRim(int pocket) => rims[pocket];

        /// <summary>
        /// Весь проём лузы в плане: от носа губки A на линии падения вдоль губки, полукругом к губке B и обратно к линии
        /// падения. По нему висит короб и сетка.
        /// </summary>
        public Vec3[] Opening(int pocket) => openings[pocket];

        /// <summary>
        /// Ступенька дерева над торцом резины у губки side (0 — A, 1 — B): на срезе резины поперёк губки, от верха резины
        /// до верха рельса, от носа до внутреннего края дерева. Четыре угла по кругу: низ у носа, низ у края, верх у края,
        /// верх у носа.
        /// </summary>
        public Vec3[] CapStep(int pocket, int side) => steps[2 * pocket + side];

        private readonly Vec3[][] caps = new Vec3[6][], rims = new Vec3[6][], openings = new Vec3[6][], steps = new Vec3[12][];
        // Срез резины у губки: от носа (начало полукруга выреза) до края дерева.
        private readonly Vec3[] jawCuts = new Vec3[12], cutEnds = new Vec3[12];
        private readonly Vec3[][][] cushions;
        private readonly int[][] capTriangles = new int[6][];
        private readonly CapPiece[][] pieces = new CapPiece[6][];

        public TableShape(TableGeometry geometry)
        {
            Geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
            var spec = geometry.Spec;
            var frame = spec.Frame;
            double nose = spec.NoseHeight;
            double cushionTop = spec.CushionTop, railTop = spec.RailTop;
            profile = new[]
            {
                new ProfilePoint(0, 0, TableSurface.Cloth),
                new ProfilePoint(0.45 * nose, 0, TableSurface.Cloth),
                new ProfilePoint(0, nose, TableSurface.Cloth),
                new ProfilePoint(frame.CushionWidth, cushionTop, TableSurface.Wood),
                new ProfilePoint(frame.CushionWidth, railTop, TableSurface.Wood),
                new ProfilePoint(frame.RailWidth - EdgeRadius, railTop, TableSurface.Wood),
            };

            rails = new Vec3[6][][];
            for (int i = 0; i < 6; i++)
            {
                rails[i] = new Vec3[profile.Length][];
                for (int k = 0; k < profile.Length; k++)
                    rails[i][k] = Path(i, profile[k].Offset, profile[k].Height);
            }

            for (int p = 0; p < 6; p++)
            {
                BuildCap(p, nose, cushionTop, railTop);
                capTriangles[p] = Triangulate(caps[p]);
                pieces[p] = Miter(p);
            }
            BedOutline = BuildBed();
            BedTriangles = Triangulate(BedOutline);

            cushions = new Vec3[6][][];
            for (int i = 0; i < 6; i++)
            {
                int jawA = TableGeometry.RailJaws[i, 0], jawB = TableGeometry.RailJaws[i, 1];
                cushions[i] = new Vec3[4][];
                for (int k = 0; k < 4; k++)
                {
                    var row = (Vec3[])rails[i][k].Clone();
                    Cut(row, 0, 1, geometry.Lines[6 + jawA], jawCuts[jawA], cutEnds[jawA]);
                    Cut(row, row.Length - 1, row.Length - 2, geometry.Lines[6 + jawB], jawCuts[jawB], cutEnds[jawB]);
                    cushions[i][k] = row;
                }
            }
        }

        // Конец губки end (за срезом) подтягивается к срезу через cut поперёк губки, если отрезок end—next его пересекает.
        // Линия среза — от cut до cutEnd; «за срезом» — дальше вдоль губки, в лузу.
        private static void Cut(Vec3[] row, int end, int next, in CushionLine jaw, Vec3 cut, Vec3 cutEnd)
        {
            var d = (cutEnd - cut).Horizontal;
            var n = new Vec3(d.Y, -d.X, 0);
            if (Vec3.Dot(n, jaw.Direction) < 0) n = -n;
            double a = Vec3.Dot(n, row[end].Horizontal - cut), b = Vec3.Dot(n, row[next].Horizontal - cut);
            if (a <= 0 || b >= 0) return;
            row[end] = row[end] + (row[next] - row[end]) * (a / (a - b));
        }

        // Крышка между внутренними краями дерева (резина отступает от губок на ширину борта) от среза резины до
        // внешнего края рельса. Проём идёт по носам губок до глубины, где их раствор равен глубине, и дальше полукругом.
        // До среза (поперёк губки в начале полукруга) губка — резина с сукном, дальше — дерево с вырезом-полукругом.
        private void BuildCap(int pocket, double nose, double cushionTop, double railTop)
        {
            var g = Geometry;
            var spec = g.Spec;
            var drop = g.Drops[pocket];
            var axis = -drop.Normal;
            var across = new Vec3(-axis.Y, axis.X, 0);
            var mid = (drop.Start + drop.End) * 0.5;
            var jawA = g.Lines[6 + 2 * pocket];
            var jawB = g.Lines[6 + 2 * pocket + 1];
            var noseA = Intersect(jawA, drop);
            var noseB = Intersect(jawB, drop);
            double sideA = Math.Sign(Vec3.Dot(noseA - mid, across));
            // Полураствор губок на глубине t: half + t·rate (rate < 0 — губки сходятся). Полукруг радиуса d с центром
            // на оси на глубине d касается губок там, где полураствор равен d.
            double half = 0.5 * Math.Abs(Vec3.Dot(noseA - noseB, across));
            double rate = sideA * Vec3.Dot(jawA.Direction, across) / Vec3.Dot(jawA.Direction, axis);
            double radius = half / (1 - rate);
            var centre = mid + axis * radius;
            holeDepth[pocket] = spec.Id.StartsWith("pyramid") ? radius : PoolHoleSetback;
            jawCuts[2 * pocket] = noseA + jawA.Direction * (radius / Vec3.Dot(jawA.Direction, axis));
            jawCuts[2 * pocket + 1] = noseB + jawB.Direction * (radius / Vec3.Dot(jawB.Direction, axis));

            var rim = new List<Vec3>();
            for (int s = 0; s <= 2 * ArcSteps; s++)
            {
                double a = Math.PI * s / (2 * ArcSteps);
                rim.Add(centre + (across * (sideA * Math.Cos(a)) + axis * Math.Sin(a)) * radius);
            }
            var opening = new List<Vec3> { noseA };
            opening.AddRange(rim);
            opening.Add(noseB);

            double inset = spec.Frame.CushionWidth;
            var cutA = jawCuts[2 * pocket];
            var cutB = jawCuts[2 * pocket + 1];
            var innerA = CutEnd(jawA, cutA, OuterLine(2 * pocket), inset);
            var innerB = CutEnd(jawB, cutB, OuterLine(2 * pocket + 1), inset);
            cutEnds[2 * pocket] = innerA;
            cutEnds[2 * pocket + 1] = innerB;
            var outerA = OuterLine(2 * pocket);
            var outerB = OuterLine(2 * pocket + 1);
            var outline = new List<Vec3> { innerA };
            outline.AddRange(rim);
            outline.Add(innerB);
            outline.Add(Intersect(Shifted(jawB, inset), outerB));
            if (pocket != 1 && pocket != 4)
            {
                // Угол стола скруглён: дуга от линии борта B к линии борта A.
                var round = CornerCentre(outerA, outerB, EdgeRadius, out _, out _);
                double roundRadius = CornerRadius - EdgeRadius;
                for (int s = 0; s <= ArcSteps; s++)
                {
                    var n = (outerB.Normal * (1 - (double)s / ArcSteps) + outerA.Normal * ((double)s / ArcSteps)).Normalized();
                    outline.Add(round - n * roundRadius);
                }
            }
            outline.Add(Intersect(Shifted(jawA, inset), outerA));

            double area = 0;
            for (int i = 0; i < outline.Count; i++) area += Area(Vec3.Zero, outline[i], outline[(i + 1) % outline.Count]);
            if (area < 0) outline.Reverse();
            for (int i = 0; i < outline.Count; i++) outline[i] = new Vec3(outline[i].X, outline[i].Y, railTop);
            for (int i = 0; i < rim.Count; i++) rim[i] = new Vec3(rim[i].X, rim[i].Y, railTop);
            for (int i = 0; i < opening.Count; i++) opening[i] = new Vec3(opening[i].X, opening[i].Y, railTop);
            caps[pocket] = outline.ToArray();
            rims[pocket] = rim.ToArray();
            openings[pocket] = opening.ToArray();
            steps[2 * pocket] = Step(cutA, innerA, nose, cushionTop, railTop);
            steps[2 * pocket + 1] = Step(cutB, innerB, nose, cushionTop, railTop);
        }

        // Край дерева на срезе резины: поперёк губки от носа, но не ближе к полю, чем угол, где край дерева борта
        // поворачивает на губку (у средних луз губка поперёк борта — иначе у края дерева остаётся язычок).
        private Vec3 CutEnd(in CushionLine jaw, Vec3 cut, CushionLine railOuter, double inset)
        {
            var edge = Shifted(jaw, inset);
            var across = Intersect(edge, new CushionLine(cut, cut + jaw.Normal, jaw.Direction, -1));
            // Край дерева борта — линия носа борта, сдвинутая на ширину резины; борт находим по внешней линии.
            var railLine = new CushionLine(railOuter.Start + railOuter.Normal * (Geometry.Spec.Frame.RailWidth - EdgeRadius - inset),
                railOuter.End + railOuter.Normal * (Geometry.Spec.Frame.RailWidth - EdgeRadius - inset), railOuter.Normal, -1);
            var corner = Intersect(edge, railLine);
            return Vec3.Dot(corner - across, jaw.Direction) > 0 ? corner : across;
        }

        private static Vec3[] Step(Vec3 nosePoint, Vec3 inner, double nose, double cushionTop, double railTop) => new[]
        {
            new Vec3(nosePoint.X, nosePoint.Y, nose), new Vec3(inner.X, inner.Y, cushionTop),
            new Vec3(inner.X, inner.Y, railTop), new Vec3(nosePoint.X, nosePoint.Y, railTop),
        };

        /// <summary>Борт, на конце которого стоит губка jaw.</summary>
        public static int RailOf(int jaw)
        {
            for (int rail = 0; rail < 6; rail++)
                if (TableGeometry.RailJaws[rail, 0] == jaw || TableGeometry.RailJaws[rail, 1] == jaw) return rail;
            throw new ArgumentOutOfRangeException(nameof(jaw));
        }

        // Разрез крышки по оси лузы (через середину среза плиты): у угловой оси идёт в угол стола, у средней — поперёк борта.
        private CapPiece[] Miter(int pocket)
        {
            var drop = Geometry.Drops[pocket];
            var axis = -drop.Normal;
            var across = new Vec3(-axis.Y, axis.X, 0);
            var mid = (drop.Start + drop.End) * 0.5;
            var noseA = Intersect(Geometry.Lines[6 + 2 * pocket], drop);
            double sideA = Math.Sign(Vec3.Dot(noseA - mid, across));
            var result = new CapPiece[2];
            for (int half = 0; half < 2; half++)
            {
                double sign = half == 0 ? sideA : -sideA;
                var outline = Simplify(Clip(caps[pocket], q => sign * Vec3.Dot((q - mid).Horizontal, across))).ToArray();
                result[half] = new CapPiece(outline, Triangulate(outline), RailOf(2 * pocket + half));
            }
            return result;
        }

        // Отсечение многоугольника полуплоскостью side ≥ 0 (Сазерленд — Ходжман); обход сохраняется.
        private static List<Vec3> Clip(Vec3[] polygon, Func<Vec3, double> side)
        {
            const double eps = 1e-12;
            var output = new List<Vec3>();
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                double sa = side(a), sb = side(b);
                if (sa >= -eps) output.Add(a);
                if ((sa > eps && sb < -eps) || (sa < -eps && sb > eps)) output.Add(a + (b - a) * (sa / (sa - sb)));
            }
            return output;
        }

        private static CushionLine Shifted(in CushionLine line, double offset)
        {
            var shift = line.Normal * -offset;
            return new CushionLine(line.Start + shift, line.End + shift, line.Normal, line.Pocket);
        }

        // Внешний край рельса у губки jaw.
        private CushionLine OuterLine(int jaw)
        {
            for (int rail = 0; rail < 6; rail++)
                if (TableGeometry.RailJaws[rail, 0] == jaw || TableGeometry.RailJaws[rail, 1] == jaw)
                    return Shifted(Geometry.Lines[rail], Geometry.Spec.Frame.RailWidth - EdgeRadius);
            throw new ArgumentOutOfRangeException(nameof(jaw));
        }

        private static Vec3 Intersect(in CushionLine a, in CushionLine b) => Cross(a, 0, b, 0);

        // Путь борта rail, сдвинутый на offset вглубь резины, на высоте height.
        private Vec3[] Path(int rail, double offset, double height)
        {
            var g = Geometry;
            var line = g.Lines[rail];
            var jawA = g.Lines[6 + TableGeometry.RailJaws[rail, 0]];
            var jawB = g.Lines[6 + TableGeometry.RailJaws[rail, 1]];
            var arcA = g.Arcs[TableGeometry.RailJaws[rail, 0]];
            var arcB = g.Arcs[TableGeometry.RailJaws[rail, 1]];
            double outer = g.Spec.Frame.RailWidth - EdgeRadius;

            var points = new Vec3[2 * ArcSteps + 4];
            int n = 0;
            points[n++] = Cross(jawA, offset, line, outer);
            n = Arc(points, n, arcA, jawA, line, offset);
            n = Arc(points, n, arcB, line, jawB, offset);
            points[n++] = Cross(jawB, offset, line, outer);
            for (int j = 0; j < points.Length; j++) points[j] = new Vec3(points[j].X, points[j].Y, height);
            return points;
        }

        // Закругление от прямой from к прямой to. Если сдвиг больше радиуса, дуга вырождается в угол.
        private static int Arc(Vec3[] points, int n, CushionArc arc, CushionLine from, CushionLine to, double offset)
        {
            if (offset >= arc.Radius)
            {
                var corner = Cross(from, offset, to, offset);
                for (int s = 0; s <= ArcSteps; s++) points[n++] = corner;
                return n;
            }
            double a0 = Math.Atan2(from.Normal.Y, from.Normal.X);
            double sweep = Math.Atan2(to.Normal.Y, to.Normal.X) - a0;
            if (sweep > Math.PI) sweep -= 2 * Math.PI;
            if (sweep < -Math.PI) sweep += 2 * Math.PI;
            double r = arc.Radius - offset;
            for (int s = 0; s <= ArcSteps; s++)
            {
                double a = a0 + sweep * s / ArcSteps;
                points[n++] = arc.Center + new Vec3(Math.Cos(a), Math.Sin(a), 0) * r;
            }
            return n;
        }

        // Пересечение прямой a, сдвинутой вглубь на da, с прямой b, сдвинутой на db.
        private static Vec3 Cross(CushionLine a, double da, CushionLine b, double db)
        {
            var p = a.Start - a.Normal * da;
            var q = b.Start - b.Normal * db;
            double denom = a.Direction.X * b.Direction.Y - a.Direction.Y * b.Direction.X;
            var w = q - p;
            double t = (w.X * b.Direction.Y - w.Y * b.Direction.X) / denom;
            return p + a.Direction * t;
        }

        // Носы всех бортов подряд, у каждой лузы путь обрезается линией падения.
        private Vec3[] BuildBed()
        {
            var g = Geometry;
            var outline = new List<Vec3>();
            for (int rail = 0; rail < 6; rail++)
            {
                var path = Path(rail, 0, 0);
                var dropA = Back(g.Drops[g.Lines[6 + TableGeometry.RailJaws[rail, 0]].Pocket]);
                var dropB = Back(g.Drops[g.Lines[6 + TableGeometry.RailJaws[rail, 1]].Pocket]);
                int first = 0;
                while (Side(dropA, path[first]) < 0) first++;
                int last = path.Length - 1;
                while (Side(dropB, path[last]) < 0) last--;
                var start = Clip(dropA, path[first - 1], path[first]);
                // Дуга лузы между концом предыдущего борта и началом этого (линия падения у них общая).
                if (outline.Count > 0) AddArc(outline, outline[outline.Count - 1], start, dropA);
                outline.Add(start);
                for (int j = first; j <= last; j++) outline.Add(path[j]);
                outline.Add(Clip(dropB, path[last + 1], path[last]));
            }
            var firstDrop = Back(g.Drops[g.Lines[6 + TableGeometry.RailJaws[0, 0]].Pocket]);
            AddArc(outline, outline[outline.Count - 1], outline[0], firstDrop);
            return Simplify(outline).ToArray();
        }

        private static double Side(in CushionLine drop, Vec3 p) => Vec3.Dot(drop.Normal, p - drop.Start);

        // Линия падения, сдвинутая вглубь лузы до конца резины губок: по ней режется сукно.
        private CushionLine Back(in CushionLine drop)
        {
            double depth = holeDepth[drop.Pocket];
            return new CushionLine(drop.Start - drop.Normal * depth, drop.End - drop.Normal * depth, drop.Normal, drop.Pocket);
        }

        // Дуга окружности от from до to (без концов), выгнутая к полю на BedArcBulge полухорды.
        private void AddArc(List<Vec3> outline, Vec3 from, Vec3 to, in CushionLine drop)
        {
            const int steps = 12;
            var mid = (from + to) * 0.5;
            double half = (to - from).Length / 2, bulge = half * BedArcBulge;
            double radius = (half * half + bulge * bulge) / (2 * bulge);
            var centre = mid - drop.Normal * (radius - bulge);
            var arc = new List<Vec3> { from };
            double a0 = Math.Atan2(from.Y - centre.Y, from.X - centre.X), a1 = Math.Atan2(to.Y - centre.Y, to.X - centre.X);
            double sweep = a1 - a0;
            // Короткая дуга — та, что проходит через вершину у поля.
            if (sweep > Math.PI) sweep -= 2 * Math.PI;
            if (sweep < -Math.PI) sweep += 2 * Math.PI;
            for (int s = 1; s < steps; s++)
            {
                double a = a0 + sweep * s / steps;
                var p = centre + new Vec3(Math.Cos(a), Math.Sin(a), 0) * radius;
                outline.Add(p);
                arc.Add(p);
            }
            arc.Add(to);
            bedArcs[drop.Pocket] = arc.ToArray();
        }

        private static Vec3 Clip(in CushionLine drop, Vec3 outside, Vec3 inside)
        {
            double a = Side(drop, outside), b = Side(drop, inside);
            return outside + (inside - outside) * (a / (a - b));
        }

        // Убирает совпадающие и лежащие на одной прямой точки: для разрезания на треугольники они лишние.
        private static List<Vec3> Simplify(List<Vec3> points)
        {
            var result = new List<Vec3>(points);
            bool changed = true;
            while (changed && result.Count > 3)
            {
                changed = false;
                for (int i = 0; i < result.Count; i++)
                {
                    var prev = result[(i + result.Count - 1) % result.Count];
                    var next = result[(i + 1) % result.Count];
                    var p = result[i];
                    double cross = (p.X - prev.X) * (next.Y - p.Y) - (p.Y - prev.Y) * (next.X - p.X);
                    if ((p - prev).Length < 1e-9 || Math.Abs(cross) < 1e-12)
                    {
                        result.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
            }
            return result;
        }

        /// <summary>Разрезание простого многоугольника против часовой стрелки на треугольники («отрезание ушей»).</summary>
        internal static int[] Triangulate(Vec3[] polygon)
        {
            var left = new List<int>();
            for (int i = 0; i < polygon.Length; i++) left.Add(i);
            var triangles = new List<int>();
            while (left.Count > 3)
            {
                bool cut = false;
                for (int i = 0; i < left.Count && !cut; i++)
                {
                    int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                    if (Area(polygon[a], polygon[b], polygon[c]) <= 0) continue;
                    bool empty = true;
                    foreach (int k in left)
                    {
                        if (k == a || k == b || k == c) continue;
                        var p = polygon[k];
                        if (Area(polygon[a], polygon[b], p) >= 0 && Area(polygon[b], polygon[c], p) >= 0 &&
                            Area(polygon[c], polygon[a], p) >= 0)
                        {
                            empty = false;
                            break;
                        }
                    }
                    if (!empty) continue;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    left.RemoveAt(i);
                    cut = true;
                }
                if (!cut) throw new InvalidOperationException("Контур сукна самопересекается.");
            }
            triangles.Add(left[0]);
            triangles.Add(left[1]);
            triangles.Add(left[2]);
            return triangles.ToArray();
        }

        internal static double Area(Vec3 a, Vec3 b, Vec3 c) =>
            0.5 * ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
    }
}
