using System;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Звуки, синтезированные кодом: падение в лузу, подскок на сукне и интерфейс (удары кия и шаров, борт и фон —
    /// записи CC0). Всё — моно 44,1 кГц, значения −1..1.
    /// </summary>
    public static class SoundSynth
    {
        public const int Rate = 44100;

        // ---------- Удары ----------
        // Настоящие удары — короткие широкополосные импульсы (2–6 мс) почти без звона: основа — шум с быстрым спадом
        // через фильтр, тоны сильно задемпфированы (иначе звучит как стекло или колокольчик), плюс отзвук комнаты.

        /// <summary>Шар подскочил на сукне: мягкий низкий стук о сланец.</summary>
        public static float[] Thud(int seed)
        {
            var r = new Random(seed);
            var s = new float[(int)(0.22 * Rate)];
            Burst(s, r, 0, 0.005, 1.0, f => f.Lowpass(380));
            Mode(s, 0, 85 + 20 * r.NextDouble(), 0.5, 50);
            Room(s, 0.08);
            return Normalize(s, 0.8f);
        }

        /// <summary>
        /// Падение в лузу. Сетка (пирамида): глухой шлепок о кожу и шорох сетки. Чашка (пул): сухие удары о пластик
        /// с затухающими отскоками.
        /// </summary>
        public static float[] Pocket(bool net, int seed)
        {
            var r = new Random(seed);
            var s = new float[(int)((net ? 0.7 : 0.9) * Rate)];
            if (net)
            {
                Burst(s, r, 0, 0.012, 1.0, f => f.Lowpass(450));
                Mode(s, 0, 110, 0.35, 40);
                Burst(s, r, 0.002, 0.006, 0.35, f => f.Bandpass(1100, 0.8));
                var rustle = Noise(s.Length, r);
                Bandpass(rustle, 2600, 0.6);
                for (int i = 0; i < s.Length; i++)
                {
                    double t = i / (double)Rate;
                    double env = t < 0.04 ? t / 0.04 : Math.Exp(-(t - 0.04) * 6);
                    s[i] += rustle[i] * (float)(0.18 * env * (0.7 + 0.3 * Math.Sin(t * 70)));
                }
            }
            else
            {
                double at = 0, gap = 0.15, a = 1;
                for (int k = 0; k < 6 && at < 0.8; k++)
                {
                    Burst(s, r, at, 0.003, a, f => f.Bandpass(1700 + 300 * r.NextDouble(), 0.9));
                    Burst(s, r, at, 0.006, a * 0.6, f => f.Lowpass(500));
                    Mode(s, at, 380 + 60 * r.NextDouble(), a * 0.15, 130);
                    at += gap;
                    gap *= 0.62;
                    a *= 0.5;
                }
            }
            Room(s, 0.1);
            return Normalize(s, 0.85f);
        }

        // Импульс шума с экспоненциальным спадом за decay секунд через фильтр.
        private static void Burst(float[] s, Random r, double at, double decay, double a, Action<Biquad> filter)
        {
            var f = new Biquad();
            filter(f);
            int start = (int)(at * Rate), len = (int)(decay * 8 * Rate);
            for (int i = 0; i < len && start + i < s.Length; i++)
                s[start + i] += (float)(a * Math.Exp(-i / (decay * Rate)) * f.Run(r.NextDouble() * 2 - 1));
        }

        // Затухающий тон (мода корпуса); decay — 1/с, большое значение — без звона.
        private static void Mode(float[] s, double at, double f, double a, double decay)
        {
            int start = (int)(at * Rate);
            for (int i = 0; start + i < s.Length; i++)
            {
                double t = i / (double)Rate, e = Math.Exp(-decay * t);
                if (e < 1e-4) break;
                s[start + i] += (float)(a * e * Math.Sin(2 * Math.PI * f * t));
            }
        }

        // Отзвук комнаты: четыре гребёнчатых фильтра с затуханием высоких (Шрёдер), wet — доля.
        private static void Room(float[] s, double wet)
        {
            int[] delays = { 1031, 1277, 1559, 1867 };
            var dry = (float[])s.Clone();
            foreach (int d in delays)
            {
                var buffer = new double[d];
                double low = 0;
                for (int i = 0; i < s.Length; i++)
                {
                    double y = buffer[i % d];
                    low += 0.45 * (y - low);
                    buffer[i % d] = dry[i] + 0.55 * low;
                    s[i] += (float)(wet * y);
                }
            }
        }

        // ---------- Интерфейс ----------

        /// <summary>Наведение: тихий высокий тик.</summary>
        public static float[] UiHover() => Normalize(Tone(0.035, 2400, 160, 0.4), 0.5f);

        /// <summary>Нажатие: двойной мягкий щелчок с телом.</summary>
        public static float[] UiClick()
        {
            var s = Tone(0.09, 1250, 70, 0.6);
            var low = Tone(0.09, 520, 50, 0.5);
            for (int i = 0; i < s.Length; i++) s[i] += low[i];
            return Normalize(s, 0.6f);
        }

        /// <summary>Открытие панели: короткий «вжух» — шум с поднимающимся фильтром.</summary>
        public static float[] UiWhoosh(int seed)
        {
            var r = new Random(seed);
            int n = (int)(0.32 * Rate);
            var s = new float[n];
            var lp = new OnePole();
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)n;
                lp.Set(400 + 3600 * t);
                double env = Math.Sin(Math.PI * Math.Pow(t, 0.7));
                s[i] = (float)(lp.Run(r.NextDouble() * 2 - 1) * env);
            }
            return Normalize(s, 0.4f);
        }

        // ---------- Фон залов (петли) ----------

        // ---------- Детали ----------

        private static float[] Tone(double seconds, double f, double decay, double a)
        {
            var s = new float[(int)(seconds * Rate)];
            for (int i = 0; i < s.Length; i++)
            {
                double t = i / (double)Rate;
                s[i] = (float)(a * Math.Min(1, t / 0.001) * Math.Exp(-decay * t) * Math.Sin(2 * Math.PI * f * t));
            }
            return s;
        }

        private static float[] Noise(int n, Random r)
        {
            var s = new float[n];
            for (int i = 0; i < n; i++) s[i] = (float)(r.NextDouble() * 2 - 1);
            return s;
        }

        private static void Scale(float[] s, float k)
        {
            for (int i = 0; i < s.Length; i++) s[i] *= k;
        }

        private static void Lowpass(float[] s, double cutoff)
        {
            var f = new OnePole();
            f.Set(cutoff);
            for (int i = 0; i < s.Length; i++) s[i] = (float)f.Run(s[i]);
        }

        private static void Bandpass(float[] s, double f, double q)
        {
            var b = new Biquad();
            b.Bandpass(f, q);
            for (int i = 0; i < s.Length; i++) s[i] = (float)b.Run(s[i]);
        }

        /// <summary>Пик до peak.</summary>
        public static float[] Normalize(float[] s, float peak)
        {
            float max = 1e-6f;
            foreach (var x in s) max = Math.Max(max, Math.Abs(x));
            Scale(s, peak / max);
            return s;
        }

        private sealed class OnePole
        {
            private double a, y;
            public void Set(double cutoff) => a = 1 - Math.Exp(-2 * Math.PI * cutoff / Rate);
            public double Run(double x) => y += a * (x - y);
        }

        // Полосовой фильтр (RBJ, постоянный пик 0 дБ).
        private sealed class Biquad
        {
            private double b0, b1, b2, a1, a2, x1, x2, y1, y2;

            public void Lowpass(double f)
            {
                double w = 2 * Math.PI * f / Rate, alpha = Math.Sin(w) / (2 * 0.707), a0 = 1 + alpha, c = Math.Cos(w);
                b0 = (1 - c) / 2 / a0;
                b1 = (1 - c) / a0;
                b2 = (1 - c) / 2 / a0;
                a1 = -2 * c / a0;
                a2 = (1 - alpha) / a0;
            }

            public void Bandpass(double f, double q)
            {
                double w = 2 * Math.PI * f / Rate, alpha = Math.Sin(w) / (2 * q), a0 = 1 + alpha;
                b0 = alpha / a0;
                b1 = 0;
                b2 = -alpha / a0;
                a1 = -2 * Math.Cos(w) / a0;
                a2 = (1 - alpha) / a0;
            }

            public double Run(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1;
                x1 = x;
                y2 = y1;
                y1 = y;
                return y;
            }
        }
    }
}
