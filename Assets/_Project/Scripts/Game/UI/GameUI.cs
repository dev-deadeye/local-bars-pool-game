using System;
using System.Collections.Generic;
using System.Linq;
using LocalBarsPool.Bots;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using static LocalBarsPool.Game.Loc;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Весь интерфейс игры на UI Toolkit: заставка, главное меню (живой зал за карточками), экран партии, оформление
    /// с подлётом камеры, настройки, пауза, игровой интерфейс и итоги. Партией управляет TrainingMode, здесь —
    /// экраны, камера-витрина и клавиша «назад» (Esc).
    /// </summary>
    public sealed partial class GameUI : MonoBehaviour
    {
        private enum Screen { Splash, Main, Game }
        private enum Sheet { None, Setup, Looks, Settings }

        [SerializeField] private UIDocument document;
        [SerializeField] private VisualTreeAsset mainMenuTree;
        [SerializeField] private StyleSheet panelsSheet;
        [SerializeField] private StyleSheet hudSheet;
        [SerializeField] private TrainingMode game;
        [SerializeField] private Wardrobe wardrobe;
        [SerializeField] private Volume look;
        [SerializeField] private Texture2D logo;
        [SerializeField] private SoundBoard sound;
        [Tooltip("Снимки залов для «Оформления» (бар, арена, лофт) — AgentScripts/BakeHallThumbs.")]
        [SerializeField] private Texture2D[] hallThumbs = new Texture2D[0];

        private GameSettings S => GameSettings.Current;
        private CameraRig Cameras => game.Aim.Cameras;

        private Screen screen = Screen.Splash;
        private Sheet sheet = Sheet.None;
        private bool sheetFromPause, practiceSetup, onlineSetup;
        private int looksTab, settingsTab;
        private bool looksPool;

        private VisualElement root, mainLayer, sheetLayer, hudLayer, overlayLayer, splashLayer;
        private VisualElement sheetPanel, pauseDialog, confirmDialog, resultsDialog;

        // Игровой интерфейс
        private VisualElement board, toast, prompt, keys, cuePanel, decision, frameOver, power;
        private Label boardGame, boardRace, toastText, promptText, tiltValue;
        private readonly VisualElement[] players = new VisualElement[2];
        private readonly Label[] names = new Label[2], points = new Label[2], frames = new Label[2], groupLabels = new Label[2];
        private readonly VisualElement[] groupDots = new VisualElement[2];
        private SpinBall spin;
        private VisualElement streakRow;
        private Label streakValue, streakBest;
        private Flame streakFlame;
        private int streakShown = -1;
        private string keysShown, decisionShown;
        private float toastShownAt = -1;
        private TrainingMode.Mode lastMode = TrainingMode.Mode.Menu;

        private CueStand stand;
        private VisualElement breakToast;
        private readonly VisualElement[] shelves = new VisualElement[2];
        private readonly string[] shelfShown = new string[2];
        private float breakShownAt = -1;

        private float splashStart;
        private VisualElement splashLogo;

        private void Start()
        {
            S.ApplyAll(look);
            Loc.Changed += Rebuild;
            Build();
            ShowSplash();
        }

        private void OnDestroy() => Loc.Changed -= Rebuild;

        // ---------- Сборка ----------

        private void Build()
        {
            root = document.rootVisualElement;
            root.Clear();
            root.AddToClassList("screen");
            // Щелчки интерфейса: наведение и нажатие любой кнопки (карточки, чипсы, плитки, пункты меню).
            root.UnregisterCallback<PointerEnterEvent>(OnHover, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerEnterEvent>(OnHover, TrickleDown.TrickleDown);
            root.UnregisterCallback<ClickEvent>(OnPress, TrickleDown.TrickleDown);
            root.RegisterCallback<ClickEvent>(OnPress, TrickleDown.TrickleDown);
            if (!root.styleSheets.Contains(panelsSheet)) root.styleSheets.Add(panelsSheet);
            if (!root.styleSheets.Contains(hudSheet)) root.styleSheets.Add(hudSheet);
            // Порядок слоёв = порядок отрисовки и нажатий: окна (настройки посреди партии) выше табло и подсказок HUD.
            mainLayer = Ui.El("layer", root);
            hudLayer = Ui.El("layer", root);
            hudLayer.pickingMode = PickingMode.Ignore;
            sheetLayer = Ui.El("layer", root);
            sheetLayer.pickingMode = PickingMode.Ignore;
            overlayLayer = Ui.El("layer", root);
            overlayLayer.pickingMode = PickingMode.Ignore;
            splashLayer = Ui.El("layer", root);
            splashLayer.pickingMode = PickingMode.Ignore;
            BuildMain();
            BuildHud();
            mainLayer.EnableInClassList("gone", screen != Screen.Main);
            hudLayer.EnableInClassList("gone", screen != Screen.Game);
        }

        private void OnHover(PointerEnterEvent e)
        {
            if (sound != null && e.target is Button) sound.Hover();
        }

        private void OnPress(ClickEvent e)
        {
            if (sound != null && (e.target is Button || (e.target is VisualElement v && v.ClassListContains("switch")))) sound.Press();
        }

        // Язык сменили — пересобрать экраны, открытое оставить открытым.
        private void Rebuild()
        {
            var openSheet = sheet;
            bool paused = pauseDialog != null;
            sheet = Sheet.None;
            pauseDialog = confirmDialog = resultsDialog = null;
            Build();
            if (openSheet == Sheet.Setup) OpenSetup(practiceSetup, onlineSetup);
            else if (openSheet == Sheet.Looks) OpenLooks();
            else if (openSheet == Sheet.Settings) OpenSettings(settingsTab);
            else if (paused) OpenPause();
            if (game.Current == TrainingMode.Mode.Results) ShowResults();
        }

        // ---------- Заставка ----------

        private void ShowSplash()
        {
            screen = Screen.Splash;
            splashLayer.Clear();
            splashLayer.pickingMode = PickingMode.Position;
            var black = Ui.El("layer splash", splashLayer);
            black.style.backgroundColor = new Color(0.02f, 0.016f, 0.025f);
            black.style.alignItems = Align.Center;
            black.style.justifyContent = Justify.Center;
            splashLogo = Ui.El("splash-logo", black);
            splashLogo.style.width = 760;
            splashLogo.style.height = 450;
            splashLogo.style.backgroundImage = logo;
            splashLogo.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
            splashLogo.style.opacity = 0;
            splashStart = Time.realtimeSinceStartup;
            black.RegisterCallback<PointerDownEvent>(_ => EndSplash());
            Cameras.Mode = CameraMode.Showcase;
            MenuCamera();
        }

        // Неон зажигается с мерцанием, как настоящая вывеска, держится и гаснет в главное меню.
        private void SplashTick()
        {
            float t = Time.realtimeSinceStartup - splashStart;
            float[] keysT = { 0.25f, 0.33f, 0.42f, 0.5f, 0.62f, 0.7f, 0.95f };
            float[] keysA = { 0.85f, 0.1f, 0.9f, 0.25f, 1f, 0.6f, 1f };
            float a = 0;
            for (int i = 0; i < keysT.Length; i++)
                if (t >= keysT[i]) a = keysA[i];
            if (splashLogo != null) splashLogo.style.opacity = a;
            if (t > 2.4f) EndSplash();
        }

        private void EndSplash()
        {
            if (screen != Screen.Splash) return;
            splashLayer.pickingMode = PickingMode.Ignore;
            var splash = splashLayer.Q(className: "splash");
            if (splash != null)
            {
                splash.AddToClassList("fade");
                splash.AddToClassList("fade--out");
                splash.pickingMode = PickingMode.Ignore;
                splash.schedule.Execute(() => splashLayer.Clear()).ExecuteLater(320);
            }
            ShowMain();
        }

        // ---------- Главное меню ----------

        private void BuildMain()
        {
            mainLayer.Clear();
            mainMenuTree.CloneTree(mainLayer);
            var menu = mainLayer.Q("mainMenu");
            void Card(string name, string title, string text, Action click)
            {
                var card = menu.Q<Button>(name);
                card.Q<Label>(name + "Title").text = title;
                card.Q<Label>(name + "Text").text = text;
                card.clicked += click;
            }
            Card("playBot", L("Игра с ботом", "Play the bot"), L("Матч до побед против соперника трёх уровней", "A race against an opponent of three levels"),
                () => OpenSetup(false));
            Card("playPractice", L("Тренировка", "Practice"), L("Свободная игра или партия за обоих", "Free play or a frame for both sides"),
                () => OpenSetup(true));
            Card("openOnline", L("Онлайн", "Online"), L("Матч с другом по коду комнаты", "A match with a friend by room code"),
                () => OpenSetup(false, true));
            Card("openLooks", L("Оформление", "Appearance"), L("Зал, сукно, дерево стола, шары и кий", "Hall, cloth, table finish, balls and cue"),
                OpenLooks);
            Card("openSettings", L("Настройки", "Settings"), L("Графика, звук, управление, язык и профиль", "Graphics, sound, controls, language, profile"),
                () => OpenSettings(0));
            var footer = menu.Q(className: "footer");
            var texts = footer.Query<Label>().ToList();
            texts[0].text = "v" + Application.version;
            texts[1].text = Controls.Key(Act.Pause) + L(" — выход", " — quit");
            menu.Q<Button>("profile").clicked += () => OpenSettings(4);
            RefreshProfile();
        }

        private void RefreshProfile()
        {
            var menu = mainLayer.Q("mainMenu");
            if (menu == null) return;
            string name = S.Name;
            menu.Q<Label>("profileInitial").text = name.Substring(0, 1).ToUpperInvariant();
            menu.Q<Label>("profileName").text = name;
            var stats = S.Stats;
            int wins = stats.TotalWins;
            menu.Q<Label>("profileRank").text = (wins >= 25 ? L("Акула бара", "Bar shark")
                : wins >= 10 ? L("Мастер кия", "Cue master")
                : wins >= 3 ? L("Завсегдатай", "Regular")
                : L("Новичок", "Rookie")).ToUpperInvariant();
            menu.Q<Ring>("profileRing").Value = stats.TotalMatches == 0 ? 0 : (float)wins / stats.TotalMatches;
            menu.Q<Label>("profileStats").text = stats.TotalMatches == 0
                ? L("Ещё ни одного матча", "No matches yet")
                : L($"Побед: {stats.TotalWins} из {stats.TotalMatches} · серия {stats.BestStreak}", $"Wins: {stats.TotalWins} of {stats.TotalMatches} · best streak {stats.BestStreak}");
        }

        private void ShowMain()
        {
            OnlineMatch.Current?.Leave();
            CloseChat();
            screen = Screen.Main;
            game.Paused = false;
            if (game.InMatch || game.Current == TrainingMode.Mode.Results) game.Quit();
            Cameras.Mode = CameraMode.Showcase;
            MenuCamera();
            RefreshProfile();
            Ui.Show(mainLayer, true, "fade--out");
            mainLayer.AddToClassList("fade");
            Ui.Show(hudLayer, false);
            CloseOverlays();
        }

        // ---------- Камера-витрина ----------

        private float TableLength => (float)game.Table.Spec.PlayLength;
        private float TableWidth => (float)game.Table.Spec.PlayWidth;

        private void Showcase(Vector3 target, float pitch, float distance, float orbit, float? yaw = null)
        {
            if (game.Current != TrainingMode.Mode.Menu) return;
            Cameras.Mode = CameraMode.Showcase;
            Cameras.ShowTarget = target;
            Cameras.ShowPitch = pitch;
            Cameras.ShowDistance = distance;
            Cameras.ShowOrbit = orbit;
            // Ближайший к текущему поворот на тот же угол: камера не крутится лишний круг.
            if (yaw.HasValue) Cameras.ShowYaw = yaw.Value + Mathf.Round((Cameras.ShowYaw - yaw.Value) / 360f) * 360f;
        }

        // Облёт внутри комнаты: в баре до стены 4 м, поэтому дальше 3,5 м от центра камера не уходит.
        private float Orbit => Mathf.Clamp(TableLength * 0.85f + 0.7f, 2.4f, 3.5f);

        private void MenuCamera() => Showcase(new Vector3(0, 0.05f, 0), 28, Orbit, 3.5f);

        // ---------- Боковые панели ----------

        // tone — цвет и значок карточки, с которой открыли окно: bot, practice, looks, settings.
        private VisualElement OpenSheet(Sheet kind, string tone, string eyebrow, string title, bool wide = false)
        {
            CloseSheet(false);
            sheet = kind;
            if (screen == Screen.Main) Ui.Show(mainLayer, false);
            sheetPanel = Ui.El((wide ? "sheet sheet-wide fade tone-" : "sheet fade tone-") + tone, sheetLayer);
            if (sound != null) sound.Whoosh();
            Ui.El("sheet-glow", sheetPanel).pickingMode = PickingMode.Ignore;
            Ui.El("sheet-bar", sheetPanel).pickingMode = PickingMode.Ignore;
            var head = Ui.El("sheet-head", sheetPanel);
            Ui.Round("back", Back, head);
            Ui.Icon(tone, null, Ui.El("sheet-icon", head));
            var titles = Ui.El(null, head);
            Ui.Text(eyebrow.ToUpperInvariant(), "eyebrow strong", titles);
            Ui.Text(title, "sheet-title display", titles);
            Ui.Show(sheetPanel, true, "slide--out");
            return sheetPanel;
        }

        private void CloseSheet(bool animate = true)
        {
            if (sheetPanel == null) return;
            var old = sheetPanel;
            sheetPanel = null;
            sheet = Sheet.None;
            stand?.Hide();
            if (!animate)
            {
                old.RemoveFromHierarchy();
                return;
            }
            Ui.Show(old, false, "slide--out");
            old.schedule.Execute(old.RemoveFromHierarchy).ExecuteLater(320);
        }

        // Esc и кнопка «назад».
        private void Back()
        {
            if (screen == Screen.Splash)
            {
                EndSplash();
                return;
            }
            if (confirmDialog != null)
            {
                Close(ref confirmDialog);
                return;
            }
            if (sheet != Sheet.None)
            {
                bool fromPause = sheetFromPause;
                if (onlineSetup && sheet == Sheet.Setup && !game.Online) OnlineMatch.Current?.Leave();
                CloseSheet();
                sheetFromPause = false;
                if (fromPause) OpenPause();
                else
                {
                    MenuCamera();
                    Ui.Show(mainLayer, true);
                    RefreshProfile();
                }
                return;
            }
            if (screen == Screen.Game)
            {
                if (resultsDialog != null) ShowMain();
                else if (pauseDialog != null) Resume();
                else OpenPause();
                return;
            }
            if (screen == Screen.Main) OpenConfirmQuit();
        }

        private void Update()
        {
            if (screen == Screen.Splash) SplashTick();
            if (Controls.Rebinding) return;
            if (Controls.Pressed(Act.Pause)) Back();
            OnlineTick();
            if (screen == Screen.Game) Hud();
        }

        // ---------- Экран партии ----------

        private void OpenSetup(bool practice, bool online = false)
        {
            practiceSetup = practice;
            onlineSetup = online;
            var setup = online ? S.OnlineMatch : practice ? S.PracticeMatch : S.BotMatch;
            var panel = online ? OpenSheet(Sheet.Setup, "online", L("Онлайн", "Online"), L("Игра по сети", "Play online"))
                : OpenSheet(Sheet.Setup, practice ? "practice" : "bot", practice ? L("Тренировка", "Practice") : L("Игра с ботом", "Play the bot"), L("Новая партия", "New match"));
            Showcase(new Vector3(0, 0.05f, 0), 34, Orbit, 2.5f);
            if (game.Current == TrainingMode.Mode.Menu && game.Table.Spec.Id.StartsWith("pool") != setup.Pool) game.ShowMenuTable(setup.Pool);
            var body = Ui.El("sheet-body", panel);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("scroll");
            body.Add(scroll);
            var foot = Ui.El("sheet-foot", panel);
            var summary = Ui.Text("", "summary", foot);
            Button play = null;
            play = Ui.Button(L("Играть", "Play"), "btn strong", () =>
            {
                if (!online) StartMatch(setup);
                else if (onlineJoin) Net.Join(onlineCode);
                else Net.Host(setup, S.OnlineTimer);
                if (online) ShowLobby(panel, body, foot, Fill);
            }, foot);
            if (online && Net.Busy) ShowLobby(panel, body, foot, Fill);

            void Fill()
            {
                scroll.Clear();
                if (online && RoomSection(scroll, Fill, Changed)) return;
                // Тренировка: открытая (без правил) или игра за обоих по правилам.
                if (practice)
                {
                    var modeSection = Ui.El("section", scroll);
                    Ui.Section(L("Режим", "Mode"), modeSection);
                    Ui.Chips(new[] { L("Открытая тренировка", "Open practice"), L("Игра за обоих", "Play both sides") }, setup.Open ? 0 : 1, i =>
                    {
                        setup.Open = i == 0;
                        Fill();
                    }, modeSection);
                    Ui.Text(setup.Open
                            ? L("Бей любым шаром, правил нет: фолов и счёта не будет, можно забить хоть восьмёрку. Отмена удара, расстановка, повтор.",
                                "Shoot any ball, no rules: no fouls, no score, even the 8 can drop. Undo, arrange, replay.")
                            : L("Партия по правилам, бьёте по очереди — можно играть вдвоём за одним компьютером.",
                                "A real frame by the rules, taking turns — two people can play on one computer."),
                        "section-note", modeSection);
                }

                var gameSection = Ui.El("section", scroll);
                Ui.Section(L("Игра", "Game"), gameSection);
                Ui.Chips(new[] { L("Русский бильярд", "Russian billiards"), L("8-ball пул", "8-ball pool") }, setup.Pool ? 1 : 0, i =>
                {
                    bool pool = i == 1;
                    if (pool == setup.Pool) return;
                    if (setup.Pool) setup.PoolKind = setup.Kind;
                    setup.Kind = pool ? setup.PoolKind : GameKind.FreePyramid;
                    if (game.Current == TrainingMode.Mode.Menu) game.ShowMenuTable(pool);
                    Fill();
                }, gameSection);

                if (!setup.Pool)
                {
                    var tableSection = Ui.El("section", scroll);
                    Ui.Section(L("Стол", "Table"), tableSection);
                    var sizes = MatchSetup.PyramidSizes;
                    Ui.Chips(sizes.Select(SizeName).ToList(), Mathf.Max(0, Array.IndexOf(sizes, setup.Size)), i =>
                    {
                        setup.Size = sizes[i];
                        Changed();
                    }, tableSection);
                    Ui.Chips(new[] { L("Турнирные лузы · 72,5 мм", "Tournament pockets · 72.5 mm"), L("Любительские лузы · 76 мм", "Amateur pockets · 76 mm") },
                        setup.Amateur ? 1 : 0, i =>
                        {
                            setup.Amateur = i == 1;
                            Changed();
                        }, tableSection);
                    Ui.Text(L("15 белых шаров, бить можно любым, до 8 очков — по международным правилам свободной пирамиды.",
                        "15 white balls, any ball can be the cue ball, first to 8 — international free pyramid rules."), "section-note", tableSection);
                }
                else if (!(practice && setup.Open))
                {
                    var rulesSection = Ui.El("section", scroll);
                    Ui.Section(L("Заказ", "Calling"), rulesSection);
                    var kinds = new[] { GameKind.EightBallCallEight, GameKind.EightBallWpa, GameKind.EightBallApa };
                    Ui.Chips(new[] { L("Только восьмёрка", "The 8 only"), L("Все шары", "Every shot"), L("Без заказа", "No calls") },
                        Mathf.Max(0, Array.IndexOf(kinds, setup.Kind)), i =>
                        {
                            setup.Kind = kinds[i];
                            setup.PoolKind = kinds[i];
                            Fill();
                        }, rulesSection);
                    Ui.Text(KindHint(setup.Kind) + L(" Стол 9 футов.", " 9-foot table."), "section-note", rulesSection);
                }

                if (!practice && !online)
                {
                    var opponentSection = Ui.El("section", scroll);
                    Ui.Section(L("Соперник", "Opponent"), opponentSection);
                    Ui.Chips(new[] { L("Новичок", "Novice"), L("Любитель", "Amateur"), L("Профи", "Pro") }, (int)setup.Level, i =>
                    {
                        setup.Level = (BotLevel)i;
                        Fill();
                    }, opponentSection);
                    Ui.Text(LevelHint(setup.Level), "section-note", opponentSection);
                }

                if (!(practice && setup.Open))
                {
                    var raceSection = Ui.El("section", scroll);
                    Ui.Section(practice ? L("Партий до победы", "Frames to win") : L("Матч до побед", "Race to"), raceSection);
                    var races = new[] { 1, 3, 5, 7 };
                    Ui.Chips(races.Select(r => r.ToString()).ToList(), Mathf.Max(0, Array.IndexOf(races, setup.RaceTo)), i =>
                    {
                        setup.RaceTo = races[i];
                        Changed();
                    }, raceSection, true);
                    if (!practice)
                        Ui.Text(L("Честный матч: без отмены и расстановки. Первым разбивает тот, кому выпадет жребий.",
                            "A fair match: no undo or arranging. The break goes to a coin toss."), "section-note", raceSection);
                }
                if (online) TimerSection(scroll, Changed);
                Changed();
            }

            void Changed()
            {
                S.Save();
                if (online)
                {
                    play.text = onlineJoin ? L("Войти", "Join") : L("Создать комнату", "Create a room");
                    summary.text = onlineJoin ? L("Вход по коду комнаты", "Join by room code") : OnlineSummary(setup);
                    return;
                }
                bool open = practice && setup.Open;
                var parts = new List<string>();
                if (practice) parts.Add(open ? L("Открытая тренировка", "Open practice") : L("Игра за обоих", "Both sides"));
                parts.Add(setup.Pool && open ? L("8-ball пул", "8-ball pool") : TrainingMode.KindName(setup.Kind));
                parts.Add(setup.Pool ? L("9 фт", "9 ft") : SizeName(setup.Size));
                if (!practice) parts.Add(L("бот: ", "bot: ") + TrainingMode.LevelName(setup.Level));
                if (!open) parts.Add(L("до ", "race to ") + setup.RaceTo);
                summary.text = string.Join(" · ", parts);
            }

            Fill();
        }

        private static string SizeName(string size) => size.Replace("ft", L(" фт", " ft"));

        private static string KindHint(GameKind kind) =>
            kind == GameKind.EightBallWpa ? L("Перед каждым ударом называешь шар и лузу — как на турнирах.", "Name the ball and pocket before every shot, tournament style.")
            : kind == GameKind.EightBallApa ? L("Ничего заказывать не нужно, даже восьмёрку. Восьмёрка с разбоя — победа, биток в лузу вместе с ней — поражение.",
                "Nothing to call, not even the 8. The 8 on the break wins; scratching on the 8 loses.")
            : L("Лузу называешь только для восьмёрки, свои шары забиваешь куда угодно.", "Call the pocket only for the 8; your own balls can go anywhere.");

        private static string LevelHint(BotLevel level) =>
            level == BotLevel.Novice ? L("Новичок: часто мажет и не думает о выходе.", "Novice: misses often, ignores position.")
            : level == BotLevel.Amateur ? L("Любитель: забивает простые шары, иногда думает о следующем.", "Amateur: makes easy balls, sometimes plays position.")
            : L("Профи: почти не мажет и играет на выход.", "Pro: rarely misses and plays position.");

        private void StartMatch(MatchSetup setup)
        {
            S.Save();
            CloseSheet();
            sheetFromPause = false;
            CloseOverlays();
            screen = Screen.Game;
            Ui.Show(mainLayer, false);
            hudLayer.AddToClassList("fade");
            Ui.Show(hudLayer, true);
            keysShown = decisionShown = null;
            shelfShown[0] = shelfShown[1] = null;
            game.Begin(setup);
        }

        // ---------- Оформление ----------

        private static readonly string[] LookKeys = { "hall", "cloth", "finish", "balls", "cue" };

        private void OpenLooks()
        {
            var panel = OpenSheet(Sheet.Looks, "looks", L("Оформление", "Appearance"), L("Свой стол", "Your table"), true);
            looksPool = game.Table.Spec.Id.StartsWith("pool");
            var tabs = Ui.El("tabs", panel);
            var body = Ui.El("sheet-body", panel);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("scroll");
            body.Add(scroll);
            string[] titles = { L("Зал", "Hall"), L("Сукно", "Cloth"), L("Стол", "Table"), L("Шары", "Balls"), L("Кий", "Cue") };
            var tabButtons = new List<Button>();
            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                var tab = Ui.Button(titles[i], "tab strong", () => Select(index), tabs);
                tabButtons.Add(tab);
            }

            void Select(int index)
            {
                looksTab = index;
                for (int i = 0; i < tabButtons.Count; i++) tabButtons[i].EnableInClassList("tab--on", i == index);
                scroll.Clear();
                ShowStand(index == 4);
                LooksCamera(index);
                var catalog = wardrobe.Catalog;
                switch (index)
                {
                    case 0:
                        string[] about =
                        {
                            L("Кирпич, неон и пиво на полках", "Brick, neon and beer on the shelves"),
                            L("Трибуны, борта и прожекторы", "Stands, boards and floodlights"),
                            L("Окна в ночной город, гирлянды", "Windows on the night city, string lights"),
                        };
                        Tiles(scroll, "hall", HallView.Titles.Select(Title).ToArray(),
                            i => (i < hallThumbs.Length ? hallThumbs[i] : wardrobe.Hall != null ? wardrobe.Hall.Swatch((HallKind)i) : null, Color.white),
                            null, "tile-hall", about);
                        break;
                    case 1:
                        Tiles(scroll, "cloth", catalog.Cloths.Select(c => Title(c.Title)).ToArray(),
                            i => (catalog.Cloths[i].Material.mainTexture, catalog.Cloths[i].Material.color));
                        break;
                    case 2:
                        Tiles(scroll, "finish", catalog.Finishes.Select(f => Title(f.Title)).ToArray(),
                            i => (catalog.Finishes[i].Wood.mainTexture, Color.white));
                        Ui.Text(L("Дерево бортов и царги, металл фурнитуры луз.", "Wood of the rails and apron, metal of the pocket hardware."), "section-note", scroll);
                        break;
                    case 3:
                        bool inMenu = game.Current == TrainingMode.Mode.Menu;
                        if (inMenu)
                            Ui.Chips(new[] { L("Пирамида", "Pyramid"), L("Пул", "Pool") }, looksPool ? 1 : 0, i =>
                            {
                                looksPool = i == 1;
                                game.ShowMenuTable(looksPool);
                                Select(3);
                            }, scroll, true);
                        var sets = looksPool ? catalog.PoolBalls : catalog.PyramidBalls;
                        // Три шара набора: биток и два прицельных (у пула — сплошной, полосатый и восьмёрка).
                        int[] shown = looksPool ? new[] { 1, 9, 8 } : new[] { 0, 1, 2 };
                        Tiles(scroll, looksPool ? "pool" : "pyramid", sets.Select(b => Title(b.Title)).ToArray(), null, (i, image) =>
                        {
                            image.AddToClassList("swatch-balls");
                            foreach (int b in shown)
                                Ui.El("swatch-ball", image).style.backgroundImage = new StyleBackground(sets[i].Balls[b]);
                        });
                        break;
                    default:
                        Tiles(scroll, "cue", catalog.Cues.Select(c => Title(c.Title)).ToArray(),
                            i => (catalog.Cues[i].Material.mainTexture, Color.white));
                        break;
                }
            }

            Select(Mathf.Clamp(looksTab, 0, 4));
        }

        private void Tiles(VisualElement parent, string key, string[] names, Func<int, (Texture texture, Color tint)> swatch,
            Action<int, VisualElement> draw = null, string tileClass = null, string[] notes = null)
        {
            var grid = Ui.El("tiles", parent);
            int selected = wardrobe.Choice(key, names.Length);
            var tiles = new List<Button>();
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var tile = Ui.Button("", tileClass == null ? "tile" : "tile " + tileClass, null, grid);
                tile.EnableInClassList("tile--on", i == selected);
                var image = Ui.El("swatch", tile);
                if (draw != null) draw(i, image);
                else
                {
                    var (texture, tint) = swatch(i);
                    if (texture != null)
                    {
                        image.style.backgroundImage = new StyleBackground(texture as Texture2D);
                        if (tint != Color.white) image.style.unityBackgroundImageTintColor = tint;
                    }
                    else image.style.backgroundColor = tint;
                }
                var text = notes != null ? Ui.El("tile-text", tile) : tile;
                Ui.Text(names[i], "tile-name strong", text);
                if (notes != null && i < notes.Length) Ui.Text(notes[i], "tile-note", text);
                var check = Ui.El("tile-check", tile);
                Ui.Icon("check", null, check);
                tile.clicked += () =>
                {
                    foreach (var t in tiles) t.RemoveFromClassList("tile--on");
                    tile.AddToClassList("tile--on");
                    wardrobe.Choose(key, index);
                    if (key == "cue") stand?.Dress(wardrobe.Catalog.Cues[index].Material);
                };
                tiles.Add(tile);
            }
        }

        // Камера подлетает к тому, что меняют: зал целиком, сукно сверху, угол борта, пирамида, кий сбоку.
        private void LooksCamera(int tab)
        {
            float l = TableLength, w = TableWidth;
            switch (tab)
            {
                case 0: Showcase(new Vector3(0, 0.7f, 0), 10, 3.5f, 5f); break;
                case 1: Showcase(new Vector3(0, 0, 0), 58, l * 0.95f + 0.4f, 2.5f); break;
                case 2:
                    var corner = new Vector3(l / 2 - 0.05f, 0.02f, w / 2 - 0.05f);
                    Showcase(corner, 24, 1.05f, 1.2f, Mathf.Atan2(corner.x, corner.z) * Mathf.Rad2Deg);
                    break;
                case 3:
                    var rack = Vector3.zero;
                    var balls = game.MenuBalls;
                    int n = 0;
                    if (balls != null)
                        for (int i = 1; i < balls.Count; i++)
                        {
                            if (!balls[i].InPlay) continue;
                            rack += PhysicsSpace.ToUnity(balls[i].Position);
                            n++;
                        }
                    Showcase(n > 0 ? rack / n : Vector3.zero, 34, 0.85f, 7f);
                    break;
                default:
                    // Кий стоит за дальним длинным бортом; камера над столом смотрит на него, кий — справа от панели.
                    Showcase(StandCentre + new Vector3(-0.55f, 0, 0), 2, 2.05f, 0, 0);
                    break;
            }
        }

        // Середина кия: над сукном у дальнего борта, низ кия в 12 см над сукном — стол его не закрывает.
        private Vector3 StandCentre => new Vector3(0.1f, 0.12f + (float)Physics.CueClearance.CueLength / 2, TableWidth / 2 - 0.3f);

        // Витрина кия — только в меню (в партии камера занята игрой).
        private void ShowStand(bool show)
        {
            if (!show || game.Current != TrainingMode.Mode.Menu)
            {
                stand?.Hide();
                return;
            }
            stand ??= CueStand.Create(game.Table.transform);
            var cues = wardrobe.Catalog.Cues;
            stand.Show(StandCentre, cues[wardrobe.Choice("cue", cues.Length)].Material);
        }

        // ---------- Настройки ----------

        private void OpenSettings(int tab)
        {
            var panel = OpenSheet(Sheet.Settings, "settings", L("Настройки", "Settings"), L("Под себя", "Make it yours"), true);
            if (screen == Screen.Main) Showcase(new Vector3(0, 0.05f, 0), 28, Orbit, 2f);
            var tabs = Ui.El("tabs", panel);
            var body = Ui.El("sheet-body", panel);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("scroll");
            body.Add(scroll);
            string[] titles = { L("Графика", "Graphics"), L("Игра", "Game"), L("Звук", "Sound"), L("Управление", "Controls"), L("Профиль", "Profile") };
            var buttons = new List<Button>();
            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                buttons.Add(Ui.Button(titles[i], "tab strong", () => Select(index), tabs));
            }

            void Select(int index)
            {
                settingsTab = index;
                for (int i = 0; i < buttons.Count; i++) buttons[i].EnableInClassList("tab--on", i == index);
                scroll.Clear();
                switch (index)
                {
                    case 0: GraphicsTab(scroll); break;
                    case 1: GameTab(scroll); break;
                    case 2: SoundTab(scroll); break;
                    case 3: ControlsTab(scroll); break;
                    default: ProfileTab(scroll); break;
                }
            }

            Select(Mathf.Clamp(tab, 0, 4));
        }

        private void GraphicsTab(VisualElement parent)
        {
            var quality = new[] { L("Низкое", "Low"), L("Среднее", "Medium"), L("Высокое", "High"), L("Ультра", "Ultra") };
            Ui.Row(L("Качество", "Quality"), Ui.Chips(quality, S.Quality, i =>
            {
                S.Quality = i;
                S.ApplyQuality();
                S.Save();
            }, null, true), parent, L("Тени, сглаживание, чёткость", "Shadows, anti-aliasing, sharpness"));

            var resolutions = GameSettings.Resolutions();
            int current = Mathf.Max(0, resolutions.FindIndex(r => r.x == S.Width && r.y == S.Height));
            Ui.Row(L("Разрешение", "Resolution"), Ui.Stepper(resolutions.Select(r => $"{r.x} × {r.y}").ToList(), current, i =>
            {
                S.Width = resolutions[i].x;
                S.Height = resolutions[i].y;
                S.ApplyDisplay();
                S.Save();
            }), parent);

            var modes = new[] { FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };
            Ui.Row(L("Режим", "Display mode"), Ui.Chips(new[] { L("Полный экран", "Fullscreen"), L("Окно", "Window") },
                Mathf.Max(0, Array.IndexOf(modes, S.Window)), i =>
                {
                    S.Window = modes[i];
                    S.ApplyDisplay();
                    S.Save();
                }, null, true), parent);

            Ui.Row(L("Вертикальная синхронизация", "V-Sync"), Ui.Switch(S.VSync, on =>
            {
                S.VSync = on;
                S.ApplyFrames();
                S.Save();
            }), parent, L("Без разрывов картинки, кадры по частоте монитора", "No tearing, frames at the monitor rate"));

            Ui.Row(L("Лимит кадров", "Frame limit"), Ui.Chips(new[] { "30", "60", "120", "144", L("Нет", "None") }, S.FpsLimit, i =>
            {
                S.FpsLimit = i;
                S.ApplyFrames();
                S.Save();
            }, null, true), parent, L("Работает при выключенной синхронизации", "Applies with V-Sync off"));

            Ui.Row(L("Яркость", "Brightness"), Ui.Slider(S.Brightness, -1, 1, v => (v >= 0 ? "+" : "") + v.ToString("0.0"), v =>
            {
                S.Brightness = v;
                S.ApplyLook(look);
                S.Save();
            }), parent);

            Ui.Row(L("Свечение", "Bloom"), Ui.Switch(S.Bloom, on =>
            {
                S.Bloom = on;
                S.ApplyLook(look);
                S.Save();
            }), parent, L("Ореол у ламп, неона и бликов", "Glow around lamps, neon and highlights"));

            Ui.Row(L("Виньетка", "Vignette"), Ui.Switch(S.Vignette, on =>
            {
                S.Vignette = on;
                S.ApplyLook(look);
                S.Save();
            }), parent, L("Затемнение по краям кадра", "Darker frame edges"));
        }

        private void GameTab(VisualElement parent)
        {
            Ui.Row(L("Язык", "Language"), Ui.Chips(new[] { "Русский", "English" }, (int)S.Language, i =>
            {
                S.LanguageChoice = i;
                S.Save();
                Loc.Set((Language)i);
            }, null, true), parent);

            Ui.Row(L("Подсказка прицела", "Aim guide"), Ui.Switch(S.AimHelp, on =>
            {
                S.AimHelp = on;
                S.Save();
            }), parent, L("Меняется сразу, и в партии тоже — клавиша ", "Takes effect at once, in a match too — key ") + Controls.Key(Act.AimHelp));

            Ui.Row(L("Чувствительность прицела", "Aim sensitivity"), Ui.Slider(S.AimSensitivity, 0.3f, 2f, v => v.ToString("0.0") + "×", v =>
            {
                S.AimSensitivity = v;
                S.Save();
            }), parent);

            Ui.Row(L("Чувствительность удара", "Stroke sensitivity"), Ui.Slider(S.StrokeSensitivity, 0.5f, 2f, v => v.ToString("0.0") + "×", v =>
            {
                S.StrokeSensitivity = v;
                S.Save();
            }), parent, L("Насколько далеко ходит кий за мышью", "How far the cue travels with the mouse"));

            Ui.Row(L("Инверсия по вертикали", "Invert vertical look"), Ui.Switch(S.InvertY, on =>
            {
                S.InvertY = on;
                S.Save();
            }), parent);

            Ui.Row(L("Скорость бота", "Bot speed"), Ui.Chips(new[] { L("Как человек", "Human-like"), L("Быстро", "Fast") }, S.FastBot ? 1 : 0, i =>
            {
                S.FastBot = i == 1;
                S.Save();
            }, null, true), parent, L("Сколько бот целится перед ударом", "How long the bot aims before a shot"));

            Ui.Row(L("Камера после удара", "Camera after the shot"), Ui.Chips(new[] { L("За битком", "Follow"), L("Сверху", "Top"), L("На месте", "Stay") }, S.AfterShot, i =>
            {
                S.AfterShot = i;
                S.Save();
            }, null, true), parent);
        }

        private void SoundTab(VisualElement parent)
        {
            Ui.Row(L("Общая громкость", "Master volume"), Ui.Slider(S.Master, 0, 1, Percent, v =>
            {
                S.Master = v;
                S.ApplyAudio();
                S.Save();
            }), parent);
            Ui.Row(L("Удары и шары", "Shots and balls"), Ui.Slider(S.Hits, 0, 1, Percent, v =>
            {
                S.Hits = v;
                S.Save();
            }), parent);
            Ui.Row(L("Зал", "Hall ambience"), Ui.Slider(S.Hall, 0, 1, Percent, v =>
            {
                S.Hall = v;
                S.Save();
            }), parent);
            Ui.Row(L("Интерфейс", "Interface"), Ui.Slider(S.Interface, 0, 1, Percent, v =>
            {
                S.Interface = v;
                S.Save();
            }), parent);
        }

        private static string Percent(float v) => Mathf.RoundToInt(v * 100) + "%";

        private void ControlsTab(VisualElement parent)
        {
            var mouse = Ui.El("section", parent);
            Ui.Section(L("Мышь", "Mouse"), mouse);
            void Fixed(string what, string key)
            {
                var cap = Ui.Text(key, "keycap keycap-fixed strong");
                Ui.Row(what, cap, mouse);
            }
            Fixed(L("Удар: зажми, потяни на себя и толкни", "Shot: hold, pull back and push"), L("ЛКМ", "LMB"));
            Fixed(L("Осмотреться", "Look around"), L("ПКМ", "RMB"));
            Fixed(L("Приблизить и отдалить", "Zoom"), L("Колесо", "Wheel"));
            Fixed(L("Сдвинуть свободную камеру", "Pan the free camera"), L("СКМ", "MMB"));

            var caps = new List<(Controls.Entry entry, Button cap)>();
            string[] groups = { "aim", "camera", "game", "practice" };
            string[] groupTitles = { L("Прицел и удар", "Aim and shot"), L("Камера", "Camera"), L("Партия", "Match"), L("Тренировка", "Practice") };
            for (int g = 0; g < groups.Length; g++)
            {
                var section = Ui.El("section", parent);
                Ui.Section(groupTitles[g], section);
                foreach (var entry in Controls.Catalog.Where(e => e.Group == groups[g]))
                {
                    var e = entry;
                    Button cap = null;
                    cap = Ui.Button(Controls.Key(e.Act), "keycap keycap-button strong", () =>
                    {
                        cap.text = "…";
                        cap.AddToClassList("keycap--listening");
                        Controls.Rebind(e.Act, () =>
                        {
                            foreach (var (en, c) in caps)
                            {
                                c.text = Controls.Key(en.Act);
                                c.RemoveFromClassList("keycap--listening");
                            }
                        });
                    });
                    caps.Add((e, cap));
                    Ui.Row(e.Title, cap, section);
                }
            }
            var foot = Ui.El("section", parent);
            Ui.Text(L("Кликни по клавише и нажми новую. Занятая клавиша меняется местами. Esc — отмена.",
                "Click a key and press a new one. A key already in use swaps places. Esc cancels."), "section-note", foot);
            var reset = Ui.Button(L("Вернуть стандартные", "Restore defaults"), "btn btn-ghost btn-small strong", () =>
            {
                Controls.ResetAll();
                foreach (var (en, c) in caps) c.text = Controls.Key(en.Act);
            }, foot);
            reset.style.marginTop = 14;
            reset.style.alignSelf = Align.FlexStart;
        }

        private void ProfileTab(VisualElement parent)
        {
            var field = new TextField { value = S.PlayerName, maxLength = 20 };
            field.AddToClassList("field");
            field.RegisterValueChangedCallback(e =>
            {
                S.PlayerName = e.newValue;
                S.Save();
            });
            Ui.Row(L("Имя на табло", "Name on the scoreboard"), field, parent);

            var section = Ui.El("section", parent);
            Ui.Section(L("Матчи с ботом", "Matches against the bot"), section);
            var grid = Ui.El("stats", section);
            void Stat(string value, string label)
            {
                var card = Ui.El("stat", grid);
                Ui.Text(value, "stat-value display", card);
                Ui.Text(label, "stat-label", card);
            }
            var s = S.Stats;
            Stat(s.TotalMatches.ToString(), L("матчей сыграно", "matches played"));
            Stat(s.TotalWins.ToString(), L("побед", "wins"));
            Stat(s.BestStreak.ToString(), L("лучшая серия побед", "best win streak"));
            string[] levels = { L("новичок", "novice"), L("любитель", "amateur"), L("профи", "pro") };
            for (int i = 0; i < 3; i++) Stat($"{s.Wins[i]}:{s.Losses[i]}", L("против бота: ", "vs bot: ") + levels[i]);
            var reset = Ui.Button(L("Сбросить статистику", "Reset statistics"), "btn btn-danger strong", () =>
            {
                S.Stats = new ProfileStats();
                S.Save();
                OpenSettings(4);
            }, section);
            reset.style.alignSelf = Align.FlexStart;
            reset.style.marginTop = 8;

            var online = Ui.El("section", parent);
            Ui.Section(L("Игра по сети", "Online"), online);
            grid = Ui.El("stats", online);
            Stat((s.OnlineWins + s.OnlineLosses).ToString(), L("матчей по сети", "online matches"));
            Stat(s.OnlineWins.ToString(), L("побед", "wins"));
            Stat(s.OnlineLosses.ToString(), L("поражений", "losses"));
        }

        // ---------- Пауза, выход, итоги ----------

        private VisualElement Dialog(string eyebrow, string title, bool wide = false)
        {
            var dim = Ui.El("layer dim fade", overlayLayer);
            if (sound != null) sound.Whoosh();
            dim.pickingMode = PickingMode.Position;
            var card = Ui.El(wide ? "dialog dialog-wide" : "dialog", dim);
            if (!string.IsNullOrEmpty(eyebrow)) Ui.Text(eyebrow.ToUpperInvariant(), "eyebrow strong", card);
            Ui.Text(title, "dialog-title display", card);
            Ui.Show(dim, true);
            return dim;
        }

        private void Close(ref VisualElement dialog)
        {
            if (dialog == null) return;
            var old = dialog;
            dialog = null;
            Ui.Show(old, false);
            old.schedule.Execute(old.RemoveFromHierarchy).ExecuteLater(320);
        }

        private void CloseOverlays()
        {
            Close(ref pauseDialog);
            Close(ref confirmDialog);
            Close(ref resultsDialog);
        }

        private void OpenPause()
        {
            if (pauseDialog != null) return;
            game.Paused = true;
            pauseDialog = Dialog(game.Open ? L("Открытая тренировка", "Open practice") : TrainingMode.KindName(game.Setup.Kind), L("Пауза", "Paused"));
            var card = pauseDialog.Q(className: "dialog");
            var list = Ui.El("menu-list", card);
            list.style.marginTop = 22;
            void Item(string text, Action click)
            {
                var item = Ui.Button("", "menu-item strong", click, list);
                Ui.Text(text, null, item);
                Ui.Icon("arrow", null, item);
            }
            Item(L("Продолжить", "Resume"), Resume);
            if (!game.Online)
                Item(game.Open ? L("Расставить шары заново", "Rack again") : L("Начать матч заново", "Restart the match"), () =>
                {
                    Close(ref pauseDialog);
                    game.Rematch();
                    game.Paused = false;
                });
            Item(L("Настройки", "Settings"), () => FromPause(() => OpenSettings(0)));
            Item(L("Управление", "Controls"), () => FromPause(() => OpenSettings(3)));
            Item(game.Online ? L("Сдаться и выйти", "Resign and leave") : L("В главное меню", "Main menu"), ShowMain);
        }

        private void FromPause(Action open)
        {
            Close(ref pauseDialog);
            sheetFromPause = true;
            open();
        }

        private void Resume()
        {
            Close(ref pauseDialog);
            game.Paused = false;
        }

        private void OpenConfirmQuit()
        {
            confirmDialog = Dialog(null, L("Выйти из игры?", "Quit the game?"));
            var card = confirmDialog.Q(className: "dialog");
            Ui.Text(L("Настройки и статистика сохранены.", "Settings and statistics are saved."), "dialog-text", card);
            var buttons = Ui.El("dialog-buttons", card);
            Ui.Button(L("Остаться", "Stay"), "btn btn-ghost strong", () => Close(ref confirmDialog), buttons);
            Ui.Button(L("Выйти", "Quit"), "btn strong", () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }, buttons);
        }

        private void ShowResults()
        {
            if (resultsDialog != null) return;
            var match = game.Match;
            bool won = game.Online ? game.Winner == game.LocalSeat : match.Winner != TrainingMode.BotSeat;
            resultsDialog = Dialog(TrainingMode.KindName(game.Setup.Kind) + " · " + (game.Online ? L("онлайн", "online") : L("бот: ", "bot: ") + TrainingMode.LevelName(game.BotLevel)),
                won ? L("Победа", "Victory") : L("Поражение", "Defeat"), true);
            var card = resultsDialog.Q(className: "dialog");
            card.Q(className: "dialog-title").AddToClassList("verdict");
            card.Q(className: "dialog-title").AddToClassList(won ? "verdict-win" : "verdict-loss");
            Ui.Text(L($"Партии {match.Frames(0)} : {match.Frames(1)} · матч до {match.RaceTo}", $"Frames {match.Frames(0)} : {match.Frames(1)} · race to {match.RaceTo}"),
                "score-line strong", card);
            if (game.Technical)
                Ui.Text(won ? L("Техническая победа: соперник сдался или не вернулся.", "Win by forfeit: the opponent resigned or did not come back.")
                    : L("Техническое поражение: матч покинут.", "Loss by forfeit: the match was abandoned."), "dialog-text", card);
            var head = Ui.El("table-head", card);
            Ui.Text("", "cell-name", head);
            Ui.Text(game.Who(0).ToUpperInvariant(), "cell cell-head strong", head);
            Ui.Text(game.Who(1).ToUpperInvariant(), "cell cell-head strong", head);
            var me = game.Stats.Of(0);
            var them = game.Stats.Of(1);
            void Row(string name, string a, string b)
            {
                var row = Ui.El("table-row", card);
                Ui.Text(name, "cell-name", row);
                Ui.Text(a, "cell strong", row);
                Ui.Text(b, "cell strong", row);
            }
            Row(L("Ударов", "Shots"), me.Shots.ToString(), them.Shots.ToString());
            Row(L("Удачных ударов", "Scoring shots"), $"{me.ScoringShots} · {me.Accuracy:P0}", $"{them.ScoringShots} · {them.Accuracy:P0}");
            Row(L("Забито шаров", "Balls pocketed"), me.Balls.ToString(), them.Balls.ToString());
            Row(L("Лучшая серия", "Best run"), me.BestRun.ToString(), them.BestRun.ToString());
            Row(L("Фолов", "Fouls"), me.Fouls.ToString(), them.Fouls.ToString());
            var buttons = Ui.El("dialog-buttons", card);
            Ui.Button(L("В главное меню", "Main menu"), game.Online ? "btn strong" : "btn btn-ghost strong", ShowMain, buttons);
            if (!game.Online)
                Ui.Button(L("Реванш", "Rematch"), "btn strong", () =>
                {
                    Close(ref resultsDialog);
                    game.Rematch();
                }, buttons);
        }

        // ---------- Игровой интерфейс ----------

        // Ступени серии: 1–10 оранжевая, 11–20 фиолетовая, дальше раскалённая добела.
        private static int StreakTier(int streak) => streak <= 0 ? 0 : streak <= 10 ? 1 : streak <= 20 ? 2 : 3;

        // Серия растёт — число и огонёк подпрыгивают (на новой ступени — сильнее); обнулилась — огонёк гаснет.
        private void Streak()
        {
            int value = game.Streak;
            if (value == streakShown) return;
            bool grew = streakShown >= 0 && value > streakShown;
            bool levelUp = grew && StreakTier(value) > StreakTier(streakShown);
            streakShown = value;
            streakValue.text = value.ToString();
            streakBest.text = L("лучшая: ", "best: ") + game.BestStreak;
            int tier = StreakTier(value);
            streakFlame.Tier = tier;
            for (int i = 0; i < 4; i++) streakRow.EnableInClassList("streak--t" + i, i == tier);
            if (!grew) return;
            string bump = levelUp ? "streak--levelup" : "streak--bump";
            streakRow.AddToClassList(bump);
            streakRow.schedule.Execute(() => streakRow.RemoveFromClassList(bump)).ExecuteLater(levelUp ? 260 : 160);
        }

        private void BuildHud()
        {
            hudLayer.Clear();
            var left = Ui.El("hud-left", hudLayer);
            board = Ui.El("board", left);
            var head = Ui.El("board-head", board);
            boardGame = Ui.Text("", "board-game strong", head);
            boardRace = Ui.Text("", "board-race strong", head);
            // Открытая тренировка: серия забитых подряд с огоньком.
            streakRow = Ui.El("streak streak--t0", board);
            var streakIcon = Ui.El("streak-icon", streakRow);
            Ui.El("streak-glow", streakIcon).pickingMode = PickingMode.Ignore;
            streakFlame = new Flame();
            streakFlame.AddToClassList("streak-flame");
            streakIcon.Add(streakFlame);
            var streakText = Ui.El("streak-text", streakRow);
            Ui.Text(L("СЕРИЯ", "STREAK"), "streak-label strong", streakText);
            streakBest = Ui.Text("", "streak-best", streakText);
            streakValue = Ui.Text("0", "streak-value display", streakRow);
            streakShown = -1;
            for (int i = 0; i < 2; i++)
            {
                players[i] = Ui.El("player", board);
                Ui.El("player-bar", players[i]);
                names[i] = Ui.Text("", "player-name strong", players[i]);
                var group = Ui.El("player-group", players[i]);
                groupDots[i] = Ui.El("group-dot", group);
                groupLabels[i] = Ui.Text("", "group-label", group);
                points[i] = Ui.Text("", "player-points display", players[i]);
                frames[i] = Ui.Text("", "player-frames display", players[i]);
                shelves[i] = Ui.El("shelf", board);
                shelfShown[i] = null;
            }
            toast = Ui.El("toast fade fade--out", left);
            toastText = Ui.Text("", null, toast);
            breakToast = Ui.El("break-toast fade fade--out", left);
            breakShownAt = -1;
            prompt = Ui.El("prompt fade", hudLayer);
            var pill = Ui.El("prompt-pill", prompt);
            Ui.El("prompt-dot", pill);
            promptText = Ui.Text("", "prompt-text strong", pill);
            keys = Ui.El("keys", hudLayer);
            cuePanel = Ui.El("cue-panel fade", hudLayer);
            spin = new SpinBall();
            spin.AddToClassList("spin-ball");
            cuePanel.Add(spin);
            var readout = Ui.El("cue-readout", cuePanel);
            var tilt = Ui.El(null, readout);
            Ui.Text(L("НАКЛОН", "TILT"), "readout-label strong", tilt);
            tiltValue = Ui.Text("", "readout-value display", tilt);
            var force = Ui.El(null, readout);
            Ui.Text(L("ВИНТ", "SPIN"), "readout-label strong", force);
            Ui.Text(Controls.Key(Act.SpinUp) + Controls.Key(Act.SpinLeft) + Controls.Key(Act.SpinDown) + Controls.Key(Act.SpinRight), "readout-label", force);
            var powerBox = Ui.El("power", cuePanel);
            power = Ui.El("power-fill", powerBox);
            decision = Ui.El("decision gone", hudLayer);
            frameOver = Ui.El("decision gone", hudLayer);
            keysShown = decisionShown = null;
            toastShownAt = -1;
            BuildChat();
        }

        private void Hud()
        {
            var mode = game.Current;
            if (mode == TrainingMode.Mode.Results)
            {
                if (resultsDialog == null && pauseDialog == null) ShowResults();
                hudLayer.EnableInClassList("gone", true);
                return;
            }
            if (!game.InMatch) return;
            hudLayer.EnableInClassList("gone", false);
            var frame = game.Frame;
            var match = game.Match;

            boardGame.text = TrainingMode.KindName(game.Setup.Kind).ToUpperInvariant();
            boardRace.text = game.Open ? "" : (game.Practice ? L("СЕРИЯ ДО ", "SET TO ") : L("ДО ", "RACE TO ")) + match.RaceTo;
            OnlineBoard();
            if (game.Open) boardGame.text = L("ОТКРЫТАЯ ТРЕНИРОВКА · ", "OPEN PRACTICE · ") + (game.Setup.Pool ? "8-BALL" : L("РУССКИЙ БИЛЬЯРД", "RUSSIAN BILLIARDS"));
            for (int i = 0; i < 2; i++)
            {
                // Открытая тренировка — без игроков и счёта.
                players[i].EnableInClassList("gone", game.Open);
                players[i].EnableInClassList("player--turn", !frame.Over && frame.Shooter == i);
                names[i].text = game.Who(i) + (i == TrainingMode.BotSeat && game.VsBot ? " · " + TrainingMode.LevelName(game.BotLevel) : "");
                frames[i].text = match.Frames(i).ToString();
                if (frame is FreePyramid pyramid)
                {
                    points[i].text = pyramid.Score(i).ToString();
                    groupDots[i].parent.EnableInClassList("gone", true);
                }
                else if (frame is EightBall eight)
                {
                    var group = eight.GroupOf(i);
                    bool open = eight.OpenTable || group == Group.None;
                    groupDots[i].parent.EnableInClassList("gone", open);
                    groupDots[i].EnableInClassList("group-dot-stripes", group == Group.Stripes);
                    groupLabels[i].text = TrainingMode.GroupName(group);
                    points[i].text = open ? "—" : Left(frame, group).ToString();
                }
            }

            streakRow.EnableInClassList("gone", !game.Open);
            if (game.Open)
            {
                shelves[0].EnableInClassList("gone", true);
                shelves[1].EnableInClassList("gone", true);
                Streak();
            }
            else Shelves(frame);
            BreakLine();

            // Сообщение судьи: появляется и через 7 с гаснет.
            if (game.MessageTime != toastShownAt)
            {
                toastShownAt = game.MessageTime;
                toastText.text = game.Message;
                toast.EnableInClassList("fade--out", string.IsNullOrEmpty(game.Message));
            }
            if (Time.unscaledTime - toastShownAt > 7f) toast.AddToClassList("fade--out");

            ChatTick();
            string text = OnlinePrompt() ?? game.Prompt();
            if (mode == TrainingMode.Mode.BotThink || mode == TrainingMode.Mode.Remote) text += new string('.', 1 + (int)(Time.unscaledTime * 2.5f) % 3);
            promptText.text = text;
            prompt.EnableInClassList("fade--out", string.IsNullOrEmpty(text));

            var list = game.Keys();
            string signature = string.Join("|", list.Select(k => Controls.Key(k.act) + k.label));
            if (signature != keysShown)
            {
                keysShown = signature;
                keys.Clear();
                foreach (var (act, label) in list)
                {
                    var hint = Ui.El("key-hint", keys);
                    Ui.Text(Controls.Key(act), "keycap strong", hint);
                    Ui.Text(label, "key-label", hint);
                }
            }

            bool cueVisible = mode == TrainingMode.Mode.Aim || mode == TrainingMode.Mode.BotAim;
            cuePanel.EnableInClassList("fade--out", !cueVisible);
            if (cueVisible)
            {
                spin.Point = new Vector2((float)game.Aim.Side, (float)game.Aim.Height);
                tiltValue.text = $"{game.Aim.Elevation * 180 / Math.PI:0}°";
                power.style.height = Length.Percent(Mathf.Clamp01(game.Aim.Pull) * 100);
            }

            // Решение после фола: кнопки по центру снизу.
            string decisionKey = mode == TrainingMode.Mode.Decide && frame.Choice != null ? string.Join(",", frame.Choice.Options) + frame.Choice.Chooser : null;
            if (decisionKey != decisionShown)
            {
                decisionShown = decisionKey;
                decision.Clear();
                decision.EnableInClassList("gone", decisionKey == null);
                if (decisionKey != null)
                {
                    var card = Ui.El("decision-card", decision);
                    Ui.Text(game.Who(frame.Choice.Chooser) + L(" — выбор", " — your choice"), "decision-title display", card);
                    foreach (var option in frame.Choice.Options)
                    {
                        var o = option;
                        Ui.Button(TrainingMode.OptionName(o), "decision-option strong", () => game.Choose(o), card);
                    }
                }
            }

            bool over = mode == TrainingMode.Mode.FrameOver;
            if (over != !frameOver.ClassListContains("gone"))
            {
                frameOver.Clear();
                frameOver.EnableInClassList("gone", !over);
                if (over)
                {
                    var card = Ui.El("decision-card", frameOver);
                    bool matchOver = match.Over;
                    int winner = matchOver ? match.Winner : frame.Winner;
                    Ui.Text(matchOver ? L("Серия за: ", "Set to: ") + game.Who(winner) : L("Партия за: ", "Frame to: ") + game.Who(winner), "decision-title display", card);
                    Ui.Text(L($"Счёт по партиям {match.Frames(0)}:{match.Frames(1)} (до {match.RaceTo})", $"Frames {match.Frames(0)}:{match.Frames(1)} (race to {match.RaceTo})"),
                        "dialog-text", card);
                    var next = Ui.Button((matchOver ? L("Новая серия", "New set") : L("Следующая партия", "Next frame")) + "  ·  " + Controls.Key(Act.Continue),
                        "btn strong", game.Continue, card);
                    next.style.marginTop = 18;
                }
            }
        }

        // Классические цвета пула: 1–7 сплошные, 9–15 — те же с белым, 8 — чёрный.
        private static readonly Color[] BallColors =
        {
            new Color(0.95f, 0.93f, 0.86f), new Color(0.98f, 0.76f, 0.1f), new Color(0.13f, 0.32f, 0.82f), new Color(0.84f, 0.15f, 0.17f),
            new Color(0.38f, 0.18f, 0.55f), new Color(0.95f, 0.47f, 0.1f), new Color(0.08f, 0.55f, 0.27f), new Color(0.48f, 0.12f, 0.12f),
            new Color(0.06f, 0.06f, 0.07f),
        };

        private static VisualElement MiniBall(VisualElement parent, int number, bool dim, bool large = false)
        {
            var ball = Ui.El(large ? "mini-ball mini-ball-lg" : "mini-ball", parent);
            ball.EnableInClassList("mini-ball--dim", dim);
            bool stripe = number > 8;
            var color = number == 0 ? BallColors[0] : BallColors[stripe ? number - 8 : number];
            ball.style.backgroundColor = stripe ? new Color(0.96f, 0.95f, 0.9f) : color;
            if (stripe) Ui.El("mini-band", ball).style.backgroundColor = color;
            if (large && number > 0)
            {
                var label = Ui.Text(number.ToString(), "mini-number strong", ball);
                label.style.color = number == 1 || number == 9 ? new Color(0.1f, 0.08f, 0.05f) : Color.white;
            }
            return ball;
        }

        // Полка под игроком: в пирамиде — очки до 8 (белые шары), в пуле — шары своей группы, забитые яркие.
        private void Shelves(FrameRules frame)
        {
            for (int i = 0; i < 2; i++)
            {
                string key;
                var balls = new List<(int number, bool dim)>();
                if (frame is FreePyramid pyramid)
                {
                    int score = Mathf.Clamp(pyramid.Score(i), 0, 8);
                    key = "p" + score;
                    for (int k = 0; k < 8; k++) balls.Add((0, k >= score));
                }
                else if (frame is EightBall eight && !eight.OpenTable && eight.GroupOf(i) != Group.None)
                {
                    int from = eight.GroupOf(i) == Group.Solids ? 1 : 9;
                    key = "e" + from;
                    for (int b = from; b < from + 7; b++)
                    {
                        bool down = !frame.Balls[b].InPlay;
                        balls.Add((b, !down));
                        key += down ? "1" : "0";
                    }
                }
                else key = "";
                if (key == shelfShown[i]) continue;
                shelfShown[i] = key;
                shelves[i].Clear();
                shelves[i].EnableInClassList("gone", balls.Count == 0);
                foreach (var (number, dim) in balls) MiniBall(shelves[i], number, dim);
            }
        }

        // Пул: после разбоя на 7 с — какие шары упали.
        private void BreakLine()
        {
            if (game.BreakTime != breakShownAt)
            {
                breakShownAt = game.BreakTime;
                breakToast.Clear();
                bool any = game.BreakBalls.Count > 0 && breakShownAt >= 0;
                breakToast.EnableInClassList("fade--out", !any);
                if (any)
                {
                    Ui.Text(L("С РАЗБОЯ", "ON THE BREAK"), "break-label strong", breakToast);
                    foreach (int b in game.BreakBalls) MiniBall(breakToast, b, false, true);
                }
            }
            if (breakShownAt >= 0 && Time.unscaledTime - breakShownAt > 7f) breakToast.AddToClassList("fade--out");
        }

        // Сколько шаров группы осталось на столе.
        private static int Left(FrameRules frame, Group group)
        {
            int from = group == Group.Solids ? 1 : 9, count = 0;
            for (int b = from; b < from + 7 && b < frame.Balls.Length; b++)
                if (frame.Balls[b].InPlay) count++;
            return count;
        }
    }
}
