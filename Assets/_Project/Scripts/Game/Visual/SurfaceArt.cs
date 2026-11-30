using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Бесшовные процедурные текстуры: сукно (ворс и диагональный рубчик твила) и дерево (волокна вдоль доски).
    /// Альбедо светлое, цвет задаёт материал — так один набор текстур годится для всех скинов.
    /// </summary>
    public static class SurfaceArt
    {
        /// <summary>Сукно: альбедо и высоты size×size.</summary>
        public static void Cloth(int size, out Color32[] albedo, out float[] height)
        {
            albedo = new Color32[size * size];
            height = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fuzz = Fbm(x, y, size, 64, 4, 11);
                    float speck = Fbm(x, y, size, 256, 2, 23);
                    // Твил: рубчик под 45°, период 6 пикселей; поверх — мелкий ворс.
                    float twill = 0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * (x + y) / 6f);
                    height[y * size + x] = 0.55f * twill + 0.45f * speck;
                    float shade = 0.9f + 0.07f * (fuzz - 0.5f) * 2 + 0.03f * (speck - 0.5f);
                    byte v = (byte)(Mathf.Clamp01(shade) * 255);
                    albedo[y * size + x] = new Color32(v, v, v, 255);
                }
        }

        /// <summary>Порода и отделка дерева для развёртки.</summary>
        public sealed class WoodLook
        {
            public Color Light, Dark;
            /// <summary>Контраст годичных колец (0 — ровный тон).</summary>
            public float Figure = 0.55f;
            /// <summary>Заметность пор-штрихов.</summary>
            public float Pores = 0.2f;
            /// <summary>Шаг годичных колец, м.</summary>
            public float Spacing = 0.005f;
            /// <summary>Глубина плоскости распила от сердцевины бревна, м (мин–макс): меньше — круче и чаще «арки».</summary>
            public Vector2 Depth = new Vector2(0.012f, 0.045f);
            public int Seed = 1;
        }

        /// <summary>Сколько метров покрывает текстура дерева вдоль волокна и поперёк; поперёк она разбита на доски.</summary>
        public const float WoodLength = 2.4f, WoodWidth = 1.2f, WoodBoard = 0.3f;

        /// <summary>
        /// Дерево продольного распила: текстура width×height покрывает WoodLength×WoodWidth м и поперёк режется на доски
        /// по WoodBoard. У каждой доски своё «бревно»: годичные кольца — это расстояние от его сердцевины до плоскости
        /// распила, поэтому посередине доски кольца сходятся в плавные «арки», а к краям идут прямыми волокнами.
        /// Внутри кольца древесина плавно темнеет к поздней и резко светлеет на новом кольце. Сверху — тонкие продольные
        /// штрихи, поры и слабая неоднородность тона. Бесшовно по обеим осям. height — карта высот (поры).
        /// </summary>
        public static void Wood(int width, int height, WoodLook look, out Color32[] albedo, out float[] heights)
        {
            int boards = Mathf.RoundToInt(WoodWidth / WoodBoard);
            var random = new System.Random(look.Seed);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            var centre = new float[boards];
            var depth = new float[boards];
            var depthAmp = new float[boards];
            var depthCycles = new int[boards];
            var depthPhase = new float[boards];
            var sway = new float[boards];
            var swayCycles = new int[boards];
            var swayPhase = new float[boards];
            var tint = new float[boards];
            var spacing = new float[boards];
            for (int b = 0; b < boards; b++)
            {
                // Сердцевина — над той частью доски, что ложится на верх борта (TableMeshes.Grain: от 2 до ~11 см).
                centre[b] = Range(0.035f, 0.095f);
                depth[b] = Range(look.Depth.x, look.Depth.y);
                depthAmp[b] = Range(0.005f, 0.014f);
                depthCycles[b] = random.Next(2, 5);
                depthPhase[b] = Range(0, 1);
                sway[b] = Range(0.004f, 0.016f);
                swayCycles[b] = random.Next(1, 4);
                swayPhase[b] = Range(0, 1);
                tint[b] = Range(0.94f, 1.05f);
                spacing[b] = look.Spacing * Range(0.85f, 1.2f);
            }
            int seed = look.Seed * 101;
            var outAlbedo = new Color32[width * height];
            var outHeights = new float[width * height];
            System.Threading.Tasks.Parallel.For(0, height, y =>
            {
                float ny = (y + 0.5f) / height;
                float v = ny * WoodWidth;
                int b = Mathf.Min((int)(v / WoodBoard), boards - 1);
                float w = v - b * WoodBoard;
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) / width;
                    float d = depth[b] + depthAmp[b] * Mathf.Sin(2 * Mathf.PI * (depthCycles[b] * nx + depthPhase[b]));
                    float c = centre[b] + sway[b] * Mathf.Sin(2 * Mathf.PI * (swayCycles[b] * nx + swayPhase[b]));
                    // Волокна гуляют: поперечный сдвиг в пару миллиметров, медленный вдоль доски.
                    float warp = (Fbm2(nx, ny, 12, 24, 3, seed + b) - 0.5f) * 0.004f;
                    float across = w - c + warp;
                    float radius = Mathf.Sqrt(across * across + d * d);
                    float ring = Mathf.Repeat(radius / spacing[b] + (Fbm2(nx, ny, 4, 30, 2, seed + 7) - 0.5f) * 0.6f, 1);
                    float late = Mathf.Pow(ring, 3) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.94f, 1, ring)));
                    float fibre = Fbm2(nx, ny, 16, 900, 2, seed + 11);
                    float tone = Fbm2(nx, ny, 2, 4, 2, seed + 21);
                    // Поры — короткие штрихи вдоль волокна (≈3,5 × 0,6 мм).
                    float pore = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.82f, 0.95f, Fbm2(nx, ny, 700, 2000, 1, seed + 13)))
                                 * (1 - 0.6f * late);
                    float t = Mathf.Clamp01(look.Figure * late + 0.22f * (fibre - 0.5f) + 0.3f * (tone - 0.5f) + 0.12f);
                    var color = Color.Lerp(look.Light, look.Dark, t) * (tint[b] * (1 - look.Pores * pore));
                    color.a = 1;
                    outAlbedo[y * width + x] = color;
                    outHeights[y * width + x] = 1 - 0.85f * pore - 0.15f * late;
                }
            });
            albedo = outAlbedo;
            heights = outHeights;
        }

        /// <summary>
        /// Сетка лузы: шнуры по двум диагоналям, ромб на тайл, утолщения-узлы на пересечениях. Альфа — покрытие шнуром
        /// (материал с отсечением по альфе), цвет светлый — оттенок задаёт материал.
        /// </summary>
        public static Color32[] Net(int size)
        {
            var pixels = new Color32[size * size];
            float half = size / 2f, cord = size * 0.035f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Расстояние до ближайшей диагонали каждого семейства (период — весь тайл).
                    float a = Mathf.Abs(Mathf.Repeat(x + y + 0.5f, size) - half);
                    float b = Mathf.Abs(Mathf.Repeat(x - y + 0.5f, size) - half);
                    float da = Mathf.Abs(a - half) / 1.414f, db = Mathf.Abs(b - half) / 1.414f;
                    float knot = Mathf.Max(0, 1 - Mathf.Sqrt(da * da + db * db) / (cord * 2.2f));
                    float width = cord * (1 + 0.6f * knot);
                    float cover = Mathf.Clamp01(width - Mathf.Min(da, db) + 0.5f);
                    float twist = 0.8f + 0.2f * Mathf.Sin((da < db ? x - y : x + y) * 0.9f);
                    byte v = (byte)(255 * Mathf.Clamp01(twist * (0.85f + 0.15f * knot)));
                    pixels[y * size + x] = new Color32(v, v, v, (byte)(cover * 255));
                }
            return pixels;
        }

        /// <summary>Карта нормалей (формат Unity: XYZ в RGB) из бесшовной карты высот.</summary>
        public static Color32[] Normals(float[] height, int size, float strength) => Normals(height, size, size, strength);

        /// <summary>Карта нормалей прямоугольной бесшовной карты высот width×rows.</summary>
        public static Color32[] Normals(float[] height, int width, int rows, float strength)
        {
            var normals = new Color32[width * rows];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < width; x++)
                {
                    float dx = height[y * width + (x + 1) % width] - height[y * width + (x + width - 1) % width];
                    float dy = height[((y + 1) % rows) * width + x] - height[((y + rows - 1) % rows) * width + x];
                    var n = new Vector3(-dx * strength, -dy * strength, 1).normalized;
                    normals[y * width + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1);
                }
            return normals;
        }

        // Бесшовный фрактальный шум: period — сколько клеток на всю текстуру size.
        internal static float Fbm(float x, float y, float size, int period, int octaves, int seed)
        {
            float sum = 0, amplitude = 0.5f, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += amplitude * Value(x / size * period, y / size * period, period, seed + o * 17);
                norm += amplitude;
                amplitude *= 0.5f;
                period *= 2;
            }
            return sum / norm;
        }

        // Бесшовный шум с разными периодами по осям: px клеток по X и py по Y на всю текстуру; nx, ny — доли текстуры 0..1.
        private static float Fbm2(float nx, float ny, int px, int py, int octaves, int seed)
        {
            float sum = 0, amplitude = 0.5f, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += amplitude * Value2(nx * px, ny * py, px, py, seed + o * 17);
                norm += amplitude;
                amplitude *= 0.5f;
                px *= 2;
                py *= 2;
            }
            return sum / norm;
        }

        private static float Value2(float x, float y, int px, int py, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            float a = Hash2(x0, y0, px, py, seed), b = Hash2(x0 + 1, y0, px, py, seed);
            float c = Hash2(x0, y0 + 1, px, py, seed), d = Hash2(x0 + 1, y0 + 1, px, py, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Hash2(int x, int y, int px, int py, int seed)
        {
            x = ((x % px) + px) % px;
            y = ((y % py) + py) % py;
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        private static float Value(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            float a = Hash(x0, y0, period, seed), b = Hash(x0 + 1, y0, period, seed);
            float c = Hash(x0, y0 + 1, period, seed), d = Hash(x0 + 1, y0 + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Hash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }
}
