using System;
using System.Collections.Generic;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Процедурные текстуры залов: кирпич, бетон, цементная плитка, ночной город за окном, звёздный потолок арены,
    /// табло и светодиодные борта. Все бесшовные, где это нужно; текст — через функцию покрытия, как у шаров.
    /// </summary>
    public static class HallArt
    {
        /// <summary>
        /// Кирпичная кладка size×size на 1×1 м: 13 рядов, по 4 кирпича в ряду, перевязка в полкирпича. Кирпичи разного
        /// тона со сколами, шов утоплен. height — для карты нормалей.
        /// </summary>
        public static void Bricks(int size, Color[] tones, Color mortar, int seed, out Color32[] albedo, out float[] height)
        {
            var outAlbedo = new Color32[size * size];
            var outHeight = new float[size * size];
            const int rows = 13, perRow = 4;
            // Половина шва: 5 мм — шов 1 см, как у настоящей кладки.
            float rowH = size / (float)rows, brickW = size / (float)perRow, joint = size * 0.005f;
            System.Threading.Tasks.Parallel.For(0, size, y =>
            {
                int row = (int)(y / rowH);
                float inRowY = y - row * rowH;
                for (int x = 0; x < size; x++)
                {
                    float shifted = x + (row % 2) * brickW * 0.5f;
                    int col = (int)(shifted / brickW) % perRow;
                    float inBrickX = shifted - Mathf.Floor(shifted / brickW) * brickW;
                    float edge = Mathf.Min(Mathf.Min(inBrickX, brickW - inBrickX), Mathf.Min(inRowY, rowH - inRowY));
                    // Сколы: шум сдвигает край кирпича.
                    float chip = SurfaceArt.Fbm(x, y, size, 64, 3, seed + 3) * joint * 0.7f;
                    float face = Mathf.SmoothStep(0, 1, (edge - joint - chip) / (joint * 0.6f));
                    uint id = (uint)(row * 31 + col * 7 + seed * 101);
                    var tone = tones[(int)(Hash(id) * tones.Length) % tones.Length] * (0.9f + 0.2f * Hash(id + 17));
                    float grain = SurfaceArt.Fbm(x, y, size, 128, 3, seed + 11);
                    float spots = SurfaceArt.Fbm(x, y, size, 32, 2, seed + 23);
                    var brick = tone * (0.85f + 0.25f * grain) * (0.92f + 0.12f * spots);
                    var mortarColor = mortar * (0.85f + 0.3f * SurfaceArt.Fbm(x, y, size, 256, 2, seed + 5));
                    var c = Color.Lerp(mortarColor, brick, face);
                    c.a = 1;
                    outAlbedo[y * size + x] = c;
                    outHeight[y * size + x] = face * (0.8f + 0.2f * grain) - 0.15f * chip / joint;
                }
            });
            albedo = outAlbedo;
            height = outHeight;
        }

        /// <summary>Бетон: крупные пятна, мелкое зерно, поры и следы опалубки по горизонтали.</summary>
        public static void Concrete(int size, Color tone, int seed, out Color32[] albedo, out float[] height)
        {
            var outAlbedo = new Color32[size * size];
            var outHeight = new float[size * size];
            System.Threading.Tasks.Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float blotch = SurfaceArt.Fbm(x, y, size, 6, 4, seed);
                    float grain = SurfaceArt.Fbm(x, y, size, 256, 2, seed + 7);
                    float pore = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.8f, 0.92f, SurfaceArt.Fbm(x, y, size, 512, 1, seed + 13)));
                    float c = 0.8f + 0.3f * (blotch - 0.5f) * 2 * 0.5f + 0.08f * (grain - 0.5f) - 0.25f * pore;
                    var color = tone * c;
                    color.a = 1;
                    outAlbedo[y * size + x] = color;
                    outHeight[y * size + x] = 0.6f * grain - pore;
                }
            });
            albedo = outAlbedo;
            height = outHeight;
        }

        /// <summary>
        /// Цементная плитка с узором: size×size на 1×1 м, 4×4 плитки по 25 см. Узор — круги на стыках и ромб в центре,
        /// два тона и потёртости; швы тёмные.
        /// </summary>
        public static void Tiles(int size, Color light, Color dark, int seed, out Color32[] albedo, out float[] height)
        {
            var outAlbedo = new Color32[size * size];
            var outHeight = new float[size * size];
            float tile = size / 4f;
            System.Threading.Tasks.Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x % tile) / tile * 2 - 1, v = (y % tile) / tile * 2 - 1;
                    float au = Mathf.Abs(u), av = Mathf.Abs(v);
                    // Четверть круга в каждом углу плитки — на стыке четырёх плиток складывается круг.
                    float corner = Mathf.Sqrt((1 - au) * (1 - au) + (1 - av) * (1 - av));
                    float ring = Mathf.Abs(corner - 0.55f);
                    float diamond = au + av;
                    float pattern = 0;
                    if (corner < 0.42f) pattern = 1;
                    else if (ring < 0.05f) pattern = 0.6f;
                    if (Mathf.Abs(diamond - 0.62f) < 0.05f) pattern = 0.6f;
                    if (diamond < 0.3f) pattern = 1;
                    if (Mathf.Abs(au - av) < 0.03f && diamond > 0.62f && corner > 0.6f) pattern = 0.45f;
                    float wear = SurfaceArt.Fbm(x, y, size, 24, 4, seed);
                    float grain = SurfaceArt.Fbm(x, y, size, 256, 2, seed + 9);
                    var c = Color.Lerp(light, dark, pattern * (0.75f + 0.25f * wear));
                    c *= 0.9f + 0.15f * grain - 0.08f * Mathf.SmoothStep(0.55f, 0.8f, wear);
                    float grout = Mathf.Min(Mathf.Min(x % tile, tile - x % tile), Mathf.Min(y % tile, tile - y % tile));
                    float face = Mathf.SmoothStep(0, 1, (grout - 1.5f) / 2f);
                    c = Color.Lerp(dark * 0.5f, c, face);
                    c.a = 1;
                    outAlbedo[y * size + x] = c;
                    outHeight[y * size + x] = face * (0.9f + 0.1f * grain);
                }
            });
            albedo = outAlbedo;
            height = outHeight;
        }

        /// <summary>Ночной город за окном width×height: небо с заревом, силуэты домов, светящиеся окна, огни на крышах.</summary>
        public static Color32[] City(int width, int height, int seed)
        {
            var pixels = new Color32[width * height];
            var random = new System.Random(seed);
            // Три плана домов: дальний тусклый, средний, ближний с окнами крупнее.
            var layers = new[] { (count: 34, min: 0.25f, max: 0.55f, window: 3, lit: 0.18f, tone: 0.05f),
                (count: 22, min: 0.18f, max: 0.75f, window: 5, lit: 0.3f, tone: 0.03f),
                (count: 12, min: 0.1f, max: 0.62f, window: 8, lit: 0.42f, tone: 0.015f) };
            var sky = new Color[height];
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)height;
                sky[y] = Color.Lerp(new Color(0.42f, 0.2f, 0.16f), new Color(0.03f, 0.04f, 0.1f), Mathf.Pow(t, 0.6f));
            }
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = sky[y];
            foreach (var layer in layers)
            {
                for (int b = 0; b < layer.count; b++)
                {
                    int w = random.Next(width / 30, width / 9);
                    int x0 = random.Next(-w / 2, width - w / 2);
                    int top = (int)(height * (layer.min + (float)random.NextDouble() * (layer.max - layer.min)));
                    var wall = new Color(layer.tone, layer.tone, layer.tone * 1.3f);
                    for (int y = 0; y < top; y++)
                        for (int x = Math.Max(0, x0); x < Math.Min(width, x0 + w); x++)
                        {
                            int wx = (x - x0) % (layer.window * 2), wy = y % (layer.window * 3);
                            bool window = wx >= layer.window / 2 && wx < layer.window * 3 / 2 && wy >= layer.window && wy < layer.window * 2 + 1;
                            var c = wall;
                            if (window)
                            {
                                uint id = (uint)(((x - x0) / (layer.window * 2)) * 977 + (y / (layer.window * 3)) * 131 + b * 7919 + seed);
                                if (Hash(id) < layer.lit)
                                    c = Hash(id + 3) < 0.7f ? new Color(1f, 0.78f, 0.45f) * (0.6f + 0.6f * Hash(id + 5))
                                        : new Color(0.6f, 0.75f, 1f) * (0.5f + 0.5f * Hash(id + 9));
                            }
                            pixels[y * width + x] = c;
                        }
                    // Красный огонёк на крыше высоток.
                    if (top > height * 0.55f && x0 + w / 2 >= 0 && x0 + w / 2 < width)
                        for (int dy = 0; dy < 3; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int px = x0 + w / 2 + dx, py = Math.Min(height - 1, top + 2 + dy);
                                if (px >= 0 && px < width) pixels[py * width + px] = new Color(1f, 0.1f, 0.05f);
                            }
                }
            }
            return pixels;
        }

        /// <summary>Тёмный потолок арены с россыпью маленьких огней (эмиссия); альфа не нужна.</summary>
        public static Color32[] Stars(int size, int seed)
        {
            var pixels = new Color32[size * size];
            var random = new System.Random(seed);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(0.01f, 0.01f, 0.012f);
            int count = size * size / 900;
            for (int s = 0; s < count; s++)
            {
                int cx = random.Next(size), cy = random.Next(size);
                float r = 1.2f + (float)random.NextDouble() * 1.5f;
                float bright = 0.5f + (float)random.NextDouble() * 0.5f;
                var tone = Color.Lerp(new Color(1f, 0.92f, 0.8f), new Color(0.85f, 0.9f, 1f), (float)random.NextDouble()) * bright;
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float k = Mathf.Clamp01(1 - d / r);
                        if (k <= 0) continue;
                        int px = (cx + dx + size) % size, py = (cy + dy + size) % size;
                        var old = (Color)pixels[py * size + px];
                        pixels[py * size + px] = Color.Lerp(old, tone, k);
                    }
            }
            return pixels;
        }

        /// <summary>
        /// Табло арены width×height: слева стол сверху с шарами, справа два игрока со счётом. text(x, y, line) — покрытие
        /// строки line (0 — заголовок, 1, 2 — игроки, 3, 4 — счёт) в единицах высоты букв, центр в нуле.
        /// </summary>
        public static Color32[] Scoreboard(int width, int height, Func<int, float, float, float> text)
        {
            var pixels = new Color32[width * height];
            var navy = new Color(0.02f, 0.04f, 0.1f);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width, v = y / (float)height;
                    var c = Color.Lerp(navy, navy * 1.8f, v);
                    // Стол сверху: рама, сукно, шары.
                    if (u > 0.04f && u < 0.5f && v > 0.14f && v < 0.82f)
                    {
                        c = new Color(0.25f, 0.12f, 0.06f);
                        if (u > 0.065f && u < 0.475f && v > 0.19f && v < 0.77f) c = new Color(0.05f, 0.42f, 0.18f);
                    }
                    pixels[y * width + x] = c;
                }
            var random = new System.Random(5);
            for (int b = 0; b < 9; b++)
            {
                float bx = 0.1f + (float)random.NextDouble() * 0.34f, by = 0.24f + (float)random.NextDouble() * 0.48f;
                Disc(pixels, width, height, bx * width, by * height, height * 0.022f, b == 0 ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.95f, 0.93f, 0.86f));
            }
            // Полосы игроков и заголовок.
            Rect(pixels, width, height, 0.54f, 0.58f, 0.97f, 0.74f, new Color(0.75f, 0.06f, 0.08f));
            Rect(pixels, width, height, 0.54f, 0.32f, 0.97f, 0.48f, new Color(0.08f, 0.1f, 0.2f));
            Rect(pixels, width, height, 0.88f, 0.58f, 0.97f, 0.74f, new Color(0.95f, 0.95f, 0.95f));
            Rect(pixels, width, height, 0.88f, 0.32f, 0.97f, 0.48f, new Color(0.95f, 0.95f, 0.95f));
            Text(pixels, width, height, 0.755f, 0.88f, height * 0.07f, (x, y) => text(0, x, y), Color.white);
            Text(pixels, width, height, 0.71f, 0.66f, height * 0.07f, (x, y) => text(1, x, y), Color.white);
            Text(pixels, width, height, 0.71f, 0.40f, height * 0.07f, (x, y) => text(2, x, y), Color.white);
            Text(pixels, width, height, 0.925f, 0.66f, height * 0.09f, (x, y) => text(3, x, y), new Color(0.05f, 0.05f, 0.05f));
            Text(pixels, width, height, 0.925f, 0.40f, height * 0.09f, (x, y) => text(4, x, y), new Color(0.05f, 0.05f, 0.05f));
            return pixels;
        }

        /// <summary>Плашка светодиодного борта арены, м: борт собирают из целых плашек — надпись не режется на стыке.</summary>
        public const float BoardTile = 3.6f, BoardHeight = 0.75f;

        /// <summary>
        /// Борт арены: две плашки по BoardTile × BoardHeight, пиксели квадратные (буквы не сплющены). A — тёмно-синяя:
        /// эмблема-восьмёрка, «LOCAL BAR'S POOL», красная черта, золотой слоган. B — красная: «ПИРАМИДА · 8-BALL»,
        /// косые полосы по краям. Сетка светодиодов видна только вблизи. Тексты — покрытие в единицах высоты цифр.
        /// </summary>
        public static Color32[] Boards(int tile, Func<float, float, float> wordmark, Func<float, float, float> tagline,
            Func<float, float, float> games, Func<float, float, float> eight, out int height)
        {
            int h = height = Mathf.RoundToInt(tile * BoardHeight / BoardTile);
            int width = tile * 2;
            var pixels = new Color32[width * h];
            var red = new Color(0.86f, 0.07f, 0.1f);
            float cx = 0.105f * tile, cy = 0.5f * h, r = 0.36f * h;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < width; x++)
                {
                    float v = (y + 0.5f) / h;
                    int lx = x % tile;
                    float u = (lx + 0.5f) / tile;
                    Color c;
                    if (x < tile)
                    {
                        c = Color.Lerp(new Color(0.01f, 0.015f, 0.04f), new Color(0.03f, 0.05f, 0.12f), v);
                        // Косая красная полоса за эмблемой и тонкая — следом.
                        float slant = lx - y * 0.35f;
                        if (slant > 0.2f * tile && slant < 0.215f * tile || slant > 0.225f * tile && slant < 0.23f * tile) c = red;
                        // Эмблема: чёрный шар с бликом, белый обод, белый круг под номер.
                        var p = new Vector2(lx + 0.5f - cx, y + 0.5f - cy);
                        float d = p.magnitude;
                        if (d < r)
                        {
                            float gloss = Mathf.Clamp01(1 - (p - new Vector2(-0.35f, 0.35f) * r).magnitude / r);
                            c = Color.Lerp(new Color(0.02f, 0.02f, 0.025f), new Color(0.2f, 0.2f, 0.24f), gloss * gloss);
                            if ((p - new Vector2(-0.42f, 0.45f) * r).magnitude < 0.11f * r) c = Color.Lerp(c, Color.white, 0.6f);
                            if (d < 0.42f * r) c = new Color(0.96f, 0.96f, 0.94f);
                        }
                        float rim = Mathf.Abs(d - r);
                        if (rim < 0.035f * r + 0.5f) c = Color.Lerp(c, Color.white, Mathf.Clamp01(0.035f * r + 0.5f - rim));
                    }
                    else
                    {
                        c = Color.Lerp(new Color(0.42f, 0.02f, 0.04f), new Color(0.82f, 0.06f, 0.09f), v);
                        float stripe = Mathf.Repeat(lx + y * 0.6f, 48);
                        if ((u < 0.14f || u > 0.86f) && stripe < 20) c *= 0.62f;
                        if (v > 0.075f && v < 0.09f || v > 0.91f && v < 0.925f) c = new Color(0.95f, 0.93f, 0.9f);
                    }
                    pixels[y * width + x] = c;
                }
            const float span = 0.5f;   // доля ширины картинки на одну плашку
            Text(pixels, width, h, cx / width, 0.5f, 0.21f * h, eight, new Color(0.03f, 0.03f, 0.03f));
            Text(pixels, width, h, 0.62f * span, 0.6f, 0.23f * h, wordmark, Color.white);
            for (int y = (int)(0.385f * h); y < (int)(0.405f * h); y++)
                for (int x = (int)(0.36f * tile); x < (int)(0.88f * tile); x++)
                    pixels[y * width + x] = red;
            Text(pixels, width, h, 0.62f * span, 0.25f, 0.085f * h, tagline, new Color(0.96f, 0.76f, 0.3f));
            Text(pixels, width, h, 0.5f + 0.5f * span, 0.5f, 0.26f * h, games, Color.white);
            // Светодиоды: шаг 4 пикселя (около сантиметра), между ними чуть темнее — вблизи видна сетка.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < width; x++)
                    if ((x & 3) == 0 || (y & 3) == 0)
                    {
                        var c = pixels[y * width + x];
                        pixels[y * width + x] = new Color32((byte)(c.r * 0.82f), (byte)(c.g * 0.82f), (byte)(c.b * 0.82f), 255);
                    }
            return pixels;
        }

        // ---------- Неон: гнутые трубки одной толщины (не обводка шрифта) ----------

        // Трубка: ломаная в единицах высоты вывески (x вправо, y вверх), цвет, радиус. clip — круг (x, y, r), внутри
        // которого трубку не видно: шар 8 спереди закрывает 3 и 6.
        private sealed class Tube
        {
            public Vector2[] Points;
            public Color Color;
            public float Radius;
            public Vector3 Clip;
        }

        /// <summary>
        /// Вывеска бара по фото Дэна: «BILLIARD» дугой, жёлтый уголок-треугольник, шары 3, 6 и 8 (8 спереди).
        /// Фон чёрный — материал аддитивный, сквозь чёрное виден кирпич; едва заметна кромка прозрачной подложки.
        /// </summary>
        public static Color32[] NeonBilliard(int width, int height)
        {
            float aspect = width / (float)height, mid = aspect / 2;
            var tubes = new List<Tube>();
            Word(tubes, "BILLIARD", new Vector2(mid, 0.765f), 0.19f, 0.34f, 4.5f, new Color(1f, 0.36f, 0.12f), 0.0065f);
            // Уголок: две прямые от верхних концов вниз, низ скруглён.
            var left = new Vector2(mid - 0.62f, 0.69f);
            var right = new Vector2(mid + 0.62f, 0.69f);
            var bottom = new Vector2(mid, 0.04f);
            var v = new List<Vector2> { left };
            v.AddRange(Fillet(left, bottom, right, 0.07f));
            v.Add(right);
            tubes.Add(new Tube { Points = v.ToArray(), Color = new Color(1f, 0.86f, 0.16f), Radius = 0.0065f });
            var front = new Vector3(mid, 0.31f, 0.16f + 0.012f);
            Ball(tubes, new Vector2(mid - 0.19f, 0.53f), 0.165f, '3', new Color(0.25f, 1f, 0.3f), new Vector2(-0.12f, 0.12f), front);
            Ball(tubes, new Vector2(mid + 0.19f, 0.53f), 0.165f, '6', new Color(0.15f, 0.85f, 1f), new Vector2(0.12f, 0.1f), front);
            Ball(tubes, new Vector2(mid, 0.31f), 0.16f, '8', new Color(1f, 0.2f, 0.55f), new Vector2(0, 0.08f), Vector3.zero);
            // Подложка вырезана по форме: всё в 5 см от трубок плюс сам треугольник.
            return RenderNeon(width, height, tubes, 0.05f, p => (p.y >= left.y && p.y <= 0.86f && p.x >= left.x && p.x <= right.x) ||
                                                              InTriangle(p, left, right, bottom));
        }

        /// <summary>Неоновое слово одной трубкой на чёрном (вывеска лофта на чёрной подложке).</summary>
        public static Color32[] NeonWord(int width, int height, string word, Color color)
        {
            float aspect = width / (float)height;
            var tubes = new List<Tube>();
            Word(tubes, word, new Vector2(aspect / 2, 0.09f), 0.82f, 0.3f, 0, color, 0.016f);
            return RenderNeon(width, height, tubes, 0, null);
        }

        /// <summary>
        /// Логотип для интерфейса: неоновая вывеска на тёмной акриловой подложке со скруглёнными углами — читается поверх
        /// любого зала. Сверху «LOCAL BAR'S» розовым, крупно «POOL» оранжевым, снизу кий с битком. Трубки толще, чем
        /// в зале, ореол шире. Альфа — подложка или свечение, цвет без домножения на альфу.
        /// </summary>
        public static Color32[] NeonLogo(int height, out int width)
        {
            const float smallCap = 0.15f, bigCap = 0.34f, gap = 0.32f, margin = 0.17f;
            float small = Caps("LOCAL BAR'S", gap) * smallCap, big = Caps("POOL", gap) * bigCap;
            float w = Mathf.Max(small, big) + 2 * margin;
            width = Mathf.CeilToInt(w * height);
            float mid = w / 2;
            var tubes = new List<Tube>();
            Word(tubes, "LOCAL BAR'S", new Vector2(mid, 0.70f), smallCap, gap, 0, new Color(1f, 0.28f, 0.62f), 0.0105f);
            Word(tubes, "POOL", new Vector2(mid, 0.27f), bigCap, gap, 0, new Color(1f, 0.56f, 0.2f), 0.019f);
            // Кий под надписью: древко от битка вправо на ширину «POOL».
            float left = mid - big / 2, right = mid + big / 2;
            tubes.Add(new Tube { Points = new[] { new Vector2(left + 0.085f, 0.17f), new Vector2(right, 0.17f) }, Color = new Color(1f, 0.82f, 0.45f), Radius = 0.0075f });
            tubes.Add(new Tube { Points = Arc(new Vector2(left + 0.035f, 0.17f), 0.026f, 0, 360, 40).ToArray(), Color = new Color(0.95f, 0.95f, 1f), Radius = 0.0065f });
            var light = Glow(width, height, tubes, 0.03f, null);

            var pixels = new Color32[width * height];
            float pixel = 1f / height;
            var plate = new Color(0.035f, 0.025f, 0.042f);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var p = new Vector2((x + 0.5f) * pixel, (y + 0.5f) * pixel);
                    // Подложка: скруглённый прямоугольник с мягким краем и светлой кромкой акрила.
                    float d = RoundRect(p, new Vector2(0.05f, 0.05f), new Vector2(w - 0.05f, 0.95f), 0.07f);
                    float inside = Mathf.Clamp01(0.5f - d / pixel);
                    float edge = Mathf.Clamp01(1 - Mathf.Abs(d + 0.004f) / (1.5f * pixel)) * 0.14f;
                    float a0 = inside * 0.88f;
                    var c = light[y * width + x];
                    var premultiplied = plate * a0 + new Color(1f, 0.9f, 0.95f) * edge + new Color(c.r, c.g, c.b);
                    float a = Mathf.Clamp01(Mathf.Max(a0 + edge, Mathf.Max(c.r, Mathf.Max(c.g, c.b))));
                    pixels[y * width + x] = a <= 0 ? new Color32(0, 0, 0, 0)
                        : (Color32)new Color(Mathf.Clamp01(premultiplied.r / a), Mathf.Clamp01(premultiplied.g / a), Mathf.Clamp01(premultiplied.b / a), a);
                }
            return pixels;
        }

        /// <summary>
        /// Иконка игры: тёмная скруглённая плитка, неоновое кольцо (сверху розовое, снизу оранжевое), внутри чёрная восьмёрка
        /// с бликом и отсветом кольца. Крупные простые формы — читается и в 16 px.
        /// </summary>
        public static Color32[] NeonIcon(int size)
        {
            var pixels = new Color32[size * size];
            float pixel = 1f / size;
            var centre = new Vector2(0.5f, 0.5f);
            const float ringR = 0.355f, tubeR = 0.03f, halo = 0.035f, ballR = 0.255f, spotR = 0.118f;
            var pink = new Color(1f, 0.28f, 0.62f);
            var orange = new Color(1f, 0.56f, 0.2f);
            var spot = centre + new Vector2(-0.025f, 0.035f);
            var light = new Vector3(-0.45f, 0.55f, 0.7f).normalized;
            // Цифра 8 неонового шрифта, отцентрованная в белом круге.
            var eight = new List<Vector2[]>();
            foreach (var stroke in Strokes('8', out float advance))
            {
                var points = new Vector2[stroke.Count];
                for (int k = 0; k < points.Length; k++) points[k] = spot + (stroke[k] - new Vector2(advance / 2, 0.5f)) * 0.135f;
                eight.Add(points);
            }

            System.Threading.Tasks.Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) * pixel, (y + 0.5f) * pixel);
                    // Плитка: вертикальный градиент, светлая кромка.
                    float tile = RoundRect(p, new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f), 0.2f);
                    float tileA = Mathf.Clamp01(0.5f - tile / pixel);
                    var c = Color.Lerp(new Color(0.035f, 0.028f, 0.045f), new Color(0.1f, 0.065f, 0.12f), p.y);
                    c += Color.white * (Mathf.Clamp01(1 - Mathf.Abs(tile + 0.006f) / (2 * pixel)) * 0.08f);

                    // Кольцо: цвет по высоте, стекло с раскалённой сердцевиной и ореолом.
                    var rel = p - centre;
                    float dist = rel.magnitude;
                    var neon = Color.Lerp(orange, pink, Mathf.Clamp01(0.5f + rel.y / (2 * ringR)));
                    float d = Mathf.Abs(dist - ringR);
                    float cover = Mathf.Clamp01((tubeR - d) / pixel + 0.5f);
                    float core = Mathf.Clamp01(1 - d / (tubeR * 0.75f));
                    var ring = neon * (cover * 0.95f + 0.55f * Mathf.Exp(-d / halo)) + Color.white * (0.45f * core * core);

                    // Шар: чёрный лак, рассеянный свет, блик и розово-оранжевый отсвет кольца по краю.
                    float ballA = Mathf.Clamp01((ballR - dist) / pixel + 0.5f);
                    if (ballA > 0)
                    {
                        var n2 = rel / ballR;
                        float z = Mathf.Sqrt(Mathf.Max(0, 1 - n2.sqrMagnitude));
                        var normal = new Vector3(n2.x, n2.y, z);
                        float diffuse = Mathf.Max(0, Vector3.Dot(normal, light));
                        var reflect = 2 * normal.z * normal - Vector3.forward;
                        float specular = Mathf.Pow(Mathf.Max(0, Vector3.Dot(reflect, light)), 60);
                        var ball = new Color(0.03f, 0.03f, 0.04f) + new Color(0.1f, 0.1f, 0.12f) * diffuse
                                   + neon * (Mathf.Pow(1 - z, 3) * 0.75f) + Color.white * (specular * 0.9f);
                        // Белый круг под номер и сама цифра.
                        float s = (p - spot).magnitude;
                        float spotA = Mathf.Clamp01((spotR - s) / pixel + 0.5f);
                        if (spotA > 0)
                        {
                            var paper = new Color(0.95f, 0.93f, 0.9f) * (0.78f + 0.22f * diffuse) + Color.white * (specular * 0.6f);
                            float stroke = float.MaxValue;
                            foreach (var points in eight)
                                for (int k = 0; k + 1 < points.Length; k++) stroke = Mathf.Min(stroke, Segment(p, points[k], points[k + 1]));
                            float ink = Mathf.Clamp01((0.0155f - stroke) / pixel + 0.5f);
                            paper = Color.Lerp(paper, new Color(0.05f, 0.05f, 0.06f), ink);
                            ball = Color.Lerp(ball, paper, spotA);
                        }
                        c = Color.Lerp(c, ball, ballA);
                    }

                    // Свет кольца поверх; иконка обрезана по плитке — снаружи прозрачно.
                    c += ring;
                    pixels[y * size + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), tileA);
                }
            });
            return pixels;
        }

        private static float Caps(string text, float gap)
        {
            float caps = -gap;
            foreach (char ch in text)
            {
                Strokes(ch, out float advance);
                caps += advance + gap;
            }
            return caps;
        }

        // Знаковое расстояние до скруглённого прямоугольника (меньше нуля — внутри).
        private static float RoundRect(Vector2 p, Vector2 min, Vector2 max, float radius)
        {
            var centre = (min + max) / 2;
            var half = (max - min) / 2 - Vector2.one * radius;
            var q = new Vector2(Mathf.Abs(p.x - centre.x) - half.x, Mathf.Abs(p.y - centre.y) - half.y);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - radius;
        }

        private static Color32[] RenderNeon(int width, int height, List<Tube> tubes, float backer, Func<Vector2, bool> fill)
        {
            var nearest = new float[width * height];
            var light = Glow(width, height, tubes, 0.014f, nearest);
            float pixel = 1f / height;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var c = light[y * width + x];
                    if (backer > 0 && Edge(x, y)) c += new Color(1f, 0.95f, 0.9f) * 0.05f;
                    c.a = 1;
                    pixels[y * width + x] = c;
                }
            return pixels;

            bool Inside(int x, int y)
            {
                x = Mathf.Clamp(x, 0, width - 1);
                y = Mathf.Clamp(y, 0, height - 1);
                return nearest[y * width + x] < backer || fill(new Vector2((x + 0.5f) * pixel, (y + 0.5f) * pixel));
            }
            bool Edge(int x, int y)
            {
                bool inside = Inside(x, y);
                return inside != Inside(x + 2, y) || inside != Inside(x - 2, y) || inside != Inside(x, y + 2) || inside != Inside(x, y - 2);
            }
        }

        // Свет трубок в единицах высоты картинки: ореол шириной halo. nearest (если задан) — расстояние до ближайшей трубки.
        private static Color[] Glow(int width, int height, List<Tube> tubes, float halo, float[] nearest)
        {
            var light = new Color[width * height];
            if (nearest != null)
                for (int i = 0; i < nearest.Length; i++) nearest[i] = float.MaxValue;
            float pixel = 1f / height, reach = Mathf.Max(0.09f, halo * 6.5f);
            foreach (var tube in tubes)
            {
                var min = tube.Points[0];
                var max = min;
                foreach (var p in tube.Points)
                {
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
                int x0 = Mathf.Max(0, (int)((min.x - reach) * height)), x1 = Mathf.Min(width - 1, (int)((max.x + reach) * height));
                int y0 = Mathf.Max(0, (int)((min.y - reach) * height)), y1 = Mathf.Min(height - 1, (int)((max.y + reach) * height));
                System.Threading.Tasks.Parallel.For(y0, y1 + 1, y =>
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2((x + 0.5f) * pixel, (y + 0.5f) * pixel);
                        float d = float.MaxValue;
                        for (int k = 0; k + 1 < tube.Points.Length; k++) d = Mathf.Min(d, Segment(p, tube.Points[k], tube.Points[k + 1]));
                        int i = y * width + x;
                        if (nearest != null) nearest[i] = Mathf.Min(nearest[i], d);
                        if (tube.Clip.z > 0 && (p - (Vector2)tube.Clip).sqrMagnitude < tube.Clip.z * tube.Clip.z) continue;
                        // Стекло: край — чистый цвет, сердцевина раскалена добела; вокруг узкий ореол (широкий даст bloom).
                        float cover = Mathf.Clamp01((tube.Radius - d) / pixel + 0.5f);
                        float core = Mathf.Clamp01(1 - d / (tube.Radius * 0.75f));
                        light[i] += tube.Color * (cover * 0.9f + 0.4f * Mathf.Exp(-d / halo)) + Color.white * (0.3f * core * core);
                    }
                });
            }
            return light;
        }

        // Слово по дуге радиуса bend (0 — прямо): baseline — середина базовой линии, cap — высота букв, gap — промежуток в cap.
        private static void Word(List<Tube> tubes, string word, Vector2 baseline, float cap, float gap, float bend, Color color, float radius)
        {
            float total = -gap;
            foreach (char ch in word)
            {
                Strokes(ch, out float advance);
                total += advance + gap;
            }
            float pen = -total / 2;
            foreach (char ch in word)
            {
                var strokes = Strokes(ch, out float advance);
                foreach (var stroke in strokes)
                {
                    var points = new Vector2[stroke.Count];
                    for (int k = 0; k < points.Length; k++)
                    {
                        float s = (pen + stroke[k].x) * cap, up = stroke[k].y * cap;
                        if (bend <= 0) points[k] = baseline + new Vector2(s, up);
                        else
                        {
                            float a = s / bend;
                            points[k] = baseline - new Vector2(0, bend) + (bend + up) * new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                        }
                    }
                    tubes.Add(new Tube { Points = points, Color = color, Radius = radius });
                }
                pen += advance + gap;
            }
        }

        // Шар: кольцо, белёсый круг под номер (смещён к блику), цифра. behind — круг шара спереди (x, y, r), 0 — шар впереди.
        private static void Ball(List<Tube> tubes, Vector2 centre, float r, char digit, Color color, Vector2 spot, Vector3 behind)
        {
            tubes.Add(new Tube { Points = Arc(centre, r, 0, 360, 72).ToArray(), Color = color, Radius = 0.006f, Clip = behind });
            var inner = centre + spot * r;
            tubes.Add(new Tube { Points = Arc(inner, r * 0.48f, 0, 360, 48).ToArray(), Color = Color.Lerp(color, Color.white, 0.6f), Radius = 0.005f, Clip = behind });
            float size = r * 0.52f;
            foreach (var stroke in Strokes(digit, out float advance))
            {
                var points = new Vector2[stroke.Count];
                for (int k = 0; k < points.Length; k++) points[k] = inner + (stroke[k] - new Vector2(advance / 2, 0.5f)) * size;
                tubes.Add(new Tube { Points = points, Color = Color.Lerp(color, Color.white, 0.3f), Radius = 0.0045f, Clip = behind });
            }
        }

        // Монолинейный шрифт неона: высота буквы 1, начало слева на базовой линии. advance — ширина буквы.
        private static List<List<Vector2>> Strokes(char ch, out float advance)
        {
            var s = new List<List<Vector2>>();
            List<Vector2> Line(params Vector2[] points) => new List<Vector2>(points);
            List<Vector2> Bowl(float top, float bottom, float straight)
            {
                float r = (top - bottom) / 2;
                var bowl = Line(new Vector2(0, top), new Vector2(straight, top));
                bowl.AddRange(Arc(new Vector2(straight, bottom + r), r, 90, -90, 24));
                bowl.Add(new Vector2(0, bottom));
                return bowl;
            }
            switch (ch)
            {
                case 'B':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0, 1)));
                    s.Add(Bowl(1, 0.52f, 0.3f));
                    s.Add(Bowl(0.52f, 0, 0.33f));
                    advance = 0.59f;
                    break;
                case 'I':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0, 1)));
                    advance = 0;
                    break;
                case 'L':
                    s.Add(Line(new Vector2(0, 1), new Vector2(0, 0), new Vector2(0.48f, 0)));
                    advance = 0.48f;
                    break;
                case 'A':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0.31f, 1), new Vector2(0.62f, 0)));
                    s.Add(Line(new Vector2(0.12f, 0.38f), new Vector2(0.5f, 0.38f)));
                    advance = 0.62f;
                    break;
                case 'R':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0, 1)));
                    s.Add(Bowl(1, 0.5f, 0.3f));
                    s.Add(Line(new Vector2(0.26f, 0.5f), new Vector2(0.56f, 0)));
                    advance = 0.56f;
                    break;
                case 'D':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0, 1)));
                    s.Add(Bowl(1, 0, 0.18f));
                    advance = 0.68f;
                    break;
                case 'O':
                    var o = new List<Vector2>();
                    for (int k = 0; k <= 64; k++)
                    {
                        float a = 2 * Mathf.PI * k / 64;
                        o.Add(new Vector2(0.42f + 0.42f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a)));
                    }
                    s.Add(o);
                    advance = 0.84f;
                    break;
                case 'F':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0, 1), new Vector2(0.5f, 1)));
                    s.Add(Line(new Vector2(0, 0.55f), new Vector2(0.42f, 0.55f)));
                    advance = 0.5f;
                    break;
                case ' ':
                    advance = 0.3f;
                    break;
                case '\'':
                    s.Add(Line(new Vector2(0, 1), new Vector2(0, 0.72f)));
                    advance = 0;
                    break;
                case 'C':
                    var c = new List<Vector2>();
                    for (int k = 0; k <= 48; k++)
                    {
                        float a = Mathf.Lerp(50, 310, k / 48f) * Mathf.Deg2Rad;
                        c.Add(new Vector2(0.42f + 0.42f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a)));
                    }
                    s.Add(c);
                    advance = 0.78f;
                    break;
                case 'S':
                    var upper = Arc(new Vector2(0.27f, 0.75f), 0.25f, 25, 270, 24);
                    upper.AddRange(Arc(new Vector2(0.27f, 0.25f), 0.25f, 90, -155, 24));
                    s.Add(upper);
                    advance = 0.54f;
                    break;
                case 'P':
                    s.Add(Line(new Vector2(0, 0), new Vector2(0, 1)));
                    s.Add(Bowl(1, 0.46f, 0.3f));
                    advance = 0.57f;
                    break;
                case 'T':
                    s.Add(Line(new Vector2(0, 1), new Vector2(0.6f, 1)));
                    s.Add(Line(new Vector2(0.3f, 1), new Vector2(0.3f, 0)));
                    advance = 0.6f;
                    break;
                case '3':
                    s.Add(Arc(new Vector2(0.25f, 0.75f), 0.25f, 160, -90, 24));
                    s.Add(Arc(new Vector2(0.25f, 0.25f), 0.25f, 90, -160, 24));
                    advance = 0.5f;
                    break;
                case '6':
                    s.Add(Arc(new Vector2(0.27f, 0.27f), 0.27f, 0, 360, 40));
                    s.Add(Arc(new Vector2(0.75f, 0.27f), 0.75f, 105, 180, 20));
                    advance = 0.54f;
                    break;
                case '8':
                    s.Add(Arc(new Vector2(0.26f, 0.74f), 0.23f, 0, 360, 36));
                    s.Add(Arc(new Vector2(0.26f, 0.26f), 0.26f, 0, 360, 40));
                    advance = 0.52f;
                    break;
                default:
                    throw new ArgumentException($"Нет неоновой буквы «{ch}»");
            }
            return s;
        }

        // Дуга от from до to градусов (против часовой — если to > from).
        private static List<Vector2> Arc(Vector2 centre, float r, float from, float to, int steps)
        {
            var points = new List<Vector2>(steps + 1);
            for (int k = 0; k <= steps; k++)
            {
                float a = Mathf.Lerp(from, to, k / (float)steps) * Mathf.Deg2Rad;
                points.Add(centre + r * new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
            }
            return points;
        }

        // Скругление угла a–corner–b радиусом r: точки дуги от касания с a–corner до касания с corner–b.
        private static List<Vector2> Fillet(Vector2 a, Vector2 corner, Vector2 b, float r)
        {
            var ua = (a - corner).normalized;
            var ub = (b - corner).normalized;
            float half = Mathf.Acos(Vector2.Dot(ua, ub)) / 2;
            var centre = corner + (ua + ub).normalized * (r / Mathf.Sin(half));
            var ta = corner + ua * (r / Mathf.Tan(half)) - centre;
            var tb = corner + ub * (r / Mathf.Tan(half)) - centre;
            float from = Mathf.Atan2(ta.y, ta.x) * Mathf.Rad2Deg;
            return Arc(centre, r, from, from + Mathf.DeltaAngle(from, Mathf.Atan2(tb.y, tb.x) * Mathf.Rad2Deg), 16);
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-12f ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Side(Vector2 u, Vector2 v) => (v.x - u.x) * (p.y - u.y) - (v.y - u.y) * (p.x - u.x);
            float s1 = Side(a, b), s2 = Side(b, c), s3 = Side(c, a);
            return (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
        }

        // ---------- Пиво на полках бара: этикетки по фото Дэна (свои сорта) ----------

        /// <summary>Сорт: надписи, бумага и краска, рисунок, стекло (индекс в bottles зала: 0 — коричневое) и пробка.</summary>
        public sealed class Beer
        {
            public string Brand, Top, Style;
            public int Font;              // 0 — рукописный, 1 — с засечками, 2 — плакатный (3 — мелкий без засечек)
            public Color Paper, Ink, Accent;
            public int Motif;             // 0 — линии, 1 — волны снизу, 2 — рамка и лента, 3 — штрихи и плашка, 4 — звезда
            public int Glass, Cap;        // пробка: 0 — серебро, 1 — золото, 2 — чёрная
        }

        public static readonly Beer[] Beers =
        {
            new Beer { Brand = "Brava", Top = "CRAFT BEER", Style = "BLONDE ALE", Font = 0, Paper = new Color(0.93f, 0.92f, 0.88f),
                Ink = new Color(0.72f, 0.1f, 0.1f), Accent = new Color(0.45f, 0.45f, 0.45f), Motif = 0, Cap = 0 },
            new Beer { Brand = "Brava", Top = "CRAFT BEER", Style = "INDIA PALE ALE", Font = 0, Paper = new Color(0.6f, 0.6f, 0.58f),
                Ink = new Color(0.72f, 0.1f, 0.1f), Accent = new Color(0.9f, 0.9f, 0.88f), Motif = 0, Cap = 1 },
            new Beer { Brand = "Brava", Top = "CRAFT BEER", Style = "AMBER ALE", Font = 0, Paper = new Color(0.7f, 0.13f, 0.11f),
                Ink = new Color(0.97f, 0.95f, 0.92f), Accent = new Color(0.97f, 0.9f, 0.85f), Motif = 0, Cap = 2 },
            new Beer { Brand = "OLD OAK", Top = "IMPERIAL STOUT", Style = "BARREL AGED", Font = 1, Paper = new Color(0.94f, 0.93f, 0.9f),
                Ink = new Color(0.07f, 0.07f, 0.08f), Accent = new Color(0.14f, 0.3f, 0.62f), Motif = 2, Cap = 2 },
            new Beer { Brand = "Campo", Top = "RURAL BEER", Style = "LAGER", Font = 0, Paper = new Color(0.11f, 0.21f, 0.17f),
                Ink = new Color(0.97f, 0.97f, 0.95f), Accent = new Color(0.36f, 0.62f, 0.46f), Motif = 1, Glass = 1, Cap = 2 },
            new Beer { Brand = "PILS", Top = "HOPPY", Style = "PILSNER", Font = 2, Paper = new Color(0.86f, 0.86f, 0.84f),
                Ink = new Color(0.06f, 0.06f, 0.06f), Accent = new Color(0.32f, 0.32f, 0.34f), Motif = 3, Cap = 0 },
            new Beer { Brand = "NORTH", Top = "NORDIC BREWERY", Style = "DARK LAGER", Font = 1, Paper = new Color(0.07f, 0.11f, 0.24f),
                Ink = new Color(0.86f, 0.7f, 0.32f), Accent = new Color(0.86f, 0.7f, 0.32f), Motif = 4, Cap = 1 },
            new Beer { Brand = "Hopfen", Top = "WHEAT BEER", Style = "WEISSBIER", Font = 0, Paper = new Color(0.9f, 0.56f, 0.14f),
                Ink = new Color(0.24f, 0.1f, 0.04f), Accent = new Color(0.98f, 0.95f, 0.88f), Motif = 0, Cap = 1 },
        };

        // Этикетки на бутылке (м): корпус и горлышко — кольца над дном; доли ячейки атласа по высоте.
        public const float BodyLabelBottom = 0.03f, BodyLabelHeight = 0.085f, BodyLabelRadius = 0.0316f;
        public const float NeckLabelBottom = 0.183f, NeckLabelHeight = 0.024f, NeckLabelRadius = 0.0134f;
        public const float BodyV = 0.7f, NeckV0 = 0.76f, NeckV1 = 0.98f;
        public const int LabelColumns = 4, LabelRows = 2;

        /// <summary>
        /// Атлас этикеток: ячейка cell×cell на сорт (4×2). Внизу ячейки — этикетка корпуса во всю окружность (перед — в
        /// середине по u), вверху — кольцо на горлышке с эмблемой. Рисуем в метрах на бутылке — без растяжения.
        /// text(шрифт, строка) — покрытие строки в единицах высоты цифр, центр в нуле.
        /// </summary>
        public static Color32[] Labels(int cell, Func<int, string, Func<float, float, float>> text)
        {
            int width = cell * LabelColumns, height = cell * LabelRows;
            var pixels = new Color32[width * height];
            float bodyRound = 2 * Mathf.PI * BodyLabelRadius, neckRound = 2 * Mathf.PI * NeckLabelRadius;
            for (int d = 0; d < Beers.Length; d++)
            {
                var beer = Beers[d];
                var brand = text(beer.Font, beer.Brand);
                var top = text(3, beer.Top);
                var style = text(3, beer.Style);
                var initial = text(beer.Font, beer.Brand.Substring(0, 1));
                int ox = d % LabelColumns * cell, oy = d / LabelColumns * cell;
                for (int y = 0; y < cell; y++)
                {
                    float v = (y + 0.5f) / cell;
                    for (int x = 0; x < cell; x++)
                    {
                        float u = (x + 0.5f) / cell;
                        float paper = SurfaceArt.Fbm(ox + x, oy + y, width, 96, 3, 40 + d);
                        Color c;
                        if (v < BodyV)
                            c = BodyLabel(beer, (u - 0.5f) * bodyRound, (v / BodyV - 0.5f) * BodyLabelHeight, paper, brand, top, style);
                        else if (v > NeckV0 && v < NeckV1)
                            c = NeckLabel(beer, (u - 0.5f) * neckRound, ((v - NeckV0) / (NeckV1 - NeckV0) - 0.5f) * NeckLabelHeight, initial);
                        else c = beer.Paper;
                        c.a = 1;
                        pixels[(oy + y) * width + ox + x] = c;
                    }
                }
            }
            return pixels;
        }

        // Этикетка корпуса: mx — по окружности от переда (м), my — от середины по высоте (м).
        private static Color BodyLabel(Beer beer, float mx, float my, float paper, Func<float, float, float> brand,
            Func<float, float, float> top, Func<float, float, float> style)
        {
            const float half = BodyLabelHeight / 2;
            var c = beer.Paper * (0.95f + 0.08f * paper);
            var brandInk = beer.Ink;
            var styleInk = beer.Ink;
            switch (beer.Motif)
            {
                case 0:
                    if (Mathf.Abs(Mathf.Abs(my) - (half - 0.006f)) < 0.0004f) c = beer.Accent;
                    break;
                case 1:
                    float wave = -0.026f + 0.0035f * Mathf.Sin(mx * 70);
                    if (my < wave) c = beer.Accent * (0.9f + 0.1f * paper);
                    if (my < -0.033f + 0.003f * Mathf.Sin(mx * 52 + 1.3f)) c = beer.Accent * 0.6f;
                    if (Mathf.Abs(my - wave - 0.0016f) < 0.0005f) c = Color.Lerp(beer.Paper, Color.white, 0.6f);
                    break;
                case 2:
                    foreach (float inset in new[] { 0.004f, 0.0065f })
                    {
                        float fx = 0.045f - inset + 0.004f, fy = half - inset;
                        bool onX = Mathf.Abs(Mathf.Abs(mx) - fx) < 0.0004f && Mathf.Abs(my) < fy;
                        bool onY = Mathf.Abs(Mathf.Abs(my) - fy) < 0.0004f && Mathf.Abs(mx) < fx;
                        if (onX || onY) c = beer.Ink;
                    }
                    if (my > -0.0185f && my < -0.0095f && Mathf.Abs(mx) < 0.032f - 0.4f * Mathf.Abs(my + 0.014f)) c = beer.Accent;
                    styleInk = beer.Paper;
                    break;
                case 3:
                    if (mx < 0.012f && Mathf.Repeat((mx * 0.8f + my) * 55 + paper * 3, 1) < 0.42f)
                        c = Color.Lerp(c, beer.Accent, 0.55f + 0.3f * paper);
                    if (my > -0.002f && my < 0.016f && Mathf.Abs(mx) < 0.03f)
                    {
                        c = beer.Ink;
                        brandInk = beer.Paper;
                    }
                    break;
                case 4:
                    foreach (float line in new[] { half - 0.004f, half - 0.0062f })
                        if (Mathf.Abs(Mathf.Abs(my) - line) < 0.0004f) c = beer.Accent;
                    if (Star(new Vector2(mx, my - 0.0205f), 0.0032f)) c = beer.Accent;
                    break;
            }
            // Сзади: штрихкод и строки мелкого текста.
            if (mx > 0.071f && mx < 0.091f && my > -0.031f && my < -0.011f)
            {
                c = Color.white;
                int bar = (int)((mx - 0.073f) / 0.0005f);
                if (mx > 0.073f && mx < 0.089f && my > -0.028f && Hash((uint)bar * 7919u + 13) > 0.45f) c = new Color(0.08f, 0.08f, 0.08f);
            }
            else if (mx < -0.064f && mx > -0.093f && Mathf.Abs(my) < 0.026f)
            {
                int row = Mathf.FloorToInt(my / 0.0036f);
                float inRow = my / 0.0036f - row;
                int word = Mathf.FloorToInt((mx + 0.1f) / 0.004f);
                if (inRow > 0.35f && inRow < 0.75f && Hash((uint)(row * 131 + word * 17 + beer.Brand.Length * 7)) > 0.25f)
                    c = Color.Lerp(c, beer.Ink, 0.6f);
            }
            float brandSize = beer.Font == 0 ? 0.013f : beer.Font == 1 ? 0.0088f : 0.0105f;
            float brandY = beer.Motif == 3 ? 0.007f : 0.006f;
            c = Ink(c, top, mx, my - (beer.Motif == 4 ? 0.029f : 0.027f), 0.0036f, beer.Motif == 3 ? beer.Ink : beer.Ink * 0.85f + beer.Paper * 0.15f);
            c = Ink(c, brand, mx, my - brandY, brandSize, brandInk);
            c = Ink(c, style, mx, my + 0.014f, 0.0045f, styleInk);
            // Край этикетки чуть темнее — видно, что это бумага на стекле.
            if (half - Mathf.Abs(my) < 0.0008f) c *= 0.8f;
            return c;
        }

        private static Color NeckLabel(Beer beer, float mx, float my, Func<float, float, float> initial)
        {
            const float half = NeckLabelHeight / 2;
            var c = beer.Paper;
            if (Mathf.Abs(Mathf.Abs(my) - (half - 0.002f)) < 0.0004f) c = beer.Accent;
            float r = new Vector2(mx, my).magnitude;
            if (Mathf.Abs(r - 0.0078f) < 0.00045f) c = beer.Ink;
            c = Ink(c, initial, mx, my, 0.0075f, beer.Ink);
            if (half - Mathf.Abs(my) < 0.0006f) c *= 0.8f;
            return c;
        }

        // Надпись по центру спереди: покрытие считаем только рядом со строкой.
        private static Color Ink(Color c, Func<float, float, float> text, float mx, float my, float size, Color ink)
        {
            if (Mathf.Abs(my) > size * 1.4f || Mathf.Abs(mx) > 0.055f) return c;
            float k = text(mx / size, my / size);
            return k > 0 ? Color.Lerp(c, ink, k) : c;
        }

        // Пятиконечная звезда радиуса r с центром в нуле.
        private static bool Star(Vector2 p, float r)
        {
            float d = p.magnitude;
            if (d > r) return false;
            float a = Mathf.Repeat(Mathf.Atan2(p.x, p.y), 2 * Mathf.PI / 5) - Mathf.PI / 5;
            // Между вершиной (r) и впадиной (0.4 r) — прямая; угол от луча до ±36°.
            float edge = Mathf.Lerp(r, 0.4f * r, Mathf.Abs(a) / (Mathf.PI / 5));
            return d < edge;
        }

        /// <summary>Палитра толпы: цвета одежды (0–11) и тона кожи (12–15), по пикселю на цвет.</summary>
        public static Color32[] CrowdPalette()
        {
            var colors = new[]
            {
                new Color(0.08f, 0.08f, 0.09f), new Color(0.15f, 0.15f, 0.17f), new Color(0.55f, 0.55f, 0.58f), new Color(0.85f, 0.85f, 0.85f),
                new Color(0.1f, 0.15f, 0.35f), new Color(0.45f, 0.08f, 0.08f), new Color(0.2f, 0.3f, 0.2f), new Color(0.5f, 0.38f, 0.25f),
                new Color(0.12f, 0.2f, 0.45f), new Color(0.6f, 0.45f, 0.1f), new Color(0.3f, 0.1f, 0.3f), new Color(0.05f, 0.05f, 0.05f),
                new Color(0.92f, 0.72f, 0.6f), new Color(0.78f, 0.56f, 0.42f), new Color(0.55f, 0.37f, 0.26f), new Color(0.32f, 0.21f, 0.15f),
            };
            var pixels = new Color32[colors.Length];
            for (int i = 0; i < colors.Length; i++) pixels[i] = colors[i];
            return pixels;
        }

        private static void Rect(Color32[] pixels, int width, int height, float u0, float v0, float u1, float v1, Color color)
        {
            for (int y = (int)(v0 * height); y < (int)(v1 * height); y++)
                for (int x = (int)(u0 * width); x < (int)(u1 * width); x++)
                    pixels[y * width + x] = color;
        }

        private static void Disc(Color32[] pixels, int width, int height, float cx, float cy, float r, Color color)
        {
            for (int y = (int)(cy - r - 1); y <= (int)(cy + r + 1); y++)
                for (int x = (int)(cx - r - 1); x <= (int)(cx + r + 1); x++)
                {
                    if (x < 0 || y < 0 || x >= width || y >= height) continue;
                    float k = Mathf.Clamp01(r - Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) + 0.5f);
                    pixels[y * width + x] = Color.Lerp(pixels[y * width + x], color, k);
                }
        }

        // Текст: центр (u, v) в долях, высота букв letter пикселей; покрытие text в единицах высоты букв.
        private static void Text(Color32[] pixels, int width, int height, float u, float v, float letter, Func<float, float, float> text, Color color)
        {
            float cx = u * width, cy = v * height;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float k = text((x - cx) / letter, (y - cy) / letter);
                    if (k > 0) pixels[y * width + x] = Color.Lerp(pixels[y * width + x], color, k);
                }
        }

        private static float Hash(uint h)
        {
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            h *= 3266489917u;
            h ^= h >> 16;
            return h / (float)uint.MaxValue;
        }
    }
}
