using System.Collections.Generic;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Генераторы геометрии: тело вращения (точёные ноги, кий) и профиль, протянутый вдоль ломаной (скобы и накладки луз).
    /// </summary>
    public static class Shapes
    {
        /// <summary>
        /// Тело вращения вокруг +Y. profile: x — высота вдоль оси (по возрастанию), y — радиус. Где профиль ломается
        /// круче crease градусов, грань остаётся острой (пояски, торцы), иначе сглаживается. UV: u — по кругу × uScale,
        /// v — высота × vScale; alongU — наоборот (у дерева волокна идут по u, а нужны вдоль оси).
        /// </summary>
        public static Mesh Lathe(string name, IReadOnlyList<Vector2> profile, int sides, float uScale, float vScale, float crease = 35,
            bool alongU = false)
        {
            int n = profile.Count;
            var normals2 = new Vector2[n - 1];
            for (int k = 0; k + 1 < n; k++)
            {
                var d = profile[k + 1] - profile[k];
                // Наружу в осях (радиус, ось): перпендикуляр к образующей.
                normals2[k] = d.sqrMagnitude < 1e-14f ? Vector2.zero : new Vector2(d.x, -d.y).normalized;
            }
            float cos = Mathf.Cos(crease * Mathf.Deg2Rad);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int k = 0; k + 1 < n; k++)
            {
                if (normals2[k] == Vector2.zero) continue;
                int start = vertices.Count;
                for (int end = 0; end < 2; end++)
                {
                    int j = k + end;
                    int neighbour = end == 0 ? k - 1 : k + 1;
                    var normal = normals2[k];
                    if (neighbour >= 0 && neighbour < n - 1 && normals2[neighbour] != Vector2.zero &&
                        Vector2.Dot(normals2[neighbour], normals2[k]) > cos)
                        normal = (normals2[neighbour] + normals2[k]).normalized;
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = 2 * Mathf.PI * s / sides;
                        var radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        vertices.Add(radial * profile[j].y + Vector3.up * profile[j].x);
                        normals.Add((radial * normal.x + Vector3.up * normal.y).normalized);
                        var coord = new Vector2((float)s / sides * uScale, profile[j].x * vScale);
                        uv.Add(alongU ? new Vector2(coord.y, coord.x) : coord);
                    }
                }
                for (int s = 0; s < sides; s++)
                {
                    int a = start + s, b = a + 1, c = a + sides + 1, d = c + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Профиль, протянутый вдоль ломаной path: точка профиля (o, h) встаёт в path[i] + side[i]·o + вверх·h.
        /// side — горизонтальные единичные «наружу» в каждой точке. Лицевая сторона — от середины профиля.
        /// </summary>
        public static void Sweep(List<Vector3> vertices, List<int> triangles, IReadOnlyList<Vector3> path, IReadOnlyList<Vector3> side,
            IReadOnlyList<Vector2> profile, bool closeEnds = false)
        {
            var centre = Vector2.zero;
            foreach (var p in profile) centre += p;
            centre /= profile.Count;
            int m = profile.Count, start = vertices.Count;
            for (int i = 0; i < path.Count; i++)
                foreach (var p in profile)
                    vertices.Add(path[i] + side[i] * p.x + Vector3.up * p.y);
            for (int i = 0; i + 1 < path.Count; i++)
                for (int k = 0; k + 1 < m; k++)
                {
                    var d = profile[k + 1] - profile[k];
                    var n2 = new Vector2(d.y, -d.x);
                    if (Vector2.Dot(n2, (profile[k] + profile[k + 1]) * 0.5f - centre) < 0) n2 = -n2;
                    var facing = (side[i] + side[i + 1]) * 0.5f * n2.x + Vector3.up * n2.y;
                    int a = start + i * m + k, b = a + 1, c = a + m, e = c + 1;
                    Oriented(vertices, triangles, a, b, e, facing);
                    Oriented(vertices, triangles, a, e, c, facing);
                }
            if (!closeEnds) return;
            // Торцы: веер из середины сечения, лицом наружу вдоль пути.
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : path.Count - 1;
                var along = end == 0 ? path[0] - path[1] : path[i] - path[i - 1];
                int hub = vertices.Count;
                vertices.Add(path[i] + side[i] * centre.x + Vector3.up * centre.y);
                for (int k = 0; k < m; k++)
                    Oriented(vertices, triangles, hub, start + i * m + k, start + i * m + (k + 1) % m, along);
            }
        }

        /// <summary>Горизонтальные нормали «от центра» для замкнутой или открытой ломаной; концы — по ends, если заданы.</summary>
        public static Vector3[] Outward(IReadOnlyList<Vector3> path, Vector3 centre, Vector3? startSide = null, Vector3? endSide = null)
        {
            var side = new Vector3[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                var t = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
                t.y = 0;
                var n = new Vector3(t.z, 0, -t.x).normalized;
                var away = path[i] - centre;
                away.y = 0;
                side[i] = Vector3.Dot(n, away) < 0 ? -n : n;
            }
            if (startSide.HasValue) side[0] = startSide.Value;
            if (endSide.HasValue) side[path.Count - 1] = endSide.Value;
            return side;
        }

        /// <summary>Многоугольник (выпуклый, по порядку) лицом в сторону facing.</summary>
        public static void Polygon(List<Vector3> vertices, List<int> triangles, IReadOnlyList<Vector3> corners, Vector3 facing)
        {
            int start = vertices.Count;
            foreach (var c in corners) vertices.Add(c);
            for (int k = 1; k + 1 < corners.Count; k++) Oriented(vertices, triangles, start, start + k, start + k + 1, facing);
        }

        /// <summary>Коробка min–max из шести граней лицом наружу.</summary>
        public static void Box(List<Vector3> vertices, List<int> triangles, Vector3 min, Vector3 max)
        {
            var c = (min + max) * 0.5f;
            Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
            void Face(Vector3 a, Vector3 b, Vector3 d, Vector3 e)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(d); vertices.Add(e);
                var facing = (a + b + d + e) * 0.25f - c;
                Oriented(vertices, triangles, i, i + 1, i + 2, facing);
                Oriented(vertices, triangles, i, i + 2, i + 3, facing);
            }
            Face(P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0));
            Face(P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1));
            Face(P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0));
            Face(P(1, 0, 0), P(1, 0, 1), P(1, 1, 1), P(1, 1, 0));
            Face(P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1));
            Face(P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1));
        }

        // Треугольник лицом в сторону facing (Unity: нормаль Cross(b − a, c − a)); вырожденные пропускаются.
        private static void Oriented(List<Vector3> vertices, List<int> triangles, int a, int b, int c, Vector3 facing)
        {
            var normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (normal.sqrMagnitude < 1e-16f) return;
            if (Vector3.Dot(normal, facing) < 0) (b, c) = (c, b);
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
    }
}
