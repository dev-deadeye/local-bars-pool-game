using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Меши стола из TableShape: сукно, резина и дерево бортов, чашки луз, отметки и метки.
    /// </summary>
    public static class TableMeshes
    {
        /// <summary>Сукно поля с вырезами луз.</summary>
        public static Mesh Bed(TableShape shape)
        {
            var vertices = new List<Vector3>();
            foreach (var p in shape.BedOutline) vertices.Add(PhysicsSpace.ToUnity(p));
            var triangles = new List<int>();
            var t = shape.BedTriangles;
            for (int i = 0; i < t.Length; i += 3) AddTriangle(vertices, triangles, t[i], t[i + 1], t[i + 2], Vector3.up);
            // Край выреза: сукно заворачивает вниз по дуге, на толщину плиты.
            float down = (float)-shape.Geometry.Spec.Frame.SlateThickness;
            for (int p = 0; p < shape.Geometry.Drops.Count; p++)
            {
                var arc = shape.BedArc(p);
                var hole = PhysicsSpace.ToUnity(-shape.Geometry.Drops[p].Normal);
                for (int k = 0; k + 1 < arc.Length; k++)
                {
                    var a = PhysicsSpace.ToUnity(arc[k]);
                    var b = PhysicsSpace.ToUnity(arc[k + 1]);
                    Wall(vertices, triangles, a, b, b + Vector3.up * down, a + Vector3.up * down, hole);
                }
            }
            return Finish("Bed", vertices, triangles);
        }

        /// <summary>
        /// Полосы профиля бортов из материала surface. Сукно на резине гладкое, дерево с острыми гранями.
        /// </summary>
        public static Mesh Rails(TableShape shape, TableSurface surface)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            bool smooth = surface == TableSurface.Cloth;
            var uv = smooth ? null : new List<Vector2>();
            var profile = shape.Profile;
            for (int rail = 0; rail < 6; rail++)
            {
                var rows = smooth ? shape.Cushion(rail) : shape.Rail(rail);
                for (int k = 0; k + 1 < profile.Count; k++)
                {
                    if (profile[k].Surface != surface) continue;
                    double dOffset = profile[k + 1].Offset - profile[k].Offset;
                    double dHeight = profile[k + 1].Height - profile[k].Height;
                    var low = rows[k];
                    var high = rows[k + 1];
                    int start = vertices.Count;
                    if (smooth)
                    {
                        foreach (var p in low) vertices.Add(PhysicsSpace.ToUnity(p));
                        foreach (var p in high) vertices.Add(PhysicsSpace.ToUnity(p));
                    }
                    for (int j = 0; j + 1 < low.Length; j++)
                    {
                        var outward = Outward(low[j], low[j + 1], high[j], high[j + 1], dOffset, dHeight);
                        int a, b, c, d;
                        if (smooth)
                        {
                            a = start + j;
                            b = start + j + 1;
                            c = start + low.Length + j;
                            d = start + low.Length + j + 1;
                        }
                        else
                        {
                            a = vertices.Count;
                            foreach (var p in new[] { low[j], low[j + 1], high[j], high[j + 1] })
                            {
                                vertices.Add(PhysicsSpace.ToUnity(p));
                                uv.Add(Grain(shape, rail, p));
                            }
                            b = a + 1;
                            c = a + 2;
                            d = a + 3;
                        }
                        AddTriangle(vertices, triangles, a, b, d, outward);
                        AddTriangle(vertices, triangles, a, d, c, outward);
                    }
                }
            }
            return Finish(surface == TableSurface.Cloth ? "Cushions" : "Rails", vertices, triangles, shape.Geometry.Spec, uv);
        }

        /// <summary>Сколько метров развёртки по v занимает одна доска текстуры дерева (SurfaceArt.Wood режет текстуру на доски).</summary>
        public const float WoodBoard = 0.3f;

        /// <summary>
        /// Развёртка дерева борта rail в метрах: u — вдоль борта (и на губках тоже — брусок срезан под углом), v — от носа
        /// вглубь, сдвинутое на свою доску текстуры. Так у каждого борта своя доска, волокна идут вдоль него.
        /// </summary>
        public static Vector2 Grain(TableShape shape, int rail, Vec3 point)
        {
            var line = shape.Geometry.Lines[rail];
            var q = (point - line.Start).Horizontal;
            double along = Vec3.Dot(q, line.Direction), across = -Vec3.Dot(q, line.Normal);
            return new Vector2((float)(along + rail * 0.37), BoardV(shape, rail, across));
        }

        // v доски борта rail для точки на глубине across от носа: край резины — у начала доски (с полем 2 см).
        private static float BoardV(TableShape shape, int rail, double across) =>
            (float)(across - shape.Geometry.Spec.Frame.CushionWidth + 0.02 + rail % 4 * WoodBoard);

        /// <summary>
        /// Лузы: короб под проёмом — стенки по губкам, по срезу плиты и у внешнего края рельса (от сукна вниз на depth),
        /// стенка выреза в дереве (от верха рельса вниз) и, если bottom, дно (пул — закрытый стакан; у пирамиды снизу
        /// висит сетка). Стенки двусторонние: снаружи стола короб глухой, насквозь не видно.
        /// </summary>
        public static Mesh Pockets(TableShape shape, double depth, bool bottom)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var g = shape.Geometry;
            float low = (float)-depth;
            for (int p = 0; p < g.Drops.Count; p++)
            {
                var drop = g.Drops[p];
                var jawA = g.Lines[6 + 2 * p];
                var jawB = g.Lines[7 + 2 * p];
                var a0 = PhysicsSpace.ToUnity(Meet(jawA, drop.Start, drop.Direction));
                var b0 = PhysicsSpace.ToUnity(Meet(jawB, drop.Start, drop.Direction));
                // Задняя стенка чуть внутри лицевой грани рельса, чтобы не мерцать с ней.
                var outerA = Outer(g, 2 * p, 0.004);
                var outerB = Outer(g, 2 * p + 1, 0.004);
                var a1 = PhysicsSpace.ToUnity(Meet(jawA, outerA.Start, outerA.Direction));
                var b1 = PhysicsSpace.ToUnity(Meet(jawB, outerB.Start, outerB.Direction));
                var inside = (a0 + b0 + a1 + b1) * 0.25f;
                var down = Vector3.up * low;
                if (bottom) Wall(vertices, triangles, a0 + down, b0 + down, b1 + down, a1 + down, Vector3.up);
                Wall(vertices, triangles, a0, a1, a1 + down, a0 + down, inside - (a0 + a1) * 0.5f);
                Wall(vertices, triangles, b0, b1, b1 + down, b0 + down, inside - (b0 + b1) * 0.5f);
                Wall(vertices, triangles, a0, b0, b0 + down, a0 + down, inside - (a0 + b0) * 0.5f);
                Wall(vertices, triangles, a1, b1, b1 + down, a1 + down, inside - (a1 + b1) * 0.5f);
                // Стенка выреза в дереве: от верха рельса вниз, лицом в проём.
                var rim = shape.CapRim(p);
                var hole = PhysicsSpace.ToUnity((drop.Start + drop.End) * 0.5);
                for (int k = 0; k + 1 < rim.Length; k++)
                {
                    var r0 = PhysicsSpace.ToUnity(rim[k]);
                    var r1 = PhysicsSpace.ToUnity(rim[k + 1]);
                    var r0Down = new Vector3(r0.x, low, r0.z);
                    var r1Down = new Vector3(r1.x, low, r1.z);
                    var facing = hole - (r0 + r1) * 0.5f;
                    facing.y = 0;
                    Wall(vertices, triangles, r0, r1, r1Down, r0Down, facing);
                }
            }
            DoubleSided(vertices, triangles);
            return Finish("Pockets", vertices, triangles);
        }

        // Обратная сторона каждого треугольника — своими вершинами, чтобы нормали не гасили друг друга.
        private static void DoubleSided(List<Vector3> vertices, List<int> triangles)
        {
            int count = triangles.Count;
            for (int t = 0; t < count; t += 3)
            {
                int start = vertices.Count;
                vertices.Add(vertices[triangles[t]]);
                vertices.Add(vertices[triangles[t + 2]]);
                vertices.Add(vertices[triangles[t + 1]]);
                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
            }
        }

        // Внешний край рельса, к которому выходит губка jaw (у борта, на конце которого она стоит).
        private static CushionLine Outer(TableGeometry g, int jaw, double inset = 0)
        {
            for (int rail = 0; rail < 6; rail++)
                if (TableGeometry.RailJaws[rail, 0] == jaw || TableGeometry.RailJaws[rail, 1] == jaw)
                {
                    var line = g.Lines[rail];
                    var shift = line.Normal * -(g.Spec.Frame.RailWidth - inset);
                    return new CushionLine(line.Start + shift, line.End + shift, line.Normal, -1);
                }
            throw new System.ArgumentOutOfRangeException(nameof(jaw));
        }

        // Пересечение прямой губки с прямой через point в направлении direction.
        private static Vec3 Meet(in CushionLine jaw, Vec3 point, Vec3 direction)
        {
            double denom = jaw.Direction.X * direction.Y - jaw.Direction.Y * direction.X;
            var w = point - jaw.Start;
            double t = (w.X * direction.Y - w.Y * direction.X) / denom;
            return jaw.Start + jaw.Direction * t;
        }

        private static void Wall(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
        {
            int i = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            AddTriangle(vertices, triangles, i, i + 1, i + 2, facing);
            AddTriangle(vertices, triangles, i, i + 2, i + 3, facing);
        }

        /// <summary>Крышки рельса над лузами: сплошной угол с вырезом.</summary>
        /// <param name="stepFrom">Сколько метров ступеньки над торцом резины от носа закрывает фурнитура (её торец).</param>
        public static Mesh Caps(TableShape shape, float stepFrom)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var uv = new List<Vector2>();
            for (int p = 0; p < shape.Geometry.Drops.Count; p++)
                foreach (var piece in shape.CapPieces(p))
                {
                    int start = vertices.Count;
                    foreach (var v in piece.Outline)
                    {
                        vertices.Add(PhysicsSpace.ToUnity(v));
                        uv.Add(Grain(shape, piece.Rail, v));
                    }
                    var t = piece.Triangles;
                    for (int i = 0; i < t.Length; i += 3)
                        AddTriangle(vertices, triangles, start + t[i], start + t[i + 1], start + t[i + 2], Vector3.up);
                }
            // Ступенька дерева над торцом резины: на срезе поперёк губки, лицом назад вдоль губки — к полю.
            for (int p = 0; p < shape.Geometry.Drops.Count; p++)
                for (int side = 0; side < 2; side++)
                {
                    var q = shape.CapStep(p, side);
                    var jaw = shape.Geometry.Lines[6 + 2 * p + side];
                    double along = (q[1] - q[0]).Horizontal.Length;
                    if (stepFrom >= along) continue;
                    double t = stepFrom / along;
                    var lowNose = q[0] + (q[1] - q[0]) * t;
                    var highNose = q[3] + (q[2] - q[3]) * t;
                    Wall(vertices, triangles, PhysicsSpace.ToUnity(lowNose), PhysicsSpace.ToUnity(q[1]), PhysicsSpace.ToUnity(q[2]),
                        PhysicsSpace.ToUnity(highNose), PhysicsSpace.ToUnity(-jaw.Direction));
                }
            return Finish("Caps", vertices, triangles, shape.Geometry.Spec, uv);
        }

        /// <summary>
        /// Внешний край рельса: скругление радиуса TableShape.EdgeRadius от верха рельса и лицевая грань до низа плиты.
        /// По куску на каждый борт: в углах стол собран «на ус», у средних луз — встык. Развёртка продолжает доску борта
        /// через скругление на лицевую грань, как у цельного бруска.
        /// </summary>
        public static Mesh Apron(TableShape shape)
        {
            var g = shape.Geometry;
            var frame = g.Spec.Frame;
            double r = TableShape.EdgeRadius;
            float top = (float)shape.Profile[shape.Profile.Count - 1].Height, bottom = (float)-frame.SlateThickness;
            var profile = new List<Vector2>();
            const int arc = 8;
            for (int k = 0; k <= arc; k++)
            {
                double a = Math.PI / 2 * (1 - (double)k / arc);
                profile.Add(new Vector2((float)(-r + r * Math.Cos(a)), (float)(top - r + r * Math.Sin(a))));
            }
            profile.Add(new Vector2(0, bottom));
            var length = new float[profile.Count];
            for (int k = 1; k < profile.Count; k++) length[k] = length[k - 1] + Vector2.Distance(profile[k], profile[k - 1]);

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var uv = new List<Vector2>();
            for (int rail = 0; rail < 6; rail++)
            {
                var line = g.Lines[rail];
                var outer = new CushionLine(line.Start - line.Normal * frame.RailWidth, line.End - line.Normal * frame.RailWidth, line.Normal, -1);
                var outward = PhysicsSpace.ToUnity(-line.Normal);
                var path = new List<Vector3>();
                var side = new List<Vector3>();
                for (int end = 0; end < 2; end++)
                {
                    int jaw = TableGeometry.RailJaws[rail, end];
                    int pocket = jaw / 2;
                    var drop = g.Drops[pocket];
                    if (pocket == 1 || pocket == 4)
                    {
                        // Середина длинной стороны: встык, поперёк борта.
                        var mid = (drop.Start + drop.End) * 0.5;
                        path.Add(PhysicsSpace.ToUnity(outer.Start + outer.Direction * Vec3.Dot(mid - outer.Start, outer.Direction)));
                        side.Add(outward);
                    }
                    else
                    {
                        // Угол скруглён: кусок борта кончается в точке касания дуги угла.
                        TableShape.CornerCentre(outer, RailEdge(g, TableShape.RailOf(jaw ^ 1)), 0, out var onThis, out _);
                        path.Add(PhysicsSpace.ToUnity(onThis));
                        side.Add(outward);
                    }
                }
                int first = vertices.Count;
                Shapes.Sweep(vertices, triangles, path, side, profile);
                float v0 = BoardV(shape, rail, frame.RailWidth - r);
                for (int i = first; i < vertices.Count; i++)
                {
                    int k = (i - first) % profile.Count;
                    uv.Add(new Vector2(Grain(shape, rail, PhysicsSpace.ToPhysics(vertices[i])).x, v0 + length[k]));
                }
            }
            // Скруглённые углы: тот же профиль вдоль четверти окружности, рисунок — продолжение борта A.
            foreach (int pocket in new[] { 0, 2, 3, 5 })
            {
                int railA = TableShape.RailOf(2 * pocket), railB = TableShape.RailOf(2 * pocket + 1);
                var a = RailEdge(g, railA);
                var b = RailEdge(g, railB);
                var centre = TableShape.CornerCentre(a, b, 0, out _, out _);
                var path = new List<Vector3>();
                var side = new List<Vector3>();
                for (int s = 0; s <= 12; s++)
                {
                    var n = (a.Normal * (1 - s / 12.0) + b.Normal * (s / 12.0)).Normalized();
                    path.Add(PhysicsSpace.ToUnity(centre - n * TableShape.CornerRadius));
                    side.Add(PhysicsSpace.ToUnity(-n));
                }
                int first = vertices.Count;
                Shapes.Sweep(vertices, triangles, path, side, profile);
                float u0 = Grain(shape, railA, PhysicsSpace.ToPhysics(path[0])).x;
                float v0 = BoardV(shape, railA, frame.RailWidth - r);
                float step = (float)(TableShape.CornerRadius * Math.PI / 2 / 12);
                float sign = Vector3.Dot(path[1] - path[0], PhysicsSpace.ToUnity(g.Lines[railA].Direction)) >= 0 ? 1 : -1;
                for (int i = first; i < vertices.Count; i++)
                {
                    int k = (i - first) % profile.Count, j = (i - first) / profile.Count;
                    uv.Add(new Vector2(u0 + sign * step * j, v0 + length[k]));
                }
            }
            return Finish("Apron", vertices, triangles, g.Spec, uv);
        }

        // Внешний край рельса борта rail.
        private static CushionLine RailEdge(TableGeometry g, int rail)
        {
            var line = g.Lines[rail];
            var shift = line.Normal * -g.Spec.Frame.RailWidth;
            return new CushionLine(line.Start + shift, line.End + shift, line.Normal, -1);
        }

        /// <summary>
        /// Отметки на сукне (точки и линия дома у пирамиды) и метки на рельсах через 1/8 длины поля.
        /// </summary>
        public static Mesh Markings(TableShape shape, bool pyramid)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var spec = shape.Geometry.Spec;
            double hl = spec.PlayLength / 2, hw = spec.PlayWidth / 2, step = spec.PlayLength / 8;
            const float lift = 0.0004f;
            foreach (double x in new[] { -hl / 2, 0, hl / 2 })
                Disc(vertices, triangles, new Vector3((float)x, lift, 0), 0.006f);
            if (pyramid)
                Quad(vertices, triangles, new Vector3((float)(-hl / 2), lift, 0), 0.001f, (float)hw);

            // Метка в середине рельса, по WPA её центр в 3 11/16" от носа — почти середина дерева.
            var frame = spec.Frame;
            double inset = 0.5 * (frame.CushionWidth + frame.RailWidth);
            float top = (float)shape.Profile[4].Height + lift;
            for (int k = 1; k <= 3; k++)
            {
                foreach (double sx in new[] { -1.0, 1.0 })
                foreach (double sy in new[] { -1.0, 1.0 })
                    Disc(vertices, triangles, new Vector3((float)(sx * k * step), top, (float)(sy * (hw + inset))), 0.006f);
            }
            foreach (double y in new[] { -step, 0, step })
            foreach (double sx in new[] { -1.0, 1.0 })
                Disc(vertices, triangles, new Vector3((float)(sx * (hl + inset)), top, (float)y), 0.006f);
            return Finish("Markings", vertices, triangles);
        }

        private static void Disc(List<Vector3> vertices, List<int> triangles, Vector3 centre, float radius)
        {
            const int segments = 20;
            int c = vertices.Count;
            vertices.Add(centre);
            for (int s = 0; s < segments; s++)
            {
                float a = 2 * Mathf.PI * s / segments;
                vertices.Add(centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius);
            }
            for (int s = 0; s < segments; s++)
                AddTriangle(vertices, triangles, c, c + 1 + s, c + 1 + (s + 1) % segments, Vector3.up);
        }

        private static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 centre, float halfX, float halfZ)
        {
            int i = vertices.Count;
            vertices.Add(centre + new Vector3(-halfX, 0, -halfZ));
            vertices.Add(centre + new Vector3(halfX, 0, -halfZ));
            vertices.Add(centre + new Vector3(halfX, 0, halfZ));
            vertices.Add(centre + new Vector3(-halfX, 0, halfZ));
            AddTriangle(vertices, triangles, i, i + 1, i + 2, Vector3.up);
            AddTriangle(vertices, triangles, i, i + 2, i + 3, Vector3.up);
        }

        // Наружная нормаль полосы: профиль повёрнут вглубь резины, а вглубь — вправо по ходу пути (поле слева).
        private static Vector3 Outward(Vec3 a, Vec3 b, Vec3 c, Vec3 d, double dOffset, double dHeight)
        {
            var along = (b - a).Horizontal;
            if (along.LengthSquared < 1e-18) along = (d - c).Horizontal;
            along = along.Normalized();
            var intoRubber = new Vec3(along.Y, -along.X, 0);
            return PhysicsSpace.ToUnity(intoRubber * -dHeight + Vec3.UnitZ * dOffset);
        }

        // Треугольник лицом туда, куда смотрит outward; вырожденные не добавляются.
        private static void AddTriangle(List<Vector3> vertices, List<int> triangles, int a, int b, int c, Vector3 outward)
        {
            var normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (normal.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(normal, outward) < 0) (b, c) = (c, b);
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        /// <param name="grainFor">Стол для дерева: на верхних гранях коротких бортов волокна идут вдоль борта (по Z), а не поперёк.</param>
        /// <param name="ready">Готовая развёртка для первых вершин (доски бортов); остальным — коробочная проекция.</param>
        internal static Mesh Finish(string name, List<Vector3> vertices, List<int> triangles, TableSpec grainFor = null,
            List<Vector2> ready = null)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            // Коробочная проекция в метрах: по главной оси нормали. Материал задаёт, сколько метров на текстуру.
            var normals = mesh.normals;
            var uv = new Vector2[vertices.Count];
            for (int i = 0; i < uv.Length; i++)
            {
                if (ready != null && i < ready.Count)
                {
                    uv[i] = ready[i];
                    continue;
                }
                var n = normals[i];
                var p = vertices[i];
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                bool shortSide = grainFor != null &&
                                 Mathf.Abs(p.x) - (float)grainFor.PlayLength / 2 > Mathf.Abs(p.z) - (float)grainFor.PlayWidth / 2;
                uv[i] = ay >= ax && ay >= az ? (shortSide ? new Vector2(p.z, p.x) : new Vector2(p.x, p.z))
                    : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }
            mesh.uv = uv;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
