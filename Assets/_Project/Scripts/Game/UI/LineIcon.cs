using UnityEngine;
using UnityEngine.UIElements;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Линейная иконка интерфейса, нарисованная кодом в сетке 24×24 (как SVG-иконки): круглые концы, одна толщина,
    /// цвет — USS color элемента, так что наведение перекрашивает её переходом.
    /// </summary>
    [UxmlElement]
    public partial class LineIcon : VisualElement
    {
        private string glyph = "arrow";

        /// <summary>bot, practice, online, looks, settings, arrow, back, check.</summary>
        [UxmlAttribute]
        public string Glyph
        {
            get => glyph;
            set
            {
                glyph = value;
                MarkDirtyRepaint();
            }
        }

        public LineIcon()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size < 1) return;
            float k = size / 24f;
            var origin = new Vector2((contentRect.width - size) / 2, (contentRect.height - size) / 2);
            Vector2 P(float x, float y) => origin + new Vector2(x, y) * k;
            var p = context.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.lineWidth = 1.7f * k;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            void Line(params Vector2[] points)
            {
                p.BeginPath();
                p.MoveTo(points[0]);
                for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
                p.Stroke();
            }
            void Circle(float x, float y, float r)
            {
                p.BeginPath();
                p.Arc(P(x, y), r * k, Angle.Degrees(0), Angle.Degrees(360));
                p.ClosePath();
                p.Stroke();
            }

            void Dot(float x, float y, float r)
            {
                p.fillColor = resolvedStyle.color;
                p.BeginPath();
                p.Arc(P(x, y), r * k, Angle.Degrees(0), Angle.Degrees(360));
                p.ClosePath();
                p.Fill();
            }

            void RoundRect(float x, float y, float w, float h, float r)
            {
                p.BeginPath();
                p.MoveTo(P(x + r, y));
                p.ArcTo(P(x + w, y), P(x + w, y + h), r * k);
                p.ArcTo(P(x + w, y + h), P(x, y + h), r * k);
                p.ArcTo(P(x, y + h), P(x, y), r * k);
                p.ArcTo(P(x, y), P(x + w, y), r * k);
                p.ClosePath();
                p.Stroke();
            }

            switch (glyph)
            {
                case "bot":
                    // Голова робота: скруглённый квадрат, антенна, глаза и рот.
                    RoundRect(4, 7, 16, 13, 3.2f);
                    Line(P(12, 7), P(12, 4.2f));
                    Circle(12, 3.2f, 1);
                    Circle(9, 12.6f, 1.15f);
                    Circle(15, 12.6f, 1.15f);
                    Line(P(9.5f, 16.6f), P(14.5f, 16.6f));
                    Line(P(2, 11.5f), P(2, 15.5f));
                    Line(P(22, 11.5f), P(22, 15.5f));
                    break;
                case "practice":
                    // Биток и прицельный шар, между ними три точки прицела — с зазором, чтобы ничего не слипалось.
                    Circle(5.5f, 18.5f, 2.8f);
                    Circle(18.5f, 5.5f, 2.8f);
                    foreach (float t in new[] { 0.325f, 0.5f, 0.675f })
                        Dot(5.5f + 13 * t, 18.5f - 13 * t, 0.95f);
                    break;
                case "looks":
                    // Треугольник-рамка, внутри три шара точками с просветом до сторон.
                    Line(P(12, 3.6f), P(21.5f, 20), P(2.5f, 20), P(12, 3.6f));
                    Dot(12, 11.6f, 1.55f);
                    Dot(9.5f, 16, 1.55f);
                    Dot(14.5f, 16, 1.55f);
                    break;
                case "settings":
                    // Три ползунка: линия обрывается с просветом вокруг ручки.
                    foreach (var (y, knob) in new[] { (5.5f, 15.5f), (12f, 9f), (18.5f, 14f) })
                    {
                        if (knob - 5 > 2.5f) Line(P(2.5f, y), P(knob - 5, y));
                        if (knob + 5 < 21.5f) Line(P(knob + 5, y), P(21.5f, y));
                        Circle(knob, y, 1.9f);
                    }
                    break;
                case "online":
                    // Сигнал: точка и две дуги над ней, с просветом.
                    Dot(12, 19, 1.5f);
                    foreach (float r in new[] { 5.5f, 10f })
                    {
                        p.BeginPath();
                        p.Arc(P(12, 19.5f), r * k, Angle.Degrees(-140), Angle.Degrees(-40));
                        p.Stroke();
                    }
                    break;
                case "back":
                    Line(P(19, 12), P(5, 12));
                    Line(P(11, 6), P(5, 12), P(11, 18));
                    break;
                case "check":
                    Line(P(5, 12.5f), P(10, 17.5f), P(19.5f, 7));
                    break;
                default:
                    Line(P(5, 12), P(19, 12));
                    Line(P(13, 6), P(19, 12), P(13, 18));
                    break;
            }
        }
    }

    /// <summary>
    /// Живое пламя серии: залитый язык с градиентом и светлой сердцевиной, кончик колышется.
    /// Tier: 0 — погасло (серое, неподвижно), 1 — оранжевое, 2 — фиолетовое, 3 — раскалённое бело-голубое.
    /// </summary>
    [UxmlElement]
    public partial class Flame : VisualElement
    {
        private static readonly Color[][] Palette =
        {
            new[] { new Color(0.27f, 0.25f, 0.24f), new Color(0.4f, 0.37f, 0.35f), new Color(0.47f, 0.44f, 0.42f) },
            new[] { new Color(1f, 0.3f, 0.08f), new Color(1f, 0.66f, 0.22f), new Color(1f, 0.9f, 0.55f) },
            new[] { new Color(0.45f, 0.24f, 1f), new Color(0.8f, 0.55f, 1f), new Color(0.96f, 0.88f, 1f) },
            new[] { new Color(0.3f, 0.7f, 1f), new Color(0.82f, 0.95f, 1f), new Color(1f, 1f, 1f) },
        };

        private int tier;
        private IVisualElementScheduledItem flicker;

        [UxmlAttribute]
        public int Tier
        {
            get => tier;
            set
            {
                tier = Mathf.Clamp(value, 0, Palette.Length - 1);
                MarkDirtyRepaint();
            }
        }

        public Flame()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<AttachToPanelEvent>(_ => flicker = schedule.Execute(() => { if (tier > 0) MarkDirtyRepaint(); }).Every(33));
            RegisterCallback<DetachFromPanelEvent>(_ => flicker?.Pause());
        }

        private void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size < 1) return;
            float k = size / 24f;
            var origin = new Vector2((contentRect.width - size) / 2, (contentRect.height - size) / 2);
            float t = Time.realtimeSinceStartup;
            // Колыхание: верх сдвигается сильнее низа, две частоты — чтобы не выглядело маятником.
            float sway = tier == 0 ? 0 : Mathf.Sin(t * 6.3f) * 0.55f + Mathf.Sin(t * 13.7f) * 0.25f;
            float stretch = tier == 0 ? 0 : Mathf.Sin(t * 9.1f) * 0.35f;
            Vector2 P(float x, float y)
            {
                float up = Mathf.Clamp01((22.5f - y) / 19f);
                return origin + new Vector2(x + sway * up * up, y - stretch * up) * k;
            }
            var colors = Palette[tier];
            var p = context.painter2D;

            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(colors[0], 0), new GradientColorKey(colors[1], 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            p.fillGradient = FillGradient.MakeLinearGradient(gradient, origin + new Vector2(12, 22.5f) * k, origin + new Vector2(12, 4) * k, AddressMode.Clamp);
            p.BeginPath();
            p.MoveTo(P(12, 22.5f));
            p.BezierCurveTo(P(7.2f, 22.5f), P(4.5f, 19.4f), P(4.5f, 15.6f));
            p.BezierCurveTo(P(4.5f, 11.4f), P(8.2f, 9.2f), P(8.8f, 3.8f));
            p.BezierCurveTo(P(11.6f, 5.8f), P(13, 8.6f), P(12.9f, 11.4f));
            p.BezierCurveTo(P(14, 10.3f), P(14.8f, 9), P(15.1f, 7.4f));
            p.BezierCurveTo(P(17.9f, 9.6f), P(19.5f, 12.8f), P(19.5f, 15.8f));
            p.BezierCurveTo(P(19.5f, 19.6f), P(16.6f, 22.5f), P(12, 22.5f));
            p.ClosePath();
            p.Fill();

            // Сердцевина: светлая внизу, к кончику уходит в цвет пламени.
            var core = new Gradient();
            core.SetKeys(new[] { new GradientColorKey(colors[2], 0), new GradientColorKey(colors[1], 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            p.fillGradient = FillGradient.MakeLinearGradient(core, origin + new Vector2(12, 21.3f) * k, origin + new Vector2(12, 12.6f) * k, AddressMode.Clamp);
            p.BeginPath();
            p.MoveTo(P(12, 21.3f));
            p.BezierCurveTo(P(10.1f, 21.3f), P(8.9f, 20), P(8.9f, 18.4f));
            p.BezierCurveTo(P(8.9f, 16.3f), P(10.8f, 15), P(11.5f, 12.6f));
            p.BezierCurveTo(P(13.6f, 14.2f), P(15.1f, 16.2f), P(15.1f, 18.4f));
            p.BezierCurveTo(P(15.1f, 20.1f), P(13.8f, 21.3f), P(12, 21.3f));
            p.ClosePath();
            p.Fill();
        }
    }

    /// <summary>
    /// Кольцо прогресса вокруг аватара: тусклая дорожка и дуга доли побед от 12 часов по часовой. Цвет — USS color.
    /// </summary>
    [UxmlElement]
    public partial class Ring : VisualElement
    {
        private float value;

        [UxmlAttribute]
        public float Value
        {
            get => value;
            set
            {
                this.value = Mathf.Clamp01(value);
                MarkDirtyRepaint();
            }
        }

        [UxmlAttribute] public float Thickness { get; set; } = 3f;

        public Ring()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size < 1) return;
            var centre = contentRect.center;
            float r = size / 2 - Thickness / 2;
            var color = resolvedStyle.color;
            var p = context.painter2D;
            p.lineWidth = Thickness;
            p.lineCap = LineCap.Round;
            p.strokeColor = new Color(color.r, color.g, color.b, 0.16f);
            p.BeginPath();
            p.Arc(centre, r, Angle.Degrees(0), Angle.Degrees(360));
            p.Stroke();
            if (value <= 0.001f) return;
            p.strokeColor = color;
            p.BeginPath();
            p.Arc(centre, r, Angle.Degrees(-90), Angle.Degrees(-90 + 360 * Mathf.Min(value, 0.999f)));
            p.Stroke();
        }
    }

    /// <summary>
    /// Затемнение поверх зала: сверху и снизу темнее (логотип и карточки читаются), середина прозрачная — виден стол.
    /// </summary>
    [UxmlElement]
    public partial class Scrim : VisualElement
    {
        [UxmlAttribute] public float Top { get; set; } = 0.6f;
        [UxmlAttribute] public float Bottom { get; set; } = 0.88f;

        public Scrim()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w < 1 || h < 1) return;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(0.03f, 0.02f, 0.035f), 0), new GradientColorKey(new Color(0.03f, 0.02f, 0.035f), 1) },
                new[] { new GradientAlphaKey(Top, 0), new GradientAlphaKey(0.08f, 0.32f), new GradientAlphaKey(0.18f, 0.55f), new GradientAlphaKey(Bottom, 1) });
            var p = context.painter2D;
            p.fillGradient = FillGradient.MakeLinearGradient(gradient, Vector2.zero, new Vector2(0, h), AddressMode.Clamp);
            p.BeginPath();
            p.MoveTo(Vector2.zero);
            p.LineTo(new Vector2(w, 0));
            p.LineTo(new Vector2(w, h));
            p.LineTo(new Vector2(0, h));
            p.ClosePath();
            p.Fill();
        }
    }
}
