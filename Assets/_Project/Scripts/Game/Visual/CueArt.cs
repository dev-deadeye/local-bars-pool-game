using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Кий: общий точёный профиль и развёртка под рисунок конкретного кия. Отсчёт s — метры от наклейки к турняку.
    /// Участки: наклейка, феррула, шафт, кольцо свинчивания, «пики» (форарм), обмотка, втулка, резиновый турняк.
    /// Развёртка: u — по кругу, v = s / длина кия. Вторая карта — металличность (R) и гладкость (A) для URP Lit.
    /// </summary>
    public static class CueArt
    {
        public const float Tip = 0.011f, Ferrule = 0.036f, Joint = 0.735f, Forearm = 0.760f, WrapStart = 1.081f, WrapEnd = 1.330f,
            Bumper = 1.425f;
        private const float PointsTop = 0.80f, PointsBase = 1.075f;

        public enum WrapKind { None, Leather, Linen }

        public sealed class Design
        {
            public Color Shaft = new Color(0.86f, 0.70f, 0.47f);
            public float ShaftGloss = 0.72f;
            public Color Joint = new Color(0.08f, 0.07f, 0.06f);
            public bool JointMetal;
            public Color Forearm = new Color(0.86f, 0.70f, 0.47f);
            public Color Point = new Color(0.04f, 0.04f, 0.045f);
            public int Points = 4;
            public Color[] Veneers = new Color[0];
            public bool Diamonds;
            public Color Diamond = new Color(0.92f, 0.88f, 0.78f), DiamondCore = new Color(0.03f, 0.03f, 0.03f);
            public WrapKind Wrap;
            public Color WrapColor = new Color(0.04f, 0.04f, 0.04f), WrapColor2 = new Color(0.85f, 0.85f, 0.85f);
            public Color Butt = new Color(0.04f, 0.04f, 0.045f);
            public Color Sleeve = new Color(0.04f, 0.04f, 0.045f);
            public bool SleeveDiamonds;
            public Color Ring = new Color(0.85f, 0.85f, 0.87f);
            public bool RingMetal = true;
            public float ButtGloss = 0.85f;
        }

        /// <summary>Радиус по длине (s, r), м: не толще модели кия у физики (CueClearance), чтобы кий не влезал в борт.</summary>
        public static List<Vector2> Profile()
        {
            var design = new[]
            {
                new Vector2(0, 0), new Vector2(0.0008f, 0.0042f), new Vector2(0.0025f, 0.0058f), new Vector2(0.005f, 0.0063f),
                new Vector2(Tip, 0.0063f), new Vector2(Tip, 0.0065f), new Vector2(Ferrule, 0.0065f), new Vector2(0.30f, 0.0066f),
                new Vector2(0.50f, 0.0079f), new Vector2(Joint, 0.0104f), new Vector2(Joint, 0.0106f), new Vector2(Forearm, 0.0106f),
                new Vector2(Forearm, 0.0108f), new Vector2(PointsBase, 0.0126f), new Vector2(WrapEnd, 0.0136f),
                new Vector2(Bumper, 0.0147f), new Vector2(Bumper, 0.0145f), new Vector2(1.442f, 0.0144f), new Vector2(1.449f, 0.0128f),
                new Vector2((float)CueClearance.CueLength, 0.0105f), new Vector2((float)CueClearance.CueLength, 0),
            };
            var profile = new List<Vector2>();
            foreach (var p in design)
            {
                float limit = (float)(CueClearance.TipRadius + (CueClearance.ButtRadius - CueClearance.TipRadius) * p.x / CueClearance.CueLength);
                profile.Add(new Vector2(p.x, Mathf.Min(p.y, limit)));
            }
            return profile;
        }

        /// <summary>Развёртка кия width×height (u по кругу, v вдоль): альбедо и металличность/гладкость.</summary>
        public static void Paint(int width, int height, Design d, out Color32[] albedo, out Color32[] metalGloss)
        {
            albedo = new Color32[width * height];
            metalGloss = new Color32[width * height];
            float length = (float)CueClearance.CueLength;
            float pixelAngle = 2 * Mathf.PI / width;
            for (int y = 0; y < height; y++)
            {
                float s = (y + 0.5f) / height * length;
                for (int x = 0; x < width; x++)
                {
                    float angle = (x + 0.5f) / width * 2 * Mathf.PI;
                    var (c, metal, gloss) = Sample(d, s, angle, x, y, width, pixelAngle);
                    albedo[y * width + x] = c;
                    metalGloss[y * width + x] = new Color(metal, 0, 0, gloss);
                }
            }
        }

        private static (Color, float, float) Sample(Design d, float s, float angle, int x, int y, int width, float pixelAngle)
        {
            float grain = Grain(x, y, width);
            if (s < Tip) return (Color.Lerp(new Color(0.16f, 0.33f, 0.68f), new Color(0.32f, 0.50f, 0.82f), Noise(x * 7, y * 7, 3)), 0, 0.12f);
            if (s < Ferrule) return (new Color(0.94f, 0.92f, 0.86f), 0, 0.7f);
            if (s < Joint) return (Wood(d.Shaft, grain), 0, d.ShaftGloss);
            if (s < Forearm)
            {
                bool edge = s < Joint + 0.0015f || s > Forearm - 0.0015f;
                if (edge) return (new Color(0.03f, 0.03f, 0.03f), 0, 0.8f);
                return (d.Joint, d.JointMetal ? 1 : 0, d.JointMetal ? 0.85f : 0.8f);
            }
            if (s < PointsBase)
            {
                // Пики растут от обмотки к шафту; вокруг — полоски шпона.
                int n = d.Points;
                float sector = 2 * Mathf.PI / n;
                float local = Mathf.Repeat(angle + sector / 2, sector) - sector / 2;
                float distance = Mathf.Abs(local);
                float half = s > PointsTop ? sector / 2 * 0.92f * (s - PointsTop) / (PointsBase - PointsTop) : -1;
                if (distance < half) return (Wood(d.Point, grain), 0, d.ButtGloss);
                for (int v = 0; v < d.Veneers.Length; v++)
                    if (half > -0.5f && distance < half + (v + 1) * 1.6f * pixelAngle) return (d.Veneers[v], 0, d.ButtGloss);
                if (d.Diamonds)
                {
                    float between = Mathf.Abs(Mathf.Repeat(angle, sector) - sector / 2);
                    float shape = between * 0.0118f / 0.0055f + Mathf.Abs(s - 0.985f) / 0.026f;
                    if (shape < 0.5f) return (d.DiamondCore, 0, d.ButtGloss);
                    if (shape < 1) return (d.Diamond, 0, d.ButtGloss);
                }
                return (Wood(d.Forearm, grain), 0, d.ButtGloss);
            }
            if (s < WrapStart) return Ring(d, s - PointsBase, WrapStart - PointsBase);
            if (s < WrapEnd)
            {
                switch (d.Wrap)
                {
                    case WrapKind.Leather:
                        float pebble = Cells(x, y, 4, width / 4);
                        return (Color.Lerp(d.WrapColor * 0.75f, d.WrapColor * 1.35f + new Color(0.02f, 0.02f, 0.02f), pebble), 0, 0.35f + 0.2f * pebble);
                    case WrapKind.Linen:
                        float weave = Noise((x + y) / 2, (x - y + 4096) / 2, 11);
                        return (Color.Lerp(d.WrapColor, d.WrapColor2, weave > 0.55f ? 1 : weave < 0.4f ? 0 : 0.5f), 0, 0.2f);
                    default:
                        float groove = Mathf.Repeat(s - WrapStart, 0.08f);
                        if (groove < 0.0012f) return (d.Butt * 0.4f, 0, 0.5f);
                        return (Wood(d.Butt, grain), 0, d.ButtGloss);
                }
            }
            if (s < WrapEnd + 0.006f) return Ring(d, s - WrapEnd, 0.006f);
            if (s < Bumper)
            {
                if (d.SleeveDiamonds)
                {
                    float sector = 2 * Mathf.PI / d.Points;
                    float between = Mathf.Abs(Mathf.Repeat(angle, sector) - sector / 2);
                    float shape = between * 0.0142f / 0.0065f + Mathf.Abs(s - 1.38f) / 0.024f;
                    if (shape < 0.5f) return (d.DiamondCore, 0, d.ButtGloss);
                    if (shape < 1) return (d.Diamond, 0, d.ButtGloss);
                }
                return (Wood(d.Sleeve, grain), 0, d.ButtGloss);
            }
            if (s < Bumper + 0.004f) return Ring(d, 0, 1);
            return (new Color(0.025f, 0.025f, 0.025f), 0, 0.25f);
        }

        // Кольца на стыках: светлое (металл или кость) по краям, тёмная полоска посередине.
        private static (Color, float, float) Ring(Design d, float at, float width)
        {
            float t = at / width;
            if (t > 0.35f && t < 0.65f) return (new Color(0.03f, 0.03f, 0.03f), 0, 0.8f);
            return (d.Ring, d.RingMetal ? 1 : 0, d.RingMetal ? 0.88f : 0.75f);
        }

        // Волокна вдоль кия: светлые и тёмные полосы, слегка гуляющие по кругу.
        private static Color Wood(Color baseColor, float grain) => baseColor * (0.86f + 0.24f * grain);

        private static float Grain(int x, int y, int width)
        {
            float wobble = Smooth(x / 8f, y / 200f, width / 8, 5) * 4;
            return Smooth(x * 1.5f + wobble, y / 120f, width * 3 / 2, 7) * 0.7f + Smooth(x * 3f, y / 40f, width * 3, 13) * 0.3f;
        }

        // Гладкий шум, по x замкнутый с периодом period (шва на кие нет).
        private static float Smooth(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int xa = ((x0 % period) + period) % period, xb = (xa + 1) % period;
            return Mathf.Lerp(Mathf.Lerp(Noise(xa, y0, seed), Noise(xb, y0, seed), fx),
                Mathf.Lerp(Noise(xa, y0 + 1, seed), Noise(xb, y0 + 1, seed), fx), fy);
        }

        // Ячеистый шум: «пупырышки» кожи.
        private static float Cells(int x, int y, int cell, int columns)
        {
            int cx = x / cell, cy = y / cell;
            float best = float.MaxValue;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int wrapped = ((cx + dx) % columns + columns) % columns;
                    float px = (cx + dx + Noise(wrapped, cy + dy, 17)) * cell, py = (cy + dy + Noise(wrapped, cy + dy, 19)) * cell;
                    best = Mathf.Min(best, (px - x) * (px - x) + (py - y) * (py - y));
                }
            return Mathf.Clamp01(Mathf.Sqrt(best) / cell);
        }

        private static float Noise(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }
}
