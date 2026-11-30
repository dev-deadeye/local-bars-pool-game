using System;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Рисует развёртку шара (широта-долгота, как UV сферы Unity): основной цвет, пояс полосатого, номер в кружке или
    /// прямо по шару, точки на битке, чтобы было видно вращение. Номер рисуется через гномоническую проекцию на
    /// касательную плоскость, поэтому на шаре он ровный, а не растянутый развёрткой.
    /// </summary>
    public static class BallArt
    {
        /// <summary>Оси развёртки: u = 0 и u = 0,25 на экваторе и полюс v = 1 (как у сферы-примитива Unity).</summary>
        public static readonly Vector3 East = Vector3.left, North = Vector3.back, Up = Vector3.up;

        private static Mesh sphere;

        /// <summary>
        /// Гладкая сфера диаметра 1 с той же развёрткой, что у текстур шаров. Примитив Unity — ~500 вершин, вблизи
        /// видны грани и угловатый контур.
        /// </summary>
        public static Mesh Sphere()
        {
            if (sphere != null) return sphere;
            const int segments = 128, rings = 64;
            var vertices = new Vector3[(segments + 1) * (rings + 1)];
            var uv = new Vector2[vertices.Length];
            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings, lat = Mathf.PI * (v - 0.5f);
                for (int s = 0; s <= segments; s++)
                {
                    float u = (float)s / segments, lon = 2 * Mathf.PI * u;
                    int i = r * (segments + 1) + s;
                    vertices[i] = 0.5f * (Mathf.Cos(lat) * (Mathf.Cos(lon) * East + Mathf.Sin(lon) * North) + Mathf.Sin(lat) * Up);
                    uv[i] = new Vector2(u, v);
                }
            }
            var triangles = new int[segments * rings * 6];
            int t = 0;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int a = r * (segments + 1) + s, b = a + 1, c = a + segments + 1, d = c + 1;
                    // Порядок a, c, b: Cross(c − a, b − a) смотрит наружу — лицевая сторона в Unity.
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            sphere = new Mesh { name = "BallSphere", hideFlags = HideFlags.DontSave, vertices = vertices, uv = uv, triangles = triangles };
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = vertices[i] * 2;
            sphere.normals = normals;
            sphere.RecalculateTangents();
            sphere.RecalculateBounds();
            return sphere;
        }

        public sealed class Look
        {
            public Color Base = Color.white;
            /// <summary>Цвет пояса полосатого шара; null — сплошной.</summary>
            public Color? Band;
            /// <summary>Полуширина пояса по широте, град.</summary>
            public float BandHalfAngle = 31f;
            public string Number = "";
            /// <summary>Номер в белом кружке (пул) или прямо по шару (пирамида).</summary>
            public bool Disc;
            public Color DiscColor = new Color(0.96f, 0.95f, 0.91f);
            public float DiscAngle = 26f;
            public Color Ink = new Color(0.05f, 0.05f, 0.05f);
            /// <summary>Высота цифр в долях радиуса на касательной плоскости.</summary>
            public float DigitHeight = 0.42f;
            /// <summary>Шесть маленьких точек (биток): по ним видно винт и вращение.</summary>
            public bool Dots;
            public Color DotColor = new Color(0.8f, 0.1f, 0.1f);
        }

        /// <summary>
        /// Пиксели развёртки width×height. east и north — направления сферы Unity для u = 0 и u = 0,25 на экваторе
        /// (берутся из меша сферы), up — для v = 1. glyph(x, y) — покрытие надписи number, где высота цифр = 1,
        /// а центр надписи в нуле.
        /// </summary>
        public static Color32[] Paint(int width, int height, Look look, Vector3 east, Vector3 north, Vector3 up,
                                      Func<float, float, float> glyph, int seed)
        {
            var pixels = new Color32[width * height];
            // Номера — на долготах 90° и 270°, подальше от шва развёртки на u = 0.
            var centers = new[] { OnEquator(east, north, 0.25f), OnEquator(east, north, 0.75f) };
            var dots = new[] { east, -east, north, -north, up, -up };
            float pixel = Mathf.PI / height;
            var noise = new System.Random(seed);
            for (int y = 0; y < height; y++)
            {
                float lat = Mathf.PI * ((y + 0.5f) / height - 0.5f);
                for (int x = 0; x < width; x++)
                {
                    float lon = 2 * Mathf.PI * (x + 0.5f) / width;
                    var p = Mathf.Cos(lat) * (Mathf.Cos(lon) * east + Mathf.Sin(lon) * north) + Mathf.Sin(lat) * up;
                    var c = look.Base;
                    if (look.Band.HasValue)
                        c = Color.Lerp(c, look.Band.Value, Edge(look.BandHalfAngle * Mathf.Deg2Rad - Mathf.Abs(lat), pixel));
                    foreach (var center in centers)
                    {
                        float angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(p, center), -1, 1));
                        if (look.Disc) c = Color.Lerp(c, look.DiscColor, Edge(look.DiscAngle * Mathf.Deg2Rad - angle, pixel));
                        if (look.Number.Length == 0 || angle > 0.75f) continue;
                        c = Color.Lerp(c, look.Ink, Ink(p, center, up, look.DigitHeight, glyph, pixel));
                    }
                    if (look.Dots)
                        foreach (var d in dots)
                            c = Color.Lerp(c, look.DotColor, Edge(3.2f * Mathf.Deg2Rad - Mathf.Acos(Mathf.Clamp(Vector3.Dot(p, d), -1, 1)), pixel));
                    // Лёгкая неровность лака, чтобы шар не был пластиковым.
                    float grain = 1 + ((float)noise.NextDouble() - 0.5f) * 0.02f;
                    pixels[y * width + x] = new Color(c.r * grain, c.g * grain, c.b * grain, 1);
                }
            }
            return pixels;
        }

        private static Vector3 OnEquator(Vector3 east, Vector3 north, float u) =>
            Mathf.Cos(2 * Mathf.PI * u) * east + Mathf.Sin(2 * Mathf.PI * u) * north;

        // Покрытие цифр в точке p: 2×2 подвыборки по касательной плоскости — края без лесенки.
        private static float Ink(Vector3 p, Vector3 center, Vector3 up, float digitHeight, Func<float, float, float> glyph, float pixel)
        {
            // Смотрим на шар снаружи: «вправо» — Cross(up, вперёд), где вперёд = −center (Unity левая).
            var right = Vector3.Cross(up, -center).normalized;
            var top = Vector3.Cross(-center, right).normalized;
            if (Vector3.Dot(top, up) < 0) top = -top;
            float sum = 0;
            for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                {
                    var q = p + (right * (sx - 0.5f) + top * (sy - 0.5f)) * pixel * 0.5f;
                    float dot = Vector3.Dot(q, center);
                    if (dot <= 0) continue;
                    var t = q / dot - center;
                    sum += glyph(Vector3.Dot(t, right) / digitHeight, Vector3.Dot(t, top) / digitHeight);
                }
            return sum * 0.25f;
        }

        // Мягкий край: 0 снаружи, 1 внутри, переход в один пиксель.
        private static float Edge(float inside, float pixel) => Mathf.Clamp01(inside / pixel + 0.5f);
    }
}
