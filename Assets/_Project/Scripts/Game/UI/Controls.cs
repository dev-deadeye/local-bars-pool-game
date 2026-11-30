using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace LocalBarsPool.Game
{
    /// <summary>Действия с клавиатуры. Мышь (удар ЛКМ, обзор ПКМ, колесо) — отдельно и не переназначается.</summary>
    public enum Act
    {
        AimLeft, AimRight, Fine, SpinUp, SpinDown, SpinLeft, SpinRight, ResetSpin, TiltUp, TiltDown,
        CameraCue, CameraTop, CameraFree,
        AimHelp, CallPocket, OtherCueBall, MoveCueBall, Replay, FastForward, Continue, Pause,
        Undo, Arrange, Opponent, Chat,
    }

    /// <summary>
    /// Клавиши через Input Actions: игра спрашивает Pressed/Held по действию, а не по клавише, поэтому любую можно
    /// переназначить. Переназначения хранятся в настройках (JSON переопределений), занятая клавиша меняется местами.
    /// </summary>
    public static class Controls
    {
        public sealed class Entry
        {
            public Act Act;
            public string Path, Group, Russian, English;
            public string Title => Loc.L(Russian, English);
        }

        public static readonly IReadOnlyList<Entry> Catalog = new[]
        {
            E(Act.AimLeft, "<Keyboard>/leftArrow", "aim", "Прицел влево", "Aim left"),
            E(Act.AimRight, "<Keyboard>/rightArrow", "aim", "Прицел вправо", "Aim right"),
            E(Act.Fine, "<Keyboard>/leftShift", "aim", "Точный прицел (держать)", "Fine aim (hold)"),
            E(Act.SpinUp, "<Keyboard>/w", "aim", "Удар выше (накат)", "Hit higher (follow)"),
            E(Act.SpinDown, "<Keyboard>/s", "aim", "Удар ниже (оттяжка)", "Hit lower (draw)"),
            E(Act.SpinLeft, "<Keyboard>/a", "aim", "Винт влево", "Left english"),
            E(Act.SpinRight, "<Keyboard>/d", "aim", "Винт вправо", "Right english"),
            E(Act.ResetSpin, "<Keyboard>/c", "aim", "В центр битка", "Centre ball"),
            E(Act.TiltUp, "<Keyboard>/r", "aim", "Поднять кий", "Raise cue"),
            E(Act.TiltDown, "<Keyboard>/f", "aim", "Опустить кий", "Lower cue"),
            E(Act.CameraCue, "<Keyboard>/1", "camera", "Камера за кием", "Cue camera"),
            E(Act.CameraTop, "<Keyboard>/2", "camera", "Камера сверху", "Top camera"),
            E(Act.CameraFree, "<Keyboard>/3", "camera", "Свободная камера", "Free camera"),
            E(Act.AimHelp, "<Keyboard>/t", "game", "Подсказка прицела", "Aim guide"),
            E(Act.CallPocket, "<Keyboard>/p", "game", "Заказать лузу", "Call pocket"),
            E(Act.OtherCueBall, "<Keyboard>/b", "game", "Выбрать другой биток", "Choose cue ball"),
            E(Act.MoveCueBall, "<Keyboard>/h", "game", "Переставить биток", "Move cue ball"),
            E(Act.Replay, "<Keyboard>/v", "game", "Повтор удара", "Replay shot"),
            E(Act.FastForward, "<Keyboard>/space", "game", "Ускорить шары (держать)", "Fast-forward (hold)"),
            E(Act.Continue, "<Keyboard>/enter", "game", "Дальше", "Continue"),
            E(Act.Pause, "<Keyboard>/escape", "game", "Пауза и назад", "Pause and back"),
            E(Act.Undo, "<Keyboard>/u", "practice", "Отменить удар", "Undo shot"),
            E(Act.Arrange, "<Keyboard>/m", "practice", "Расставить шары", "Arrange balls"),
            E(Act.Opponent, "<Keyboard>/k", "practice", "Сменить соперника", "Change opponent"),
            E(Act.Chat, "<Keyboard>/y", "game", "Чат (игра по сети)", "Chat (online)"),
        };

        private static Entry E(Act act, string path, string group, string ru, string en) =>
            new Entry { Act = act, Path = path, Group = group, Russian = ru, English = en };

        private static InputActionAsset asset;
        private static InputAction[] actions;
        private static InputActionRebindingExtensions.RebindingOperation rebinding;

        public static bool Rebinding => rebinding != null;

        private static InputAction Get(Act act)
        {
            if (asset == null) Init();
            return actions[(int)act];
        }

        private static void Init()
        {
            asset = UnityEngine.ScriptableObject.CreateInstance<InputActionAsset>();
            var map = asset.AddActionMap("Game");
            actions = new InputAction[Catalog.Count];
            foreach (var entry in Catalog)
                actions[(int)entry.Act] = map.AddAction(entry.Act.ToString(), InputActionType.Button, entry.Path);
            string saved = GameSettings.Current.Bindings;
            if (!string.IsNullOrEmpty(saved))
            {
                try { asset.LoadBindingOverridesFromJson(saved); }
                catch (Exception e) { UnityEngine.Debug.LogWarning("Переназначения клавиш не прочитались, беру стандартные: " + e.Message); }
            }
            asset.Enable();
        }

        /// <summary>Игрок печатает в чат: игровые клавиши молчат.</summary>
        public static bool Blocked { get; set; }

        public static bool Pressed(Act act) => !Rebinding && !Blocked && Get(act).WasPressedThisFrame();

        public static bool Held(Act act) => !Rebinding && !Blocked && Get(act).IsPressed();

        /// <summary>
        /// Подпись клавиши: «R», «Shift», «Esc». По физической клавише (путь привязки), а не по раскладке — иначе при
        /// русской раскладке U подписывается «Г».
        /// </summary>
        public static string Key(Act act)
        {
            string path = Get(act).bindings[0].effectivePath;
            string text = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            return string.IsNullOrEmpty(text) ? "—" : text.Replace("Left Shift", "Shift").Replace("Escape", "Esc").Replace("Left Arrow", "←").Replace("Right Arrow", "→")
                .Replace("Up Arrow", "↑").Replace("Down Arrow", "↓");
        }

        /// <summary>
        /// Ждать новую клавишу для действия. Esc отменяет. Если клавиша занята другим действием, оно получает старую.
        /// </summary>
        public static void Rebind(Act act, Action done)
        {
            rebinding?.Cancel();
            var action = Get(act);
            string old = action.bindings[0].effectivePath;
            action.Disable();
            rebinding = action.PerformInteractiveRebinding(0)
                .WithControlsExcluding("<Mouse>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnComplete(operation =>
                {
                    string now = action.bindings[0].effectivePath;
                    foreach (var other in actions)
                        if (other != action && other.bindings[0].effectivePath == now)
                            other.ApplyBindingOverride(0, old);
                    Finish(action, done);
                })
                .OnCancel(operation => Finish(action, done))
                .Start();
        }

        private static void Finish(InputAction action, Action done)
        {
            rebinding?.Dispose();
            rebinding = null;
            action.Enable();
            Save();
            done?.Invoke();
        }

        public static void ResetAll()
        {
            if (asset == null) Init();
            asset.RemoveAllBindingOverrides();
            Save();
        }

        private static void Save()
        {
            GameSettings.Current.Bindings = asset.SaveBindingOverridesAsJson();
            GameSettings.Current.Save();
        }
    }
}
