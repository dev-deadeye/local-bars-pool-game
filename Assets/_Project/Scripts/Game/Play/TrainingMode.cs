using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LocalBarsPool.Bots;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using UnityEngine;
using UnityEngine.InputSystem;
using static LocalBarsPool.Game.Loc;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Партия по правилам в сцене. Без партии — режим меню: на столе выставлена пирамида, камера облетает зал.
    /// Тренировка (Practice): отмена удара, расстановка шаров руками, смена соперника. Матч с ботом: честная игра,
    /// первым разбивает жребий, в конце — итоги и запись в профиль. Экраны рисует GameUI, здесь — только состояние.
    /// </summary>
    public sealed class TrainingMode : MonoBehaviour
    {
        public enum Mode { Menu, Aim, Rolling, Replay, PlaceCue, PickCue, PickPenalty, Decide, CallPocket, Arrange, FrameOver, BotThink, BotAim, Results, Remote }

        /// <summary>За кого играет бот: второй игрок.</summary>
        public const int BotSeat = 1;
        /// <summary>Сколько бот целится и отводит кий перед ударом, с (быстрый бот — втрое быстрее).</summary>
        private const float BotSettle = 0.8f, BotBack = 0.6f, BotForward = 0.15f;

        [SerializeField] private TableView table;
        [SerializeField] private BallsView ballsView;
        [SerializeField] private AimControl aim;
        [SerializeField] private Wardrobe wardrobe;
        [SerializeField] private SoundBoard sound;

        private MatchSetup setup = new MatchSetup();
        private bool vsBot;
        private BotLevel botLevel = BotLevel.Amateur;

        private Match match;
        private ShotSimulator simulator;
        private CueSpec cueSpec;
        private readonly Stack<(Match match, int cueBall, int streak)> undo = new Stack<(Match, int, int)>();
        private ShotResult current, last;
        private double time;
        private int cueBall, held = -1;
        private ShotCall call;
        private Mode mode = Mode.Menu;
        private Arrow hoverArrow, ballArrow, pocketArrow;
        private CameraMode aimingCamera = CameraMode.Cue;
        private bool cameraForced, shotCameraForced;
        private CameraMode shotCamera;
        private AimGuide guide;
        private ShotSimulator guideSimulator;
        private Bot bot;
        private Task<BotMove> botTask;
        private BotMove botMove;
        private int botGeneration, botTaskGeneration;
        private float botTimer;
        private MatchStats stats;
        private bool paused;

        // Сетевой матч: журнал от хоста, свой удар показывается сразу и сверяется с итогом хоста.
        private OnlineMatch online;
        private bool onlineGame, predicting, onlineEnded;
        private int localSeat, forcedWinner = -1;
        private string onlineTable, judgePrefix = "";
        private float aimSendTimer, predictionWait;
        // Прицел соперника на экране: сглаженный, догоняет пакеты (RemoteView).
        private AimPacket remote;
        private bool remoteSeen;
        /// <summary>Как быстро кий соперника догоняет пакет, 1/с: ~70 мс на 2/3 пути.</summary>
        private const float RemoteFollow = 14f;
        private Vec3 placing = new Vec3(double.NaN, double.NaN, 0);

        /// <summary>Последнее сообщение судьи или игры и когда оно появилось (для плавного исчезновения).</summary>
        public string Message { get; private set; } = "";
        public float MessageTime { get; private set; }

        /// <summary>Пул: прицельные шары, забитые последним разбоем, и когда это было (для всплывающей строки).</summary>
        public IReadOnlyList<int> BreakBalls { get; private set; } = Array.Empty<int>();
        public float BreakTime { get; private set; } = -1;

        public Mode Current => mode;
        public bool InMatch => mode != Mode.Menu && match != null;
        public MatchSetup Setup => setup;
        public bool Practice => setup.Practice;
        /// <summary>Открытая тренировка: бьёшь любым шаром, правил, фолов и счёта нет.</summary>
        public bool Open => setup.Practice && setup.Open;
        public bool VsBot => vsBot;
        public BotLevel BotLevel => botLevel;
        /// <summary>Подсказка прицела — одна настройка на игру: клавиша в партии и переключатель в настройках меняют её же.</summary>
        public bool AimHelp => GameSettings.Current.AimHelp;
        public Match Match => match;
        public FrameRules Frame => match?.Frame;
        public MatchStats Stats => stats;
        public AimControl Aim => aim;
        /// <summary>Сетевой матч и чьё место у этого компьютера (0 — хост, 1 — гость).</summary>
        public bool Online => onlineGame;
        public int LocalSeat => onlineGame ? localSeat : 0;
        public OnlineMatch Net => online;
        /// <summary>Победитель матча; при сдаче или неявке — тот, кто остался (Technical).</summary>
        public int Winner => forcedWinner >= 0 ? forcedWinner : match?.Winner ?? -1;
        public bool Technical => forcedWinner >= 0;

        /// <summary>Открытая тренировка: шаров забито подряд и лучшая серия за сессию.</summary>
        public int Streak { get; private set; }
        public int BestStreak { get; private set; }
        public ShotCall Call => call;
        public bool CanReplay => last != null;
        public TableView Table => table;
        /// <summary>Шары на столе в меню (выставленная пирамида или пул).</summary>
        public IReadOnlyList<BallState> MenuBalls { get; private set; }

        /// <summary>Пауза: шары замирают, ввод выключен, курсор свободен.</summary>
        public bool Paused
        {
            get => paused;
            set
            {
                if (paused == value) return;
                paused = value;
                aim.Interactive = !paused && mode != Mode.Menu;
                if (paused)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else if (mode != Mode.Menu) SetMode(mode);
            }
        }

        private bool Pool => setup.Pool;
        private bool AnyCue => Open || Frame.AnyCueBall;
        private bool MustCall => !Open && Frame.MustCallPocket;

        private void Start()
        {
            aim.Struck += OnStruck;
            hoverArrow = new Arrow(table.transform, "HoverArrow", new Color(1f, 1f, 1f, 0.15f), 0.03f);
            ballArrow = new Arrow(table.transform, "CalledBall", new Color(1f, 0.85f, 0.2f, 0.35f), 0.03f);
            pocketArrow = new Arrow(table.transform, "CalledPocket", new Color(1f, 0.85f, 0.2f, 0.35f), 0.035f);
            ShowMenuTable(GameSettings.Current.BotMatch.Pool);
        }

        // ---------- Меню ----------

        /// <summary>Режим меню: партия закрыта, на столе выставлены шары игры pool или пирамиды, камера облетает зал.</summary>
        public void ShowMenuTable(bool pool)
        {
            botGeneration++;
            match = null;
            onlineGame = predicting = onlineEnded = false;
            online = null;
            forcedWinner = -1;
            onlineTable = null;
            mode = Mode.Menu;
            paused = false;
            guide?.Hide();
            aim.Stop();
            aim.Interactive = false;
            hoverArrow?.Hide();
            ballArrow?.Hide();
            pocketArrow?.Hide();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            string size = table.Spec != null ? table.Spec.Id : "";
            table.TableId = pool ? (size.StartsWith("pool") ? size : "pool-9ft") : (size.StartsWith("pyramid") ? size : "pyramid-12ft");
            var preview = new Match(pool ? GameKind.EightBallWpa : GameKind.FreePyramid, table.Spec, 1, 0, 1);
            ballsView.Build(16, table.Spec.BallRadius);
            wardrobe.Apply();
            MenuBalls = preview.Frame.Balls;
            ballsView.Show(MenuBalls);
            ballsView.ClearMarks();
            aim.Watch(table.Spec, MenuBalls, MenuBalls[0].Position);
            aim.Cameras.Mode = CameraMode.Showcase;
        }

        /// <summary>Выйти из партии в меню (ход бота, если он думал, выбрасываем).</summary>
        public void Quit() => ShowMenuTable(Pool);

        // ---------- Партия ----------

        public void Begin(MatchSetup choice)
        {
            setup = choice.Copy();
            vsBot = setup.VsBot;
            botLevel = setup.Level;
            paused = false;
            Streak = BestStreak = 0;
            NewMatch();
            aim.Cameras.Arrive();
        }

        /// <summary>
        /// Сетевой матч по первому действию журнала (Start): стол, игра, жребий и зерно расстановки — как у хоста.
        /// </summary>
        public void BeginOnline(OnlineMatch net)
        {
            if (!net.TryNext(out var start, out _) || start.Type != MatchActionType.Start) return;
            online = net;
            onlineGame = true;
            onlineEnded = predicting = false;
            forcedWinner = -1;
            localSeat = net.LocalSeat;
            onlineTable = start.TableId;
            setup = new MatchSetup { Kind = start.Kind, RaceTo = start.RaceTo, Practice = false, VsBot = false, Open = false };
            vsBot = false;
            paused = false;
            Streak = BestStreak = 0;
            NewMatch(start.Breaker, start.Seed);
            aim.Cameras.Arrive();
        }

        /// <summary>Тот же матч заново.</summary>
        public void Rematch()
        {
            paused = false;
            Streak = 0;
            NewMatch();
        }

        private void NewMatch(int? breakerOverride = null, uint? seedOverride = null)
        {
            botGeneration++;
            table.TableId = onlineTable ?? setup.TableId;
            var spec = table.Spec;
            simulator = new ShotSimulator(spec, Pool ? PhysicsParams.Pool : PhysicsParams.Pyramid);
            guideSimulator = new ShotSimulator(spec, Pool ? PhysicsParams.Pool : PhysicsParams.Pyramid);
            cueSpec = Pool ? CueSpec.Pool : CueSpec.Pyramid;
            guide ??= new AimGuide(table.transform, spec.BallRadius);
            NewBot();
            // В матче с ботом первым разбивает жребий.
            int breaker = breakerOverride ?? (Practice ? 0 : new System.Random().Next(2));
            match = new Match(setup.Kind, spec, Open ? 1 : Mathf.Clamp(setup.RaceTo, 1, 15), breaker, seedOverride ?? (uint)Environment.TickCount);
            stats = new MatchStats();
            BreakBalls = Array.Empty<int>();
            BreakTime = -1;
            aim.Cameras.Mode = CameraMode.Cue;
            undo.Clear();
            last = null;
            ballsView.Build(16, spec.BallRadius);
            wardrobe.Apply();
            cueBall = 0;
            Say(Open ? L("Открытая тренировка: бей любым шаром, правил нет.", "Open practice: shoot any ball, no rules.")
                : breaker == LocalSeat ? L("Разбой твой.", "Your break.") : Who(breaker) + L(" разбивает.", " breaks."));
            StartTurn();
        }

        private void Say(string text)
        {
            Message = text ?? "";
            MessageTime = Time.unscaledTime;
        }

        // Что делать дальше по состоянию партии.
        private void StartTurn()
        {
            aim.Stop();
            ballsView.Show(Frame.Balls);
            ballsView.ClearMarks();
            call = null;
            hoverArrow.Hide();
            ballArrow.Hide();
            pocketArrow.Hide();
            if (shotCameraForced)
            {
                aim.Cameras.Mode = shotCamera;
                shotCameraForced = false;
            }
            if (Frame.Over) { SetMode(Mode.FrameOver); return; }
            if (onlineGame && MatchLog.Actor(Frame) != localSeat)
            {
                remoteSeen = false;
                SetMode(Mode.Remote);
                return;
            }
            if (BotActs)
            {
                BeginBot();
                return;
            }
            if (Frame.Choice != null)
            {
                SetMode(Frame.Choice.Kind == ChoiceKind.PenaltyBall ? Mode.PickPenalty : Mode.Decide);
                return;
            }
            // Биток в руке (открытая тренировка пула после залёта битка) — ставим именно его, другой не подбираем.
            if (!AnyCue || (!Frame.Balls[cueBall].InPlay && Frame.Placement == CueBallPlacement.None)) cueBall = FirstCueBall();
            aim.CentreSpin();
            call = new ShotCall(cueBall);
            SetMode(Frame.Placement != CueBallPlacement.None ? Mode.PlaceCue : Ready());
        }

        // После расстановки битка: если нужен заказ, сразу на экран заказа.
        private Mode Ready() => MustCall && call.Pocket < 0 ? Mode.CallPocket : Mode.Aim;

        private int FirstCueBall()
        {
            int preferred = Frame.DefaultCueBall;
            if (Frame.Balls[preferred].InPlay) return preferred;
            for (int i = 0; i < Frame.Balls.Length; i++)
                if (Frame.Balls[i].InPlay) return i;
            return preferred;
        }

        private void SetMode(Mode next)
        {
            mode = next;
            guide.Hide();
            aim.Interactive = !paused && mode != Mode.Results;
            bool aiming = mode == Mode.Aim;
            // Кликать по столу удобнее сверху: камера сама уходит наверх и потом возвращается.
            // Заказ и выбор битка — из любой камеры (1/2/3), остальное удобнее сверху.
            bool clicking = mode == Mode.PlaceCue || mode == Mode.PickPenalty || mode == Mode.Arrange || mode == Mode.Decide;
            if (clicking && !cameraForced)
            {
                aimingCamera = aim.Cameras.Mode;
                aim.Cameras.Mode = CameraMode.Top;
                cameraForced = true;
            }
            else if (!clicking && cameraForced)
            {
                aim.Cameras.Mode = aimingCamera;
                cameraForced = false;
            }
            if (!aiming && mode != Mode.Rolling && mode != Mode.Replay) aim.Watch(Frame.Spec, Frame.Balls, Frame.Balls[cueBall].Position);
            bool locked = !paused && (aiming || mode == Mode.Rolling || mode == Mode.Replay);
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
            if (aiming)
            {
                aim.Begin(Frame.Spec, Frame.Balls, cueBall, Pool ? 8.5 : 7.0);
                aim.Blocked = MustCall && (call == null || call.Pocket < 0)
                    ? L("Сначала закажи лузу: ", "Call a pocket first: ") + Controls.Key(Act.CallPocket) : null;
            }
        }

        // Удар игрока. С подсказкой биток с винтом приходит ровно в призрак: игрок целится по ней, а не угадывает снос.
        private void OnStruck(ShotParams shot) =>
            Strike(AimHelp ? AimPreview.Steer(simulator, Frame.Balls, cueBall, shot, cueSpec, aim.Heading) : shot);

        private void Strike(ShotParams shot)
        {
            // Ход уже ушёл (время вышло, пока бил) — удар не в счёт.
            if (onlineGame && (onlineEnded || MatchLog.Actor(Frame) != localSeat)) return;
            if (onlineGame)
            {
                online.Submit(new MatchAction
                {
                    Type = MatchActionType.Shot, CueBall = cueBall, Shot = shot,
                    CallBall = call?.Ball ?? -1, CallPocket = call?.Pocket ?? -1, Safety = call?.Safety ?? false,
                });
                // Хост засудит сразу; гость показывает свой удар, не дожидаясь хоста, и потом подменяет его итогом хоста.
                if (online.IsHost)
                {
                    aim.Stop();
                    SetMode(Mode.Remote);
                    return;
                }
                predicting = true;
                predictionWait = 0;
            }
            else undo.Push((match.Snapshot(), cueBall, Streak));
            Roll(simulator.Simulate(Frame.Balls, cueBall, shot, cueSpec));
        }

        // Шары покатились: показ удара от начала.
        private void Roll(ShotResult shot)
        {
            hoverArrow.Hide();
            ballArrow.Hide();
            pocketArrow.Hide();
            current = shot;
            time = 0;
            Say(current.Miscue ? L("Кикс!", "Miscue!") : "");
            // Камера после удара: следит за битком (как было), сверху на весь стол или стоит на месте.
            if (GameSettings.Current.AfterShot == 1 && !shotCameraForced)
            {
                shotCamera = aim.Cameras.Mode;
                aim.Cameras.Mode = CameraMode.Top;
                shotCameraForced = true;
            }
            SetMode(Mode.Rolling);
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || match == null || mode == Mode.Menu || paused) return;
            float dt = Time.deltaTime;
            if (onlineGame)
            {
                PumpOnline();
                if (mode == Mode.Results) return;
            }

            if (mode == Mode.Rolling || mode == Mode.Replay)
            {
                var shot = mode == Mode.Rolling ? current : last;
                double speed = (mode == Mode.Replay ? 0.3 : 1) * (Controls.Held(Act.FastForward) ? 8 : 1);
                time += dt * speed;
                ballsView.Play(shot, time, dt * (float)speed);
                if (sound != null) sound.Hear(shot, time);
                if (GameSettings.Current.AfterShot != 2)
                    aim.Focus = shot.Sample(mode == Mode.Rolling ? cueBall : FirstMoving(shot), time).Position;
                // Вылетевший шар успевает долететь до пола.
                if (time >= shot.Duration + BallsView.Extra(shot))
                {
                    // Итог хоста ещё не пришёл — шары стоят, ждём. Хост удар не принял (3 с тишины) — назад к позиции хоста.
                    if (mode == Mode.Rolling && predicting)
                    {
                        predictionWait += Time.unscaledDeltaTime;
                        if (predictionWait < 3) return;
                        predicting = false;
                        Say(L("Удар не засчитан: ход уже перешёл.", "The shot didn't count: the turn had already passed."));
                        StartTurn();
                        return;
                    }
                    if (mode == Mode.Rolling) Judge();
                    else StartTurn();
                }
                return;
            }

            // Курсор отпустили (Alt+Tab): клик возвращает прицел.
            if (mode == Mode.Aim && Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame) SetMode(Mode.Aim);

            if (Practice && Controls.Pressed(Act.Undo) && undo.Count > 0) Undo();
            if (Controls.Pressed(Act.Replay) && last != null && mode != Mode.Arrange && mode != Mode.Results && mode != Mode.FrameOver)
            {
                time = 0;
                SetMode(Mode.Replay);
                return;
            }
            if (Practice && Controls.Pressed(Act.Arrange)) ToggleArrange();
            if (Practice && !Open && Controls.Pressed(Act.Opponent)) CycleOpponent();
            if (mode == Mode.BotThink) BotThinking();
            else if (mode == Mode.BotAim) BotAiming(dt);
            else if (mode == Mode.Remote) RemoteView(dt);
            if (onlineGame) SendAim(dt);
            if (Controls.Pressed(Act.AimHelp))
            {
                GameSettings.Current.AimHelp = !GameSettings.Current.AimHelp;
                GameSettings.Current.Save();
                Say(AimHelp ? L("Подсказка прицела включена.", "Aim guide on.") : L("Подсказка прицела выключена.", "Aim guide off."));
            }
            if (Controls.Pressed(Act.Continue) && mode == Mode.FrameOver) Continue();
            if (Controls.Pressed(Act.OtherCueBall) && AnyCue && (mode == Mode.Aim || mode == Mode.PickCue))
                SetMode(mode == Mode.PickCue ? Mode.Aim : Mode.PickCue);
            if (!Open && Controls.Pressed(Act.CallPocket) && !Frame.IsBreak && Frame.Choice == null && mode == Mode.Aim)
            {
                call = new ShotCall(cueBall);
                ballArrow.Hide();
                pocketArrow.Hide();
                SetMode(Mode.CallPocket);
            }
            if (Controls.Pressed(Act.MoveCueBall) && Frame.Placement != CueBallPlacement.None && mode == Mode.Aim) SetMode(Mode.PlaceCue);

            hoverArrow.Hide();
            ballArrow.Bob();
            pocketArrow.Bob();
            switch (mode)
            {
                case Mode.PlaceCue: PlaceCue(mouse); break;
                case Mode.PickCue: PickCue(mouse); break;
                case Mode.PickPenalty: PickPenalty(mouse); break;
                case Mode.CallPocket: CallPocket(mouse); break;
                case Mode.Arrange: Arrange(mouse); break;
            }
        }

        // Подсказка после Update прицела, чтобы не отставать на кадр.
        private void LateUpdate()
        {
            if (match == null || guide == null) return;
            if (mode != Mode.Aim || paused || !aim.Aiming || !AimHelp)
            {
                guide.Hide();
                return;
            }
            guide.Track(guideSimulator, Frame.Balls, cueBall, aim.Heading, cueSpec);
            guide.Fit(aim.Cameras.View, PhysicsSpace.ToUnity(Frame.Balls[cueBall].Position));
        }

        private static int FirstMoving(ShotResult shot)
        {
            foreach (var e in shot.Events)
                if (e.Type == ShotEventType.CueStrike) return e.Ball;
            return 0;
        }

        private void Judge()
        {
            if (Open)
            {
                OpenShot();
                return;
            }
            last = current;
            int shooter = Frame.Shooter;
            if (Frame.IsBreak && Pool)
            {
                var down = new List<int>();
                foreach (var e in current.Events)
                    if (e.Type == ShotEventType.Pocketed && e.Ball > 0 && !down.Contains(e.Ball)) down.Add(e.Ball);
                down.Sort();
                BreakBalls = down;
                BreakTime = Time.unscaledTime;
            }
            var verdict = Frame.Judge(current, call ?? new ShotCall(cueBall));
            stats.Record(shooter, verdict, Frame.Shooter);
            if (sound != null) sound.Verdict(verdict.Scored.Count, verdict.Foul);
            Say(judgePrefix + (current.Miscue ? L("Кикс! ", "Miscue! ") : "") + Loc.Rules(verdict.Message));
            judgePrefix = "";
            StartTurn();
        }

        // Открытая тренировка: шары остаются там, где остановились, судьи нет. Биток пула в лузе — в руку куда угодно;
        // стол опустел — новая расстановка.
        private void OpenShot()
        {
            last = current;
            var balls = new BallState[current.FinalStates.Count];
            for (int i = 0; i < balls.Length; i++) balls[i] = current.FinalStates[i];
            int potted = 0;
            foreach (var e in current.Events)
                if (e.Type == ShotEventType.Pocketed) potted++;
            // Серия: забитые подряд. Промах или упавший битый шар (биток) — с нуля.
            // Разбой — лотерея: серию не сбивает, а забитое с него прибавляется.
            int struck = FirstMoving(current);
            bool struckDown = !balls[struck].InPlay;
            int others = Math.Max(0, struckDown ? potted - 1 : potted);
            Streak = Frame.IsBreak ? Streak + others : struckDown || others == 0 ? 0 : Streak + others;
            BestStreak = Math.Max(BestStreak, Streak);
            int left = 0;
            for (int i = Pool ? 1 : 0; i < balls.Length; i++)
                if (balls[i].InPlay) left++;
            if (left <= (Pool ? 0 : 1))
            {
                Say(L("Стол пуст — новая расстановка.", "Table cleared — racking again."));
                NewMatch();
                return;
            }
            bool scratch = Pool && !balls[0].InPlay;
            Frame.Arrange(balls, scratch ? CueBallPlacement.Anywhere : CueBallPlacement.None);
            if (scratch) cueBall = 0;
            if (sound != null) sound.Verdict(potted, false);
            Say((current.Miscue ? L("Кикс! ", "Miscue! ") : "") + (scratch ? L("Биток в лузе — поставь его рукой.", "Cue ball down — place it by hand.")
                : potted > 0 ? L($"Забито: {potted}.", $"Pocketed: {potted}.") : ""));
            StartTurn();
        }

        private void Undo()
        {
            var (snapshot, ball, streak) = undo.Pop();
            match = snapshot;
            cueBall = ball;
            Streak = streak;
            Say(L("Удар отменён.", "Shot undone."));
            StartTurn();
        }

        /// <summary>Партия окончена: следующая партия или итоги матча.</summary>
        public void Continue()
        {
            if (mode != Mode.FrameOver) return;
            if (onlineGame)
            {
                online.Submit(new MatchAction { Type = MatchActionType.NextFrame });
                return;
            }
            if (match.Over)
            {
                if (Practice) NewMatch();
                return;
            }
            match.NextFrame();
            undo.Clear();
            if (match.Over)
            {
                FinishMatch();
                return;
            }
            Say(L($"Новая партия. Матч {match.Frames(0)}:{match.Frames(1)}.", $"New frame. Match {match.Frames(0)}:{match.Frames(1)}."));
            StartTurn();
        }

        private void FinishMatch()
        {
            if (Practice)
            {
                SetMode(Mode.FrameOver);
                return;
            }
            if (vsBot)
            {
                GameSettings.Current.Stats.Record(botLevel, match.Winner != BotSeat);
                GameSettings.Current.Save();
            }
            if (onlineGame) EndOnline(match.Winner, false);
            aim.Stop();
            aim.Cameras.Mode = CameraMode.Showcase;
            SetMode(Mode.Results);
        }

        /// <summary>Решение после фола или разбоя (кнопки игрового интерфейса).</summary>
        public void Choose(ChoiceOption option)
        {
            if (mode != Mode.Decide || Frame.Choice == null) return;
            if (onlineGame)
            {
                online.Submit(new MatchAction { Type = MatchActionType.Choose, Option = option });
                SetMode(Mode.Remote);
                return;
            }
            Frame.Choose(option);
            StartTurn();
        }

        // ---------- Мышь по столу ----------

        private bool PointOnTable(Mouse mouse, out Vec3 point)
        {
            var ray = aim.Cameras.View.ScreenPointToRay(mouse.position.ReadValue());
            var plane = new Plane(table.transform.up, table.transform.TransformPoint(new Vector3(0, (float)Frame.Spec.BallRadius, 0)));
            point = default;
            if (!plane.Raycast(ray, out float distance)) return false;
            point = PhysicsSpace.ToPhysics(table.transform.InverseTransformPoint(ray.GetPoint(distance)));
            return true;
        }

        // Шар под курсором: луч из камеры пересекает шар в любой видимой точке (с небольшим запасом), берём ближний.
        private int BallUnder(Mouse mouse)
        {
            var ray = aim.Cameras.View.ScreenPointToRay(mouse.position.ReadValue());
            var origin = table.transform.InverseTransformPoint(ray.origin);
            var direction = table.transform.InverseTransformDirection(ray.direction).normalized;
            float radius = (float)Frame.Spec.BallRadius * 1.15f;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Frame.Balls.Length; i++)
            {
                if (!Frame.Balls[i].InPlay) continue;
                var centre = PhysicsSpace.ToUnity(Frame.Balls[i].Position);
                float along = Vector3.Dot(centre - origin, direction);
                if (along <= 0) continue;
                float miss = (origin + direction * along - centre).sqrMagnitude;
                if (miss > radius * radius) continue;
                float hit = along - Mathf.Sqrt(radius * radius - miss);
                if (hit < bestDistance)
                {
                    bestDistance = hit;
                    best = i;
                }
            }
            return best;
        }

        // Биток в руке ходит только по разрешённой зоне: упирается в её границы и в соседние шары.
        private void PlaceCue(Mouse mouse)
        {
            if (!PointOnTable(mouse, out var p)) return;
            var at = Frame.NearestPlace(cueBall, p.X, p.Y, true);
            if (double.IsNaN(at.X)) return;
            var balls = (BallState[])Frame.Balls.Clone();
            balls[cueBall] = BallState.AtRest(at.X, at.Y, Frame.Spec.BallRadius);
            ballsView.Show(balls);
            placing = at;
            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (onlineGame)
            {
                online.Submit(new MatchAction { Type = MatchActionType.Place, CueBall = cueBall, X = at.X, Y = at.Y });
                SetMode(Mode.Remote);
                return;
            }
            Frame.PlaceCueBall(cueBall, at.X, at.Y);
            SetMode(Ready());
        }

        private void PickCue(Mouse mouse)
        {
            int ball = HoverBall(mouse);
            if (!mouse.leftButton.wasPressedThisFrame || ball < 0) return;
            cueBall = ball;
            call = new ShotCall(cueBall);
            aim.Cameras.Blend();
            SetMode(Mode.Aim);
        }

        // Шар под мышью с бледной стрелкой над ним; allowed отсекает шары, которые здесь выбрать нельзя.
        private int HoverBall(Mouse mouse, Func<int, bool> allowed = null)
        {
            int ball = BallUnder(mouse);
            if (ball < 0 || (allowed != null && !allowed(ball))) return -1;
            hoverArrow.Show(BallTip(ball));
            return ball;
        }

        private Vector3 BallTip(int ball) =>
            PhysicsSpace.ToUnity(Frame.Balls[ball].Position) + Vector3.up * (float)(Frame.Spec.BallRadius + 0.01);

        private Vector3 PocketTip(int pocket)
        {
            var drop = Frame.Geometry.Drops[pocket];
            return PhysicsSpace.ToUnity((drop.Start + drop.End) * 0.5 - drop.Normal * 0.04) + Vector3.up * 0.07f;
        }

        private int PocketNear(Vec3 p)
        {
            int pocket = -1;
            double best = 0.3;
            for (int i = 0; i < Frame.Geometry.Drops.Count; i++)
            {
                var drop = Frame.Geometry.Drops[i];
                double d = ((drop.Start + drop.End) * 0.5 - p).Horizontal.Length;
                if (d < best)
                {
                    best = d;
                    pocket = i;
                }
            }
            return pocket;
        }

        private void PickPenalty(Mouse mouse)
        {
            int ball = HoverBall(mouse);
            if (!mouse.leftButton.wasPressedThisFrame || ball < 0) return;
            if (onlineGame)
            {
                online.Submit(new MatchAction { Type = MatchActionType.Penalty, Ball = ball });
                SetMode(Mode.Remote);
                return;
            }
            Frame.ChoosePenaltyBall(ball);
            Say(Who(Frame.Opponent(Frame.Shooter)) + L(" снимает штрафной шар.", " takes a penalty ball."));
            StartTurn();
        }

        private void CallPocket(Mouse mouse)
        {
            if (!PointOnTable(mouse, out var p)) return;
            bool eight = Frame is EightBall e && e.ShootingEight(Frame.Shooter);
            // По WPA сначала шар, потом луза; восьмёрку на последнем шаре называть не нужно.
            if (setup.Kind == GameKind.EightBallWpa && call.Ball < 0 && !eight)
            {
                int ball = HoverBall(mouse, b => Frame is EightBall eb && eb.Callable(Frame.Shooter, b));
                if (mouse.leftButton.wasPressedThisFrame && ball > 0)
                {
                    call.Ball = ball;
                    ballArrow.Show(BallTip(ball));
                }
                return;
            }
            if (eight)
            {
                call.Ball = 8;
                ballArrow.Show(BallTip(8));
            }
            int pocket = PocketNear(p);
            if (pocket < 0) return;
            hoverArrow.Show(PocketTip(pocket));
            if (!mouse.leftButton.wasPressedThisFrame) return;
            call.Pocket = pocket;
            pocketArrow.Show(PocketTip(pocket));
            hoverArrow.Hide();
            SetMode(Mode.Aim);
        }

        private void ToggleArrange()
        {
            if (mode == Mode.Arrange)
            {
                if (held >= 0) ballsView.Mark(held, false);
                held = -1;
                StartTurn();
                return;
            }
            if (mode != Mode.Aim && mode != Mode.PlaceCue) return;
            undo.Push((match.Snapshot(), cueBall, Streak));
            SetMode(Mode.Arrange);
        }

        private void Arrange(Mouse mouse)
        {
            if (!PointOnTable(mouse, out var p)) return;
            if (held < 0)
            {
                int ball = HoverBall(mouse);
                if (mouse.leftButton.wasPressedThisFrame) held = ball;
                return;
            }
            var at = Frame.NearestPlace(held, p.X, p.Y, false);
            if (double.IsNaN(at.X)) return;
            var balls = (BallState[])Frame.Balls.Clone();
            balls[held] = BallState.AtRest(at.X, at.Y, Frame.Spec.BallRadius);
            ballsView.Show(balls);
            if (!mouse.leftButton.wasPressedThisFrame) return;
            Frame.Arrange(balls, Frame.Placement);
            held = -1;
        }

        // ---------- Бот ----------

        private bool BotActs => vsBot && !Frame.Over && (Frame.Choice != null ? Frame.Choice.Chooser : Frame.Shooter) == BotSeat;

        private void NewBot() =>
            bot = new Bot(table.Spec, Pool ? PhysicsParams.Pool : PhysicsParams.Pyramid, cueSpec, Pool ? 8.5 : 7.0, botLevel, Environment.TickCount);

        // Тренировка: человек → бот новичок → любитель → профи → человек.
        private void CycleOpponent()
        {
            if (!vsBot)
            {
                vsBot = true;
                botLevel = BotLevel.Novice;
            }
            else if (botLevel == BotLevel.Pro) vsBot = false;
            else botLevel++;
            NewBot();
            Say(vsBot ? L("Соперник — бот: ", "Opponent: bot, ") + LevelName(botLevel) + "." : L("Соперник — человек: бьёшь за обоих.", "Opponent: human — you shoot for both."));
            if (mode != Mode.Rolling && mode != Mode.Replay && mode != Mode.Arrange) StartTurn();
        }

        // Бот думает в фоне над копией партии; устаревший ответ (после отмены или смены соперника) выбрасываем.
        private void BeginBot()
        {
            SetMode(Mode.BotThink);
            var snapshot = Frame.Snapshot();
            var thinker = bot;
            botTaskGeneration = ++botGeneration;
            botTask = Task.Run(() => thinker.Think(snapshot));
        }

        private void BotThinking()
        {
            if (botTask == null || !botTask.IsCompleted) return;
            var task = botTask;
            botTask = null;
            if (botTaskGeneration != botGeneration) return;
            if (task.IsFaulted)
            {
                Debug.LogException(task.Exception);
                vsBot = false;
                Say(L("Бот сломался, дальше бьёшь за обоих.", "The bot failed, you shoot for both now."));
                StartTurn();
                return;
            }
            var move = task.Result;
            if (Frame.Choice != null)
            {
                if (move.PenaltyBall >= 0)
                {
                    Frame.ChoosePenaltyBall(move.PenaltyBall);
                    Say(L($"Бот снял себе штрафной шар {move.PenaltyBall}.", $"The bot took penalty ball {move.PenaltyBall}."));
                }
                else
                {
                    Frame.Choose(move.Option.Value);
                    Say(L("Бот выбрал: ", "The bot chose: ") + OptionName(move.Option.Value) + ".");
                }
                StartTurn();
                return;
            }
            if (move.Place.HasValue) Frame.PlaceCueBall(move.Call.CueBall, move.Place.Value.X, move.Place.Value.Y);
            ballsView.Show(Frame.Balls);
            cueBall = move.Call.CueBall;
            call = move.Call;
            if (Frame.MustCallPocket && call.Pocket >= 0)
            {
                if (call.Ball >= 0) ballArrow.Show(BallTip(call.Ball));
                pocketArrow.Show(PocketTip(call.Pocket));
            }
            botMove = move;
            botTimer = 0;
            SetMode(Mode.BotAim);
        }

        // Бот прицеливается, отводит кий и бьёт — с ошибкой исполнения своего уровня.
        private void BotAiming(float dt)
        {
            botTimer += dt * (GameSettings.Current.FastBot ? 3 : 1);
            float back = Mathf.Clamp01((botTimer - BotSettle) / BotBack), forward = Mathf.Clamp01((botTimer - BotSettle - BotBack) / BotForward);
            aim.Present(Frame.Spec, Frame.Balls, cueBall, botMove.Shot, 0.18 * back * (1 - forward));
            if (forward < 1) return;
            aim.Stop();
            Strike(bot.Execute(botMove.Shot));
        }

        // ---------- Сетевой матч ----------

        // Журнал хоста по порядку: пока шары катятся, следующее действие ждёт (кроме итога своего удара).
        private void PumpOnline()
        {
            if (onlineEnded) return;
            if (online.HostLost)
            {
                EndOnline(localSeat, true);
                return;
            }
            while (online.Pending > 0)
            {
                if (mode == Mode.Replay) StartTurn();
                if (mode == Mode.Rolling && !predicting) return;
                if (!online.TryNext(out var a, out int behind)) return;
                ApplyOnline(a, behind > 0);
                if (onlineEnded || (mode == Mode.Rolling && !predicting)) return;
            }
        }

        private void ApplyOnline(MatchAction a, bool catchUp)
        {
            if (predicting)
            {
                predicting = false;
                if (a.Type == MatchActionType.Shot && a.Seat == localSeat)
                {
                    // Итог хоста вместо своего расчёта, с того же момента показа.
                    current = ShotRecord.Read(a.Result, simulator.Model);
                    call = a.Call;
                    return;
                }
                // Удар не засчитан (время вышло раньше): позиция — как у хоста.
                ballsView.Show(Frame.Balls);
            }
            switch (a.Type)
            {
                case MatchActionType.Place:
                    Frame.PlaceCueBall(a.CueBall, a.X, a.Y);
                    cueBall = a.CueBall;
                    ballsView.Show(Frame.Balls);
                    if (a.Seat == localSeat) SetMode(Ready());
                    break;
                case MatchActionType.Shot:
                    cueBall = a.CueBall;
                    call = a.Call;
                    var shot = ShotRecord.Read(a.Result, simulator.Model);
                    if (catchUp)
                    {
                        current = shot;
                        Judge();
                    }
                    else
                    {
                        aim.Stop();
                        Roll(shot);
                    }
                    break;
                case MatchActionType.Choose:
                    Frame.Choose(a.Option);
                    Say(Who(a.Seat) + L(" выбрал: ", " chose: ") + OptionName(a.Option) + ".");
                    StartTurn();
                    break;
                case MatchActionType.Penalty:
                    Frame.ChoosePenaltyBall(a.Ball);
                    Say(Who(a.Seat) + L(" снимает штрафной шар.", " takes a penalty ball."));
                    StartTurn();
                    break;
                case MatchActionType.NextFrame:
                    match.NextFrame();
                    if (match.Over)
                    {
                        FinishMatch();
                        return;
                    }
                    Say(L($"Новая партия. Матч {match.Frames(0)}:{match.Frames(1)}.", $"New frame. Match {match.Frames(0)}:{match.Frames(1)}."));
                    StartTurn();
                    break;
                case MatchActionType.Timeout:
                    string late = Who(MatchLog.Actor(Frame)) + L(": время вышло. ", ": out of time. ");
                    if (Frame.Choice != null)
                    {
                        MatchLog.Apply(match, a, simulator.Model);
                        Say(late);
                        StartTurn();
                        break;
                    }
                    cueBall = MatchLog.TimeoutCueBall(Frame);
                    call = new ShotCall(cueBall);
                    current = ShotRecord.Still(simulator.Model, Frame.Balls);
                    judgePrefix = late;
                    Judge();
                    break;
                case MatchActionType.Resign:
                    EndOnline(1 - a.Seat, true);
                    break;
            }
        }

        // Матч окончен: итоги и запись в профиль (онлайн — отдельной строкой).
        private void EndOnline(int winner, bool technical)
        {
            if (onlineEnded) return;
            onlineEnded = true;
            predicting = false;
            online.MarkFinished();
            if (technical) forcedWinner = winner;
            GameSettings.Current.Stats.RecordOnline(winner == localSeat);
            GameSettings.Current.Save();
            if (sound != null) sound.Verdict(winner == localSeat ? 3 : 0, false);
            aim.Stop();
            aim.Cameras.Mode = CameraMode.Showcase;
            SetMode(Mode.Results);
        }

        // Прицел соперника: кий там, где он его держит, или биток в руке под его мышью. Пакеты приходят 20 раз в секунду,
        // а камера за кием едет вместе с ним — поэтому кий не прыгает к каждому пакету, а плавно догоняет его каждый кадр.
        private void RemoteView(float dt)
        {
            if (MatchLog.Actor(Frame) == localSeat || !online.TryAim(out var p)) return;
            int ball = Mathf.Clamp(p.CueBall, 0, Frame.Balls.Length - 1);
            if (!remoteSeen || p.Kind != remote.Kind || p.CueBall != remote.CueBall)
            {
                remote = p;
                remoteSeen = true;
            }
            else
            {
                float k = 1 - Mathf.Exp(-dt * RemoteFollow);
                remote.Heading += Mathf.DeltaAngle(remote.Heading * Mathf.Rad2Deg, p.Heading * Mathf.Rad2Deg) * Mathf.Deg2Rad * k;
                remote.Elevation = Mathf.Lerp(remote.Elevation, p.Elevation, k);
                remote.Side = Mathf.Lerp(remote.Side, p.Side, k);
                remote.Height = Mathf.Lerp(remote.Height, p.Height, k);
                remote.Pull = Mathf.Lerp(remote.Pull, p.Pull, k);
                remote.X = Mathf.Lerp(remote.X, p.X, k);
                remote.Y = Mathf.Lerp(remote.Y, p.Y, k);
            }
            if (remote.Kind == AimPacket.Placing)
            {
                var balls = (BallState[])Frame.Balls.Clone();
                balls[ball] = BallState.AtRest(remote.X, remote.Y, Frame.Spec.BallRadius);
                ballsView.Show(balls);
                return;
            }
            if (remote.Kind != AimPacket.Aiming || !Frame.Balls[ball].InPlay) return;
            ballsView.Show(Frame.Balls);
            aim.Present(Frame.Spec, Frame.Balls, ball, new ShotParams(remote.Heading, remote.Elevation, remote.Side, remote.Height, 0), remote.Pull);
        }

        // Свой прицел сопернику — 20 раз в секунду (пакет ~40 байт, теряться может).
        private void SendAim(float dt)
        {
            aimSendTimer -= dt;
            if (aimSendTimer > 0) return;
            aimSendTimer = 0.05f;
            if (mode == Mode.Aim && aim.Aiming)
            {
                double side = aim.Side;
                online.SendAim(new AimPacket
                {
                    Kind = AimPacket.Aiming,
                    CueBall = (sbyte)cueBall,
                    Heading = (float)ShotParams.PivotHeading(aim.Heading, side, Frame.Spec.BallRadius),
                    Elevation = (float)aim.Elevation,
                    Side = (float)side,
                    Height = (float)aim.Height,
                    Pull = aim.Pull * 0.3f,
                });
            }
            else if (mode == Mode.PlaceCue && !double.IsNaN(placing.X))
                online.SendAim(new AimPacket { Kind = AimPacket.Placing, CueBall = (sbyte)cueBall, X = (float)placing.X, Y = (float)placing.Y });
        }

        // ---------- Имена и подписи ----------

        /// <summary>Имя игрока за столом: в матче с ботом — твоё и «Бот», иначе твоё и «Игрок 2».</summary>
        public string Who(int player) =>
            onlineGame ? online.Name(player)
            : player == 0 ? GameSettings.Current.Name
            : vsBot ? L("Бот", "Bot")
            : L("Игрок 2", "Player 2");

        public static string LevelName(BotLevel level) =>
            level == BotLevel.Novice ? L("новичок", "novice") : level == BotLevel.Amateur ? L("любитель", "amateur") : L("профи", "pro");

        public static string KindName(GameKind kind) =>
            kind == GameKind.FreePyramid ? L("Русский бильярд", "Russian billiards")
            : kind == GameKind.EightBallWpa ? L("8-ball: заказ всех шаров", "8-ball: call every shot")
            : kind == GameKind.EightBallApa ? L("8-ball без заказа", "8-ball: no calls")
            : L("8-ball: заказ восьмёрки", "8-ball: call the 8");

        public static string GroupName(Group g) => g == Group.Solids ? L("сплошные", "solids") : g == Group.Stripes ? L("полосатые", "stripes") : "—";

        public static string OptionName(ChoiceOption o)
        {
            switch (o)
            {
                case ChoiceOption.Shoot: return L("Бить самому", "Shoot");
                case ChoiceOption.Pass: return L("Отдать удар нарушителю", "Pass the shot back");
                case ChoiceOption.AcceptAndShoot: return L("Принять позицию и бить", "Accept the table and shoot");
                case ChoiceOption.AcceptAndPass: return L("Принять позицию и отдать удар", "Accept and pass the shot");
                case ChoiceOption.RerackAndBreak: return L("Расставить заново и разбить самому", "Re-rack and break");
                case ChoiceOption.RerackAndPassBreak: return L("Расставить заново и отдать разбой", "Re-rack and let them break");
                case ChoiceOption.SpotEightAndShoot: return L("Выставить восьмёрку и играть", "Spot the 8 and shoot");
                case ChoiceOption.Rebreak: return L("Разбить заново", "Re-break");
                case ChoiceOption.BallInHandBehindHeadString: return L("Биток в руку за линию дома", "Ball in hand behind the head string");
                default: return o.ToString();
            }
        }

        /// <summary>Что сейчас делать — одна строка для игрового интерфейса (пусто — подсказка не нужна).</summary>
        public string Prompt()
        {
            switch (mode)
            {
                case Mode.PlaceCue:
                    return Frame.Placement == CueBallPlacement.Anywhere ? L("Биток в руке: веди мышью и кликни, чтобы поставить", "Ball in hand: move the mouse and click to place it")
                        : Frame.Placement == CueBallPlacement.House ? L("Биток в руке: ставь в дом — левее линии", "Ball in hand: place it in the house, left of the line")
                        : L("Биток в руке: ставь за линию дома", "Ball in hand: place it behind the head string");
                case Mode.PickCue: return L("Кликни шар, которым будешь бить", "Click the ball you will shoot with");
                case Mode.PickPenalty: return Who(Frame.Choice.Chooser) + L(": кликни шар, который снимаешь себе", ": click the ball to take as a penalty");
                case Mode.CallPocket:
                    return setup.Kind == GameKind.EightBallWpa && call.Ball < 0 ? L("Заказ: кликни шар, потом лузу", "Call: click a ball, then a pocket")
                        : L("Заказ: кликни лузу", "Call: click a pocket");
                case Mode.Arrange: return L("Расстановка: клик — взять шар, клик — поставить", "Arrange: click a ball to pick it up, click to drop it");
                case Mode.Decide: return Who(Frame.Choice.Chooser) + L(" выбирает", " chooses");
                case Mode.Replay: return L("Повтор ×0,3", "Replay ×0.3");
                case Mode.BotThink: return L("Бот думает", "The bot is thinking");
                case Mode.BotAim: return L("Бот бьёт", "The bot is shooting");
                case Mode.Remote:
                    if (MatchLog.Actor(Frame) == localSeat) return L("Отправляем ход", "Sending the move");
                    if (Frame.Choice != null) return Who(Frame.Choice.Chooser) + L(" выбирает", " is choosing");
                    return online.TryAim(out var seen) && seen.Kind == AimPacket.Placing
                        ? Who(Frame.Shooter) + L(" ставит биток", " is placing the cue ball")
                        : Who(Frame.Shooter) + L(" целится", " is aiming");
                case Mode.Aim:
                    if (!string.IsNullOrEmpty(aim.Blocked)) return aim.Blocked;
                    if (call != null && call.Pocket >= 0)
                        return L("Заказ: ", "Called: ") + (call.Ball >= 0 ? L($"шар {call.Ball}, ", $"ball {call.Ball}, ") : "") + L($"луза {call.Pocket + 1}", $"pocket {call.Pocket + 1}");
                    return "";
                default: return "";
            }
        }

        /// <summary>Клавиши, полезные прямо сейчас: (действие, подпись).</summary>
        public List<(Act act, string label)> Keys()
        {
            var keys = new List<(Act, string)>();
            if (mode == Mode.Aim)
            {
                if (AnyCue) keys.Add((Act.OtherCueBall, L("другой биток", "cue ball")));
                if (MustCall || (!Open && setup.Kind == GameKind.EightBallWpa)) keys.Add((Act.CallPocket, L("заказ", "call")));
                if (Frame.Placement != CueBallPlacement.None) keys.Add((Act.MoveCueBall, L("переставить биток", "move cue ball")));
                keys.Add((Act.AimHelp, AimHelp ? L("подсказка вкл", "guide on") : L("подсказка выкл", "guide off")));
            }
            if (mode == Mode.Rolling || mode == Mode.Replay) keys.Add((Act.FastForward, L("быстрее", "faster")));
            if (last != null && mode != Mode.Rolling && mode != Mode.Replay && mode != Mode.FrameOver) keys.Add((Act.Replay, L("повтор", "replay")));
            if (Practice && mode != Mode.Rolling && mode != Mode.Replay && mode != Mode.FrameOver)
            {
                if (undo.Count > 0) keys.Add((Act.Undo, L("отмена", "undo")));
                if (mode == Mode.Aim || mode == Mode.PlaceCue || mode == Mode.Arrange) keys.Add((Act.Arrange, mode == Mode.Arrange ? L("готово", "done") : L("расстановка", "arrange")));
                if (!Open) keys.Add((Act.Opponent, L("соперник", "opponent")));
            }
            if (onlineGame) keys.Add((Act.Chat, L("чат", "chat")));
            keys.Add((Act.Pause, L("пауза", "pause")));
            return keys;
        }
    }
}
