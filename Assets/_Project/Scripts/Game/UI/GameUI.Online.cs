using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static LocalBarsPool.Game.Loc;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Игра по сети в интерфейсе: комната (создать или войти по коду), ожидание с кодом, таймер хода на табло,
    /// баннер разрыва связи и чат.
    /// </summary>
    public sealed partial class GameUI
    {
        private static readonly int[] TurnTimers = { 0, 60, 30 };

        private bool onlineJoin;
        private string onlineCode = "";
        private VisualElement lobby;
        private string lobbyShown;
        private Label lobbyStatus;
        private Action lobbyBack;
        private VisualElement lobbyBody, lobbyFoot;

        private VisualElement chatBox, chatLog;
        private TextField chatInput;
        private int chatShown = -1;
        private float chatFadeCheck;

        private static OnlineMatch Net => OnlineMatch.Current;

        // ---------- Окно комнаты ----------

        // Раздел «Комната»: создать или войти по коду. true — дальше настройки не нужны (вход по коду).
        private bool RoomSection(VisualElement scroll, Action fill, Action changed)
        {
            var section = Ui.El("section", scroll);
            Ui.Section(L("Комната", "Room"), section);
            Ui.Chips(new[] { L("Создать", "Create"), L("Войти по коду", "Join with a code") }, onlineJoin ? 1 : 0, i =>
            {
                onlineJoin = i == 1;
                fill();
            }, section);
            if (Net != null && Net.Failed && Net.Status.Length > 0) Ui.Text(Net.Status, "section-note net-error", section);
            if (!onlineJoin)
            {
                Ui.Text(L("Ты хост: выбираешь игру и правила, получаешь код и отправляешь его другу.",
                    "You host: pick the game and rules, get a code and send it to a friend."), "section-note", section);
                return false;
            }
            var field = new TextField { value = onlineCode, maxLength = 12 };
            field.AddToClassList("field");
            field.AddToClassList("code-field");
            field.RegisterValueChangedCallback(e => onlineCode = e.newValue.Trim().ToUpperInvariant());
            Ui.Row(L("Код комнаты", "Room code"), field, section);
            Ui.Text(L("Код показывает тот, кто создал комнату. Игра, стол и правила — его.",
                "The host sees the code. The game, table and rules are theirs."), "section-note", section);
            changed();
            return true;
        }

        private void TimerSection(VisualElement scroll, Action changed)
        {
            var section = Ui.El("section", scroll);
            Ui.Section(L("Время на ход", "Shot clock"), section);
            Ui.Chips(new[] { L("Без таймера", "No clock"), L("60 секунд", "60 seconds"), L("30 секунд", "30 seconds") },
                Mathf.Max(0, Array.IndexOf(TurnTimers, S.OnlineTimer)), i =>
                {
                    S.OnlineTimer = TurnTimers[i];
                    changed();
                }, section);
            Ui.Text(L("Не успел — ход переходит сопернику, как за фол. Отключился — ждём 60 секунд, потом техническая победа.",
                "Out of time — the turn passes as for a foul. Disconnected — we wait 60 seconds, then it's a win by forfeit."), "section-note", section);
        }

        private string OnlineSummary(MatchSetup setup)
        {
            var parts = new List<string> { TrainingMode.KindName(setup.Kind), setup.Pool ? L("9 фт", "9 ft") : SizeName(setup.Size), L("до ", "race to ") + setup.RaceTo };
            parts.Add(S.OnlineTimer > 0 ? L($"{S.OnlineTimer} с на ход", $"{S.OnlineTimer} s per shot") : L("без таймера", "no clock"));
            return string.Join(" · ", parts);
        }

        // Ожидание вместо настроек: подключение, код комнаты для друга, ошибка — по состоянию сети.
        private void ShowLobby(VisualElement panel, VisualElement body, VisualElement foot, Action back)
        {
            lobby?.RemoveFromHierarchy();
            lobbyBody = body;
            lobbyFoot = foot;
            lobbyBack = back;
            body.AddToClassList("gone");
            foot.AddToClassList("gone");
            lobby = Ui.El("lobby", panel);
            lobbyShown = null;
        }

        private void HideLobby()
        {
            if (lobby == null) return;
            lobby.RemoveFromHierarchy();
            lobby = null;
            lobbyBody?.RemoveFromClassList("gone");
            lobbyFoot?.RemoveFromClassList("gone");
            var back = lobbyBack;
            lobbyBack = null;
            back?.Invoke();
        }

        private void LobbyTick()
        {
            if (lobby == null || Net == null) return;
            if (lobby.panel == null)
            {
                lobby = null;
                return;
            }
            if (!Net.Busy)
            {
                HideLobby();
                return;
            }
            string signature = $"{Net.State}|{Net.Code}|{Net.Status}";
            if (signature != lobbyShown)
            {
                lobbyShown = signature;
                lobby.Clear();
                bool waiting = Net.State == OnlineMatch.Phase.Waiting && Net.Code.Length > 0;
                if (waiting)
                {
                    Ui.Text(L("КОД КОМНАТЫ", "ROOM CODE"), "lobby-label strong", lobby);
                    var row = Ui.El("lobby-code-row", lobby);
                    Ui.Text(Net.Code, "lobby-code display", row);
                    Ui.Button(L("Скопировать", "Copy"), "btn btn-ghost btn-small strong", () =>
                    {
                        GUIUtility.systemCopyBuffer = Net.Code;
                        if (lobbyStatus != null) lobbyStatus.text = L("Код скопирован — отправь его другу.", "Code copied — send it to your friend.");
                    }, row);
                    Ui.Text(OnlineSummary(S.OnlineMatch), "lobby-note", lobby);
                }
                lobbyStatus = Ui.Text(waiting ? L("Отправь код другу: матч начнётся, как только он войдёт.", "Send the code to a friend: the match starts as soon as they join.")
                    : Net.Status, "lobby-status strong", lobby);
                var pulse = Ui.El("lobby-pulse", lobby);
                for (int i = 0; i < 3; i++) Ui.El("lobby-dot", pulse);
                var cancel = Ui.Button(waiting ? L("Закрыть комнату", "Close the room") : L("Отмена", "Cancel"), "btn btn-ghost strong", () => Net.Leave(), lobby);
                cancel.AddToClassList("lobby-cancel");
            }
            // Точки ожидания мигают по очереди.
            var dots = lobby.Query(className: "lobby-dot").ToList();
            int lit = (int)(Time.unscaledTime * 3) % 3;
            for (int i = 0; i < dots.Count; i++) dots[i].EnableInClassList("lobby-dot--on", i == lit);
        }

        // ---------- Переход в матч ----------

        private void OnlineTick()
        {
            if (Net == null) return;
            LobbyTick();
            if (Net.State == OnlineMatch.Phase.Playing && Net.StartAction != null && !game.Online && screen != Screen.Splash && !Net.Finished)
                StartOnline();
            if (screen == Screen.Game && game.Online)
            {
                if (chatInput != null && !chatInput.ClassListContains("gone")) return;
                if (Controls.Pressed(Act.Chat)) OpenChat();
            }
        }

        private void StartOnline()
        {
            S.Save();
            lobby = null;
            lobbyBack = null;
            CloseSheet();
            sheetFromPause = false;
            CloseOverlays();
            screen = Screen.Game;
            Ui.Show(mainLayer, false);
            hudLayer.AddToClassList("fade");
            Ui.Show(hudLayer, true);
            keysShown = decisionShown = null;
            shelfShown[0] = shelfShown[1] = null;
            chatShown = -1;
            game.BeginOnline(Net);
        }

        // ---------- Табло и подсказка ----------

        private void OnlineBoard()
        {
            if (!game.Online) return;
            double left = game.Net.TimeLeft;
            if (left >= 0) boardRace.text += $" · {(int)left / 60}:{(int)left % 60:00}";
            boardRace.EnableInClassList("board-race--hurry", left >= 0 && left < 10);
        }

        private string OnlinePrompt()
        {
            if (!game.Online || !game.Net.Away) return null;
            int left = Mathf.CeilToInt(game.Net.AwayLeft);
            return game.Net.IsHost
                ? L($"Соперник отключился — ждём ещё {left} с", $"The opponent disconnected — waiting {left} s more")
                : L($"Связь с соперником потеряна — переподключаемся, {left} с", $"Lost connection to the opponent — reconnecting, {left} s");
        }

        // ---------- Чат ----------

        private void BuildChat()
        {
            chatBox = Ui.El("chat", hudLayer);
            chatLog = Ui.El("chat-log", chatBox);
            chatInput = new TextField { maxLength = 200 };
            chatInput.AddToClassList("field");
            chatInput.AddToClassList("chat-input");
            chatInput.AddToClassList("gone");
            chatBox.Add(chatInput);
            // Enter — отправить, Esc — закрыть; клавиши игры, пока пишешь, молчат (Controls.Blocked).
            chatInput.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    Net?.SendChat(chatInput.value);
                    CloseChat();
                    e.StopPropagation();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    CloseChat();
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            chatInput.RegisterCallback<FocusOutEvent>(_ => CloseChat());
            chatShown = -1;
        }

        private void OpenChat()
        {
            if (chatInput == null) return;
            chatInput.value = "";
            chatInput.RemoveFromClassList("gone");
            chatBox.AddToClassList("chat--open");
            Controls.Blocked = true;
            chatShown = -1;
            // Фокус — внутреннему полю ввода (сам TextField фокус берёт, но текст не принимает), со сдвигом в кадр:
            // буква от нажатия клавиши чата не должна попасть в сообщение.
            chatInput.schedule.Execute(() =>
            {
                chatInput.value = "";
                chatInput.Q(TextInputBaseField<string>.textInputUssName)?.Focus();
            }).ExecuteLater(30);
        }

        private void CloseChat()
        {
            Controls.Blocked = false;
            if (chatInput == null || chatInput.ClassListContains("gone")) return;
            chatInput.AddToClassList("gone");
            chatBox.RemoveFromClassList("chat--open");
            chatShown = -1;
        }

        // Последние сообщения; закрытый чат показывает только свежие (12 с).
        private void ChatTick()
        {
            if (chatBox == null) return;
            bool online = game.Online && Net != null;
            chatBox.EnableInClassList("gone", !online);
            if (!online) return;
            bool open = !chatInput.ClassListContains("gone");
            float now = Time.realtimeSinceStartup;
            if (Net.Chat.Count == chatShown && now < chatFadeCheck) return;
            chatShown = Net.Chat.Count;
            chatFadeCheck = now + 1;
            chatLog.Clear();
            foreach (var (seat, text, time) in Net.Chat.Skip(Math.Max(0, Net.Chat.Count - 8)))
            {
                if (!open && now - time > 12) continue;
                var line = Ui.El("chat-line", chatLog);
                if (seat < 0) Ui.Text(text, "chat-system", line);
                else
                {
                    Ui.Text(game.Who(seat) + ":", seat == game.LocalSeat ? "chat-name chat-name--me strong" : "chat-name strong", line);
                    Ui.Text(text, "chat-text", line);
                }
            }
        }
    }
}
