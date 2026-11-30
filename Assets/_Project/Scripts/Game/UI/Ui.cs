using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Кирпичики экранов на UI Toolkit: подписи, кнопки, чипсы, тумблер, ползунок, выбор стрелками, строка настройки.
    /// Вид — в Panels.uss (классы), здесь только сборка и поведение.
    /// </summary>
    public static class Ui
    {
        public static VisualElement El(string classes, VisualElement parent = null)
        {
            var element = new VisualElement();
            Classes(element, classes);
            parent?.Add(element);
            return element;
        }

        public static Label Text(string text, string classes, VisualElement parent = null)
        {
            var label = new Label(text);
            Classes(label, classes);
            parent?.Add(label);
            return label;
        }

        public static Button Button(string text, string classes, Action click, VisualElement parent = null)
        {
            var button = new Button(click) { text = text };
            Classes(button, classes);
            parent?.Add(button);
            return button;
        }

        public static LineIcon Icon(string glyph, string classes = null, VisualElement parent = null)
        {
            var icon = new LineIcon { Glyph = glyph };
            Classes(icon, classes);
            parent?.Add(icon);
            return icon;
        }

        /// <summary>Круглая кнопка с иконкой (назад, стрелки выбора).</summary>
        public static Button Round(string glyph, Action click, VisualElement parent = null)
        {
            var button = Button("", "round-button", click, parent);
            Icon(glyph, null, button);
            return button;
        }

        private static void Classes(VisualElement element, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (var c in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) element.AddToClassList(c);
        }

        /// <summary>Заголовок раздела капсом.</summary>
        public static Label Section(string title, VisualElement parent) => Text(title.ToUpperInvariant(), "section-title strong", parent);

        /// <summary>Чипсы: один выбранный из списка; pick получает индекс.</summary>
        public static VisualElement Chips(IList<string> labels, int selected, Action<int> pick, VisualElement parent = null, bool compact = false)
        {
            var box = El(compact ? "chips chips-compact" : "chips", parent);
            var buttons = new List<Button>();
            for (int i = 0; i < labels.Count; i++)
            {
                int index = i;
                var chip = Button(labels[i], "chip", null, box);
                chip.EnableInClassList("chip--on", i == selected);
                chip.clicked += () =>
                {
                    foreach (var b in buttons) b.RemoveFromClassList("chip--on");
                    chip.AddToClassList("chip--on");
                    pick(index);
                };
                buttons.Add(chip);
            }
            return box;
        }

        /// <summary>Тумблер вкл/выкл.</summary>
        public static VisualElement Switch(bool value, Action<bool> changed)
        {
            var track = El("switch");
            El("switch-knob", track);
            track.EnableInClassList("switch--on", value);
            track.RegisterCallback<ClickEvent>(_ =>
            {
                bool on = !track.ClassListContains("switch--on");
                track.EnableInClassList("switch--on", on);
                changed(on);
            });
            return track;
        }

        /// <summary>Ползунок min..max с подписью значения справа.</summary>
        public static VisualElement Slider(float value, float min, float max, Func<float, string> format, Action<float> changed)
        {
            var box = El("slider");
            var track = El("slider-track", box);
            El("slider-rail", track);
            var fill = El("slider-fill", track);
            var knob = El("slider-knob", track);
            var label = Text(format(value), "slider-value", box);
            void Show(float v)
            {
                float t = Mathf.InverseLerp(min, max, v);
                fill.style.width = Length.Percent(t * 100);
                knob.style.left = Length.Percent(t * 100);
                label.text = format(v);
            }
            void Set(float x)
            {
                float width = track.resolvedStyle.width;
                if (width <= 0) return;
                float v = Mathf.Lerp(min, max, Mathf.Clamp01(x / width));
                Show(v);
                changed(v);
            }
            Show(value);
            track.RegisterCallback<PointerDownEvent>(e =>
            {
                track.CapturePointer(e.pointerId);
                Set(e.localPosition.x);
            });
            track.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (track.HasPointerCapture(e.pointerId)) Set(e.localPosition.x);
            });
            track.RegisterCallback<PointerUpEvent>(e => track.ReleasePointer(e.pointerId));
            return box;
        }

        /// <summary>Выбор из списка стрелками: ‹ значение ›.</summary>
        public static VisualElement Stepper(IList<string> values, int index, Action<int> changed)
        {
            var box = El("stepper");
            int current = Mathf.Clamp(index, 0, values.Count - 1);
            Label label = null;
            Round("back", () => Step(-1), box);
            label = Text(values[current], "stepper-value strong", box);
            Round("arrow", () => Step(1), box);
            void Step(int delta)
            {
                current = (current + delta + values.Count) % values.Count;
                label.text = values[current];
                changed(current);
            }
            return box;
        }

        /// <summary>Строка настройки: подпись (и мелкая подсказка) слева, элемент справа.</summary>
        public static VisualElement Row(string label, VisualElement control, VisualElement parent, string hint = null)
        {
            var row = El("row", parent);
            var text = El("row-text", row);
            Text(label, "row-label", text);
            if (!string.IsNullOrEmpty(hint)) Text(hint, "row-hint", text);
            row.Add(control);
            return row;
        }

        /// <summary>
        /// Показать или спрятать с переходом: hiddenClass задаёт вид «до» (прозрачность, сдвиг), после перехода
        /// элемент убирается из раскладки.
        /// </summary>
        public static void Show(VisualElement element, bool show, string hiddenClass = "fade--out")
        {
            if (show)
            {
                element.RemoveFromClassList("gone");
                element.AddToClassList(hiddenClass);
                element.schedule.Execute(() => element.RemoveFromClassList(hiddenClass)).ExecuteLater(20);
            }
            else
            {
                element.AddToClassList(hiddenClass);
                element.schedule.Execute(() =>
                {
                    if (element.ClassListContains(hiddenClass)) element.AddToClassList("gone");
                }).ExecuteLater(300);
            }
        }
    }

    /// <summary>Точка удара по битку: шар, перекрестие, точка удара — из прицела (винт и накат/оттяжка).</summary>
    [UxmlElement]
    public partial class SpinBall : VisualElement
    {
        private Vector2 point;

        /// <summary>Сдвиг точки удара в радиусах шара: x — вправо, y — вверх.</summary>
        public Vector2 Point
        {
            get => point;
            set
            {
                if ((value - point).sqrMagnitude < 1e-6f) return;
                point = value;
                MarkDirtyRepaint();
            }
        }

        public SpinBall()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size < 1) return;
            var c = new Vector2(contentRect.width / 2, contentRect.height / 2);
            float r = size / 2 - 2;
            var p = context.painter2D;
            p.fillColor = new Color(0.93f, 0.9f, 0.84f);
            p.BeginPath();
            p.Arc(c, r, Angle.Degrees(0), Angle.Degrees(360));
            p.Fill();
            p.strokeColor = new Color(0, 0, 0, 0.14f);
            p.lineWidth = 1.2f;
            p.BeginPath();
            p.MoveTo(c - new Vector2(r * 0.85f, 0));
            p.LineTo(c + new Vector2(r * 0.85f, 0));
            p.MoveTo(c - new Vector2(0, r * 0.85f));
            p.LineTo(c + new Vector2(0, r * 0.85f));
            p.Stroke();
            p.BeginPath();
            p.Arc(c, r * 0.5f, Angle.Degrees(0), Angle.Degrees(360));
            p.Stroke();
            var hit = c + new Vector2(point.x, -point.y) * r;
            p.fillColor = new Color(1f, 0.54f, 0.24f);
            p.BeginPath();
            p.Arc(hit, Mathf.Max(5, r * 0.11f), Angle.Degrees(0), Angle.Degrees(360));
            p.Fill();
            p.strokeColor = new Color(0.1f, 0.06f, 0.03f, 0.8f);
            p.lineWidth = 1.5f;
            p.Stroke();
        }
    }
}
