using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Корпус стола под бортами и фурнитура луз. Царга (боковая доска под бортом) с молдингами и филёнками,
    /// пилястры над ногами, точёные ноги. У пирамиды углы и середины длинных сторон открыты — там висят сетки, над
    /// лузами кожаная скоба и латунная накладка. У пула царга сплошная, луза — закрытый стакан, на углу плоская накладка
    /// с резиновым кольцом. Координаты Unity, сукно на высоте 0.
    /// </summary>
    public static class TableBody
    {
        public sealed class Frame
        {
            public Mesh Wood;
            public Vector3[] Legs;
            public float LegHeight;
        }

        private const float Thickness = 0.035f;

        public static Frame Build(TableShape shape, bool pyramid)
        {
            var spec = shape.Geometry.Spec;
            var frame = spec.Frame;
            float outerX = (float)(spec.PlayLength / 2 + frame.RailWidth), outerZ = (float)(spec.PlayWidth / 2 + frame.RailWidth);
            // Царга почти заподлицо с рельсом: стол читается одним массивом, ноги держат её.
            const float inset = 0.006f;
            float faceX = outerX - inset, faceZ = outerZ - inset;
            float top = (float)-frame.SlateThickness, bottom = pyramid ? -0.30f : -0.24f;

            // Пирамида: царга обрывается перед лузами — там кожаный короб лузы и сетка, как у русского стола.
            float endX = faceX, endZ = faceZ - Thickness, gap = 0;
            if (pyramid)
            {
                endX = endZ = float.MaxValue;
                for (int p = 0; p < 6; p++)
                {
                    bool side = p == 1 || p == 4;
                    foreach (var v in shape.Opening(p))
                    {
                        var u = PhysicsSpace.ToUnity(v);
                        if (side) gap = Mathf.Max(gap, Mathf.Abs(u.x) + 0.02f);
                        else
                        {
                            endX = Mathf.Min(endX, Mathf.Abs(u.x) - 0.02f);
                            endZ = Mathf.Min(endZ, Mathf.Abs(u.z) - 0.02f);
                        }
                    }
                }
            }

            int perSide = pyramid ? (spec.PlayLength > 2.6 ? 4 : 2) : 2;
            float legX = endX - 0.1f;
            var legs = new List<Vector3>();
            var posts = new List<float>();
            for (int i = 0; i < perSide; i++)
                posts.Add(-legX + 2 * legX * i / (perSide - 1));

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (float sz in new[] { -1f, 1f })
            {
                // Длинная сторона: куски царги между лузами, филёнки между пилястрами.
                var pieces = gap > 0 ? new[] { (-endX, -gap), (gap, endX) } : new[] { (-endX, endX) };
                foreach (var (x0, x1) in pieces)
                {
                    float extra = pyramid ? 0 : 0.012f;
                    Wall(vertices, triangles, x0, x1, faceZ, sz, top, bottom, true, pyramid ? 0 : extra);
                }
                for (int i = 0; i + 1 < posts.Count; i++)
                {
                    float a = posts[i] + 0.08f, b = posts[i + 1] - 0.08f;
                    if (gap > 0 && a < 0 && b > 0)
                    {
                        Panel(vertices, triangles, a, -gap, faceZ, sz, top, bottom, true);
                        Panel(vertices, triangles, gap, b, faceZ, sz, top, bottom, true);
                    }
                    else Panel(vertices, triangles, a, b, faceZ, sz, top, bottom, true);
                }
                foreach (float px in posts)
                {
                    Shapes.Box(vertices, triangles, Swap(new Vector3(px - 0.08f, bottom, sz * (faceZ - Thickness)), true),
                        Swap(new Vector3(px + 0.08f, top, sz * (faceZ + 0.016f)), true));
                    legs.Add(new Vector3(px, bottom, sz * (faceZ - 0.065f)));
                }

                // Короткая сторона: одна филёнка во всю ширину.
                Wall(vertices, triangles, -endZ, endZ, faceX, sz, top, bottom, false, 0);
                Panel(vertices, triangles, -endZ + 0.06f, endZ - 0.06f, faceX, sz, top, bottom, false);
            }

            if (pyramid) Niches(vertices, triangles, frame, faceX, faceZ, endX, endZ, gap, top, bottom);
            var mesh = TableMeshes.Finish("Frame", vertices, triangles, spec);
            return new Frame { Wood = mesh, Legs = legs.ToArray(), LegHeight = (float)frame.BedHeight + bottom };
        }

        // Ниши под лузами в проёмах царги: короб и сетка висят в нише, за ними — стенки, сверху — потолок (лицом вниз),
        // так что ни сбоку, ни снизу сквозь лузу не видно.
        private static void Niches(List<Vector3> v, List<int> t, TableFrame frame, float faceX, float faceZ, float endX, float endZ,
            float gap, float top, float bottom)
        {
            const float wall = 0.02f;
            float ceiling = top - 0.001f;
            float back = faceZ - (float)frame.RailWidth - 0.03f;
            foreach (float sz in new[] { -1f, 1f })
            {
                // Средняя луза: задняя стенка под плитой и бока по краям проёма.
                Shapes.Box(v, t, new Vector3(-gap, bottom, sz * (back - wall)), new Vector3(gap, top, sz * back));
                foreach (float sx in new[] { -1f, 1f })
                    Shapes.Box(v, t, new Vector3(sx * gap, bottom, sz * back), new Vector3(sx * (gap + wall), top, sz * (faceZ - Thickness)));
                Shapes.Polygon(v, t, new[]
                {
                    new Vector3(-gap, ceiling, sz * back), new Vector3(gap, ceiling, sz * back),
                    new Vector3(gap, ceiling, sz * faceZ), new Vector3(-gap, ceiling, sz * faceZ),
                }, Vector3.down);

                // Угловые: две стенки по внутренним краям угла и потолок со срезанным углом стола.
                foreach (float sx in new[] { -1f, 1f })
                {
                    Shapes.Box(v, t, new Vector3(sx * (endX - wall), bottom, sz * endZ), new Vector3(sx * endX, top, sz * faceZ));
                    Shapes.Box(v, t, new Vector3(sx * endX, bottom, sz * (endZ - wall)), new Vector3(sx * faceX, top, sz * endZ));
                    const float cut = 0.015f;
                    Shapes.Polygon(v, t, new[]
                    {
                        new Vector3(sx * endX, ceiling, sz * endZ), new Vector3(sx * faceX, ceiling, sz * endZ),
                        new Vector3(sx * faceX, ceiling, sz * (faceZ - cut)), new Vector3(sx * (faceX - cut), ceiling, sz * faceZ),
                        new Vector3(sx * endX, ceiling, sz * faceZ),
                    }, Vector3.down);
                }
            }
        }

        // Стенка царги вдоль оси (along — от a до b) с молдингами внизу и вверху; face — внешняя грань, sign — сторона.
        // long: стенка вдоль X (длинная сторона), иначе вдоль Z — координаты меняются местами.
        private static void Wall(List<Vector3> v, List<int> t, float a, float b, float face, float sign, float top, float bottom, bool along,
            float cornerExtra)
        {
            Box(v, t, a, b, face - Thickness, face, sign, bottom, top, along);
            Box(v, t, a - cornerExtra, b + cornerExtra, face - Thickness, face + 0.012f, sign, bottom, bottom + 0.035f, along);
            Box(v, t, a - cornerExtra * 0.66f, b + cornerExtra * 0.66f, face - Thickness, face + 0.008f, sign, top - 0.022f, top, along);
        }

        // Филёнка: рамка из четырёх реек на внешней грани.
        private static void Panel(List<Vector3> v, List<int> t, float a, float b, float face, float sign, float top, float bottom, bool along)
        {
            if (b - a < 0.12f) return;
            const float bar = 0.018f, proud = 0.006f;
            float y0 = bottom + 0.06f, y1 = top - 0.045f;
            if (y1 - y0 < 0.06f) return;
            Box(v, t, a, b, face, face + proud, sign, y0, y0 + bar, along);
            Box(v, t, a, b, face, face + proud, sign, y1 - bar, y1, along);
            Box(v, t, a, a + bar, face, face + proud, sign, y0 + bar, y1 - bar, along);
            Box(v, t, b - bar, b, face, face + proud, sign, y0 + bar, y1 - bar, along);
        }

        private static void Box(List<Vector3> v, List<int> t, float a, float b, float d0, float d1, float sign, float y0, float y1, bool along)
        {
            var min = new Vector3(a, y0, sign > 0 ? d0 : -d1);
            var max = new Vector3(b, y1, sign > 0 ? d1 : -d0);
            Shapes.Box(v, t, Swap(min, along), Swap(max, along));
        }

        // Для коротких сторон: «вдоль» — это Z, «вглубь» — X.
        private static Vector3 Swap(Vector3 p, bool along) => along ? p : new Vector3(p.z, p.y, p.x);

        /// <summary>Точёная нога высоты height от пола (у основания y = 0) — балясина с шаром и поясками.</summary>
        public static Mesh Leg(float height, bool chunky)
        {
            float k = chunky ? 1.15f : 1f;
            var shape = new (float t, float r)[]
            {
                (0, 0), (0, 0.050f), (0.03f, 0.056f), (0.06f, 0.056f), (0.075f, 0.046f), (0.10f, 0.044f), (0.16f, 0.062f), (0.26f, 0.082f),
                (0.36f, 0.084f), (0.46f, 0.070f), (0.56f, 0.050f), (0.62f, 0.042f), (0.66f, 0.042f), (0.66f, 0.054f), (0.70f, 0.054f),
                (0.70f, 0.044f), (0.78f, 0.046f), (0.88f, 0.060f), (0.94f, 0.064f), (0.97f, 0.064f), (1, 0.058f), (1, 0),
            };
            var profile = new List<Vector2>();
            foreach (var (t, r) in shape) profile.Add(new Vector2(t * height, r * k));
            // Развёртка в метрах: вдоль ноги — волокна (u), по кругу — длина окружности.
            return Shapes.Lathe("Leg", profile, 40, 2 * Mathf.PI * 0.065f * k, 1, 40, true);
        }

        /// <summary>Пирамида: кожаная скоба по краю выреза (и кожа на стенке лузы) — меш leather; латунная накладка — metal.</summary>
        public static void RussianHardware(TableShape shape, out Mesh leather, out Mesh metal)
        {
            var lip = new[]
            {
                new Vector2(-0.002f, -0.03f), new Vector2(-0.002f, 0.003f), new Vector2(0.001f, 0.0062f), new Vector2(0.006f, 0.007f),
                new Vector2(0.011f, 0.0052f), new Vector2(0.014f, 0), new Vector2(0.014f, -0.014f),
            };
            var plate = new[] { new Vector2(0.014f, 0.0003f), new Vector2(0.014f, 0.0018f), new Vector2(0.036f, 0.0018f), new Vector2(0.036f, 0.0003f) };
            leather = Along(shape, "Leather", lip, false);
            metal = Along(shape, "Brass", plate, false);
        }

        /// <summary>Пул: плоская накладка на угол и стык средних луз — metal; резиновое кольцо по краю выреза — rubber.</summary>
        public static void PoolHardware(TableShape shape, out Mesh rubber, out Mesh metal)
        {
            var ring = new[]
            {
                new Vector2(-0.0015f, -0.03f), new Vector2(-0.0015f, 0.004f), new Vector2(0.002f, 0.0065f), new Vector2(0.006f, 0.0055f),
                new Vector2(0.0075f, 0.0024f), new Vector2(0.0075f, -0.014f),
            };
            var plate = new[] { new Vector2(0.007f, 0.0004f), new Vector2(0.007f, 0.0024f), new Vector2(0.058f, 0.0024f), new Vector2(0.058f, 0.0004f) };
            rubber = Along(shape, "Liner", ring, false);
            metal = Along(shape, "Plates", plate, true);
        }

        // Профиль вдоль края выреза каждой лузы; концы — по линии падения, чтобы ничего не висело над резиной.
        private static Mesh Along(TableShape shape, string name, IReadOnlyList<Vector2> profile, bool clampToRail)
        {
            var spec = shape.Geometry.Spec;
            // Накладка не заходит на скругление края рельса.
            float edge = (float)(spec.Frame.RailWidth - TableShape.EdgeRadius) - 0.001f;
            float outerX = (float)(spec.PlayLength / 2) + edge, outerZ = (float)(spec.PlayWidth / 2) + edge;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int p = 0; p < 6; p++)
            {
                var path = new List<Vector3>();
                foreach (var v in shape.CapRim(p)) path.Add(PhysicsSpace.ToUnity(v));
                var centre = Vector3.zero;
                foreach (var v in path) centre += v;
                centre /= path.Count;
                // Концы — по срезу резины поперёк губки, наружу от проёма: торец ложится на ступеньку над резиной.
                var startSide = PhysicsSpace.ToUnity(-shape.Geometry.Lines[6 + 2 * p].Normal);
                var endSide = PhysicsSpace.ToUnity(-shape.Geometry.Lines[7 + 2 * p].Normal);
                var side = Shapes.Outward(path, centre, startSide, endSide);
                int first = vertices.Count;
                Shapes.Sweep(vertices, triangles, path, side, profile, true);
                if (!clampToRail) continue;
                // Угол стола скруглён: в угловой зоне — ещё и по дуге.
                float round = (float)(TableShape.CornerRadius - TableShape.EdgeRadius) - 0.001f;
                for (int i = first; i < vertices.Count; i++)
                {
                    var q = new Vector3(Mathf.Clamp(vertices[i].x, -outerX, outerX), vertices[i].y, Mathf.Clamp(vertices[i].z, -outerZ, outerZ));
                    var hub = new Vector3(Mathf.Sign(q.x) * (outerX - round), q.y, Mathf.Sign(q.z) * (outerZ - round));
                    if (Mathf.Abs(q.x) > outerX - round && Mathf.Abs(q.z) > outerZ - round && (q - hub).magnitude > round)
                        q = hub + (q - hub).normalized * round;
                    vertices[i] = q;
                }
            }
            return TableMeshes.Finish(name, vertices, triangles);
        }

        /// <summary>
        /// Сетки пирамиды: мешок от низа кожаного короба (по проёму лузы, спереди — по срезу плиты) вниз на depth,
        /// раздувается к середине и остаётся широким у дна — в нём лежат забитые шары (BallsView).
        /// UV в метрах на cell — текстура сетки повторяется.
        /// </summary>
        public static Mesh Nets(TableShape shape, float top, float depth, float cell)
        {
            const int levels = 9;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int p = 0; p < 6; p++)
            {
                var ring = new List<Vector3>();
                foreach (var v in shape.Opening(p)) ring.Add(PhysicsSpace.ToUnity(v));
                // Замыкаем по срезу плиты: от конца выреза назад к началу.
                var a = ring[ring.Count - 1];
                var b = ring[0];
                for (int i = 1; i < 6; i++) ring.Add(Vector3.Lerp(a, b, i / 6f));
                var centre = Vector3.zero;
                foreach (var v in ring) centre += v;
                centre /= ring.Count;
                int n = ring.Count;
                var lengths = new float[n + 1];
                for (int i = 0; i < n; i++) lengths[i + 1] = lengths[i] + Vector3.Distance(ring[i], ring[(i + 1) % n]);
                int start = vertices.Count;
                for (int k = 0; k <= levels; k++)
                {
                    float f = (float)k / levels;
                    float scale = 1 + 0.95f * Mathf.Sin(Mathf.PI * 0.85f * f);
                    // Сетка провисает: низ немного уходит наружу, от стола.
                    var sag = new Vector3(centre.x, 0, centre.z).normalized * (0.02f * f * f);
                    for (int i = 0; i <= n; i++)
                    {
                        var r = ring[i % n];
                        var q = centre + (r - centre) * scale + sag;
                        vertices.Add(new Vector3(q.x, top - depth * f, q.z));
                        uv.Add(new Vector2(lengths[i] * scale / cell, -depth * f / cell));
                    }
                }
                for (int k = 0; k < levels; k++)
                    for (int i = 0; i < n; i++)
                    {
                        int q0 = start + k * (n + 1) + i, q1 = q0 + 1, q2 = q0 + n + 1, q3 = q2 + 1;
                        triangles.Add(q0); triangles.Add(q2); triangles.Add(q1);
                        triangles.Add(q1); triangles.Add(q2); triangles.Add(q3);
                    }
                // Дно: веер к центру.
                int bottomRing = start + levels * (n + 1);
                int tip = vertices.Count;
                var last = vertices[bottomRing];
                var sagEnd = new Vector3(centre.x, 0, centre.z).normalized * 0.02f;
                vertices.Add(new Vector3(centre.x + sagEnd.x, top - depth - 0.02f, centre.z + sagEnd.z));
                uv.Add(new Vector2(0, (-depth - 0.02f) / cell));
                for (int i = 0; i < n; i++)
                {
                    triangles.Add(bottomRing + i); triangles.Add(tip); triangles.Add(bottomRing + i + 1);
                }
            }
            var mesh = new Mesh { name = "Nets", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
