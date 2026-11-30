using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;
using Unity.Collections;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using static LocalBarsPool.Game.Loc;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Сетевой матч один на один по коду комнаты. Хост создаёт комнату (Relay), гость входит по коду.
    /// Матч — журнал действий: хост проверяет заявки, считает удары, судит и рассылает журнал; оба показывают его
    /// по порядку (TrainingMode). Таймер хода, ожидание отключившегося 60 с с технической победой, прицел и чат.
    /// </summary>
    public sealed class OnlineMatch : MonoBehaviour
    {
        public enum Phase { Idle, Connecting, Waiting, Playing }

        /// <summary>Сколько ждать отключившегося соперника, с.</summary>
        public const float ReconnectWindow = 60;
        /// <summary>Пауза между партиями, если никто не нажал «Дальше», с.</summary>
        private const float NextFrameDelay = 6;
        /// <summary>Запас на показ удара и вылет шара, прежде чем пойдёт время хода, с.</summary>
        private const float ShowSlack = 2.5f;
        private const ulong NoClient = ulong.MaxValue;
        /// <summary>
        /// Пакет NGO, байт. Стандартные 1296 вместе с заголовками Relay и DTLS не проходят: надёжный поток с длинным
        /// сообщением (удар — ~10 КБ) встаёт, пока соединение не отвалится по таймауту. 1000 проходят.
        /// </summary>
        private const int RelayMtu = 1000;

        [SerializeField] private OnlineTable tablePrefab;

        public static OnlineMatch Current { get; private set; }

        public Phase State { get; private set; }
        /// <summary>Что сказать игроку в окне онлайна: ход подключения или ошибка.</summary>
        public string Status { get; private set; } = "";
        public bool Failed { get; private set; }
        public string Code { get; private set; } = "";
        public bool IsHost { get; private set; }
        public int LocalSeat => IsHost ? 0 : 1;
        public MatchAction StartAction => actions.Count > 0 ? actions[0] : null;
        /// <summary>Матч решён (сдача, неявка или последняя партия): таймеры стоят.</summary>
        public bool Finished { get; private set; }
        /// <summary>Связь с соперником пропала: с какого момента (realtime), −1 — всё в порядке.</summary>
        public float AwaySince { get; private set; } = -1;
        /// <summary>Гость не дождался хоста: техническая победа ему без судьи.</summary>
        public bool HostLost { get; private set; }
        public readonly List<(int seat, string text, float time)> Chat = new List<(int, string, float)>();

        private readonly List<MatchAction> actions = new List<MatchAction>();
        private readonly List<byte[]> raw = new List<byte[]>();
        private int presented;
        private ISession session;
        private string sessionId = "";
        private OnlineTable table;
        private NetworkManager network;
        private ulong guest = NoClient;
        private string guestName = "";
        private MatchSetup hostSetup;
        private int turnSeconds;
        private Match authority;
        private ShotSimulator authoritySim;
        private CueSpec authorityCue;
        private double frozenLeft;
        private float nextFrameAt = -1;
        private bool leaving, reconnecting;
        private int aimSequence;
        private AimPacket lastAim;
        private float lastAimTime = -10;

        public bool Busy => State != Phase.Idle;
        public bool Away => AwaySince >= 0;
        public float AwayLeft => Away ? Mathf.Max(0, ReconnectWindow - (Time.realtimeSinceStartup - AwaySince)) : 0;

        /// <summary>Сколько осталось на ход, с; −1 — таймера нет.</summary>
        public double TimeLeft => table != null && table.IsSpawned && table.Deadline.Value > 0 && network != null
            ? Math.Max(0, table.Deadline.Value - network.ServerTime.Time) : -1;

        public string Name(int seat)
        {
            var start = StartAction;
            if (start != null) return seat == 0 ? start.HostName : start.GuestName;
            return seat == LocalSeat ? GameSettings.Current.Name : L("Соперник", "Opponent");
        }

        private void Awake() => Current = this;

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        // ---------- Комната ----------

        /// <summary>Создать комнату: код появится в Code, матч начнётся, когда войдёт гость.</summary>
        public async void Host(MatchSetup setup, int seconds)
        {
            if (Busy) return;
            Reset();
            IsHost = true;
            hostSetup = setup.Copy();
            turnSeconds = Mathf.Max(0, seconds);
            State = Phase.Connecting;
            Status = L("Создаём комнату…", "Creating a room…");
            if (!await SignIn()) return;
            try
            {
                var options = new SessionOptions { MaxPlayers = 2, IsPrivate = true }.WithRelayNetwork();
                session = await MultiplayerService.Instance.CreateSessionAsync(options);
            }
            catch (Exception e)
            {
                Fail(L("Не удалось создать комнату: ", "Could not create a room: ") + Explain(e));
                return;
            }
            // Пока шёл запрос, игрок мог выйти (Idle) — или гость уже успел войти и матч начался (Playing).
            if (!Busy) return;
            Attach();
            Code = session.Code;
            if (State != Phase.Connecting) return;
            State = Phase.Waiting;
            Status = L("Ждём соперника", "Waiting for the opponent");
        }

        /// <summary>Войти в комнату по коду.</summary>
        public async void Join(string code)
        {
            if (Busy) return;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0)
            {
                Status = L("Введи код комнаты.", "Enter the room code.");
                Failed = true;
                return;
            }
            Reset();
            IsHost = false;
            Code = code;
            State = Phase.Connecting;
            Status = L("Подключаемся…", "Connecting…");
            if (!await SignIn()) return;
            try
            {
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            }
            catch (Exception e)
            {
                Fail(L("Не удалось войти: ", "Could not join: ") + Explain(e));
                return;
            }
            // Матч мог начаться раньше, чем вернулся запрос, — подписаться на сеть нужно всё равно.
            if (!Busy) return;
            Attach();
        }

        /// <summary>Выйти: в идущем матче — сдача (соперник побеждает), потом выход из комнаты.</summary>
        public async void Leave()
        {
            if (!Busy) return;
            leaving = true;
            if (State == Phase.Playing && !Finished)
            {
                // Ушёл посреди матча — сдался: соперник побеждает, себе поражение.
                Submit(new MatchAction { Type = MatchActionType.Resign });
                GameSettings.Current.Stats.RecordOnline(false);
                GameSettings.Current.Save();
            }
            var old = session;
            // Сдача должна успеть уйти до разрыва.
            await Task.Delay(300);
            Reset();
            try
            {
                if (old != null) await old.LeaveAsync();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Выход из комнаты: " + e.Message);
            }
            if (network != null && network.IsListening) network.Shutdown();
        }

        private void Fail(string message)
        {
            Reset();
            Status = message;
            Failed = true;
        }

        private void Reset()
        {
            Detach();
            State = Phase.Idle;
            Status = "";
            Failed = false;
            Code = "";
            session = null;
            sessionId = "";
            table = null;
            guest = NoClient;
            guestName = "";
            actions.Clear();
            raw.Clear();
            presented = 0;
            authority = null;
            Finished = false;
            HostLost = false;
            AwaySince = -1;
            nextFrameAt = -1;
            leaving = false;
            reconnecting = false;
            Chat.Clear();
            lastAimTime = -10;
        }

        private static string Explain(Exception e)
        {
            if (e is SessionException s)
                switch (s.Error)
                {
                    case SessionError.SessionNotFound:
                    case SessionError.SessionDeleted: return L("комнаты с таким кодом нет.", "no room with that code.");
                    case SessionError.RateLimitExceeded: return L("слишком часто, попробуй через минуту.", "too many attempts, try again in a minute.");
                }
            if (e is AuthenticationException || e is RequestFailedException) return L("нет связи с сервером.", "no connection to the server.");
            return e.Message;
        }

        // Занятое место профиля держим до выхода из игры.
        private static System.Threading.Mutex profileSlot;

        // Один профиль входа на копию игры: две копии на одном ПК (или виртуальные игроки редактора) — разные игроки,
        // иначе вторая копия войдёт тем же игроком и не попадёт в свою же комнату. Первая запущенная копия — место 0.
        private static string Profile()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-profile") return Clean(args[i + 1]);
            string basis = "p" + ((uint)Application.dataPath.GetHashCode()).ToString("x8");
            for (int slot = 0; slot < 8; slot++)
            {
                var mutex = new System.Threading.Mutex(true, "LocalBarsPool." + basis + "." + slot, out bool mine);
                if (mine)
                {
                    profileSlot = mutex;
                    return slot == 0 ? basis : basis + "_" + slot;
                }
                mutex.Dispose();
            }
            return basis + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        private static string Clean(string name)
        {
            var chars = new System.Text.StringBuilder();
            foreach (char c in name)
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') chars.Append(c);
            return chars.Length == 0 ? "player" : chars.ToString(0, Math.Min(chars.Length, 30));
        }

        private async Task<bool> SignIn()
        {
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync(new InitializationOptions().SetProfile(Profile()));
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
                return Busy;
            }
            catch (Exception e)
            {
                Fail(L("Нет связи с сервером Unity: ", "No connection to Unity services: ") + e.Message);
                return false;
            }
        }

        private void Attach()
        {
            sessionId = session.Id;
            session.RemovedFromSession += OnRemoved;
            session.Deleted += OnRemoved;
            network = NetworkManager.Singleton;
            network.OnServerStarted -= LimitPacket;
            network.OnServerStarted += LimitPacket;
            network.OnClientStarted -= LimitPacket;
            network.OnClientStarted += LimitPacket;
            LimitPacket();
            network.OnClientConnectedCallback -= OnConnected;
            network.OnClientConnectedCallback += OnConnected;
            network.OnClientDisconnectCallback -= OnDisconnected;
            network.OnClientDisconnectCallback += OnDisconnected;
            network.OnClientStopped -= OnStopped;
            network.OnClientStopped += OnStopped;
        }

        private void Detach()
        {
            if (session != null)
            {
                session.RemovedFromSession -= OnRemoved;
                session.Deleted -= OnRemoved;
            }
            if (network == null) return;
            network.OnServerStarted -= LimitPacket;
            network.OnClientStarted -= LimitPacket;
            network.OnClientConnectedCallback -= OnConnected;
            network.OnClientDisconnectCallback -= OnDisconnected;
            network.OnClientStopped -= OnStopped;
        }

        private void LimitPacket()
        {
            if (network != null && network.IsListening) network.MaximumTransmissionUnitSize = RelayMtu;
        }

        // Комнату закрыли (хост вышел) — для гостя это как потеря хоста.
        private void OnRemoved()
        {
            if (!IsHost && !leaving && State == Phase.Playing && !Finished) LoseHost("комната закрыта");
        }

        // ---------- Сетевые события ----------

        public void TableSpawned(OnlineTable spawned)
        {
            table = spawned;
            if (IsHost) return;
            AwaySince = -1;
            reconnecting = false;
            table.HelloRpc(new FixedString64Bytes(Trim(GameSettings.Current.Name, 24)), raw.Count);
        }

        public void TableDespawned(OnlineTable gone)
        {
            if (table == gone) table = null;
        }

        private void OnConnected(ulong client)
        {
            if (!IsHost || client == network.LocalClientId) return;
            // Второго гостя в комнату на двоих не пускаем (Relay и так не даст больше двух).
            if (guest != NoClient && guest != client && !Away) network.DisconnectClient(client);
        }

        private void OnDisconnected(ulong client)
        {
            if (!IsHost || client != guest || Finished || leaving) return;
            if (State == Phase.Waiting)
            {
                guest = NoClient;
                return;
            }
            AwaySince = Time.realtimeSinceStartup;
            // Время хода стоит, пока соперника нет.
            frozenLeft = table != null && table.Deadline.Value > 0 ? Math.Max(1, table.Deadline.Value - network.ServerTime.Time) : 0;
            if (table != null) table.Deadline.Value = 0;
        }

        private void OnStopped(bool wasHost)
        {
            if (IsHost || leaving || State != Phase.Playing || Finished) return;
            LoseHost("сеть остановлена: " + network.DisconnectReason);
        }

        private void LoseHost(string why)
        {
            if (Away) return;
            Debug.LogWarning("Связь с хостом потеряна: " + why);
            AwaySince = Time.realtimeSinceStartup;
            table = null;
            Reconnect();
        }

        // Гость переподключается. Сеть сессии клиент сам не перезапускает, поэтому выходим из комнаты и входим снова
        // по коду: хост держит место 60 с и дошлёт пропущенный хвост журнала (Hello с числом известных действий).
        private async void Reconnect()
        {
            if (reconnecting) return;
            reconnecting = true;
            await Task.Delay(1500);
            while (reconnecting && Away && !leaving && AwayLeft > 0)
            {
                try
                {
                    var old = session;
                    Detach();
                    if (network != null && network.IsListening) network.Shutdown();
                    try
                    {
                        if (old != null) await old.LeaveAsync();
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("Выход из старой комнаты: " + e.Message);
                    }
                    await Task.Delay(500);
                    session = await MultiplayerService.Instance.JoinSessionByCodeAsync(Code);
                    Attach();
                    break;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Переподключение: " + e.Message);
                }
                await Task.Delay(4000);
            }
            reconnecting = false;
        }

        public void OnHello(ulong sender, string name, int known)
        {
            if (!IsHost || Finished) return;
            if (guest != NoClient && guest != sender && !Away)
            {
                network.DisconnectClient(sender);
                return;
            }
            guest = sender;
            guestName = Trim(name, 24);
            if (actions.Count == 0)
            {
                StartMatch();
                return;
            }
            if (Away)
            {
                AwaySince = -1;
                if (frozenLeft > 0 && table != null) table.Deadline.Value = network.ServerTime.Time + frozenLeft;
                Chat.Add((-1, L("Соперник вернулся.", "The opponent is back."), Time.realtimeSinceStartup));
            }
            for (int i = Mathf.Clamp(known, 0, raw.Count); i < raw.Count; i++) SendTo(i);
        }

        public void OnSubmit(ulong sender, byte[] bytes)
        {
            if (!IsHost || sender != guest || State != Phase.Playing) return;
            MatchAction a;
            try
            {
                a = MatchAction.FromBytes(bytes);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Заявка гостя не читается: " + e.Message);
                return;
            }
            if (a.Type == MatchActionType.Start || a.Type == MatchActionType.Timeout) return;
            // Место гостя назначает хост, а не заявка.
            a.Seat = 1;
            Decide(a);
        }

        public void OnAction(int index, byte[] bytes)
        {
            if (IsHost) return;
            if (index < raw.Count) return;
            if (index > raw.Count)
            {
                // Пропуск в журнале: просим хвост заново.
                table?.HelloRpc(new FixedString64Bytes(Trim(GameSettings.Current.Name, 24)), raw.Count);
                return;
            }
            MatchAction a;
            try
            {
                a = MatchAction.FromBytes(bytes);
            }
            catch (Exception e)
            {
                Debug.LogError("Журнал хоста не читается: " + e.Message);
                return;
            }
            Add(a, bytes);
            if (a.Type == MatchActionType.Start)
            {
                State = Phase.Playing;
                Status = "";
            }
            if (a.Type == MatchActionType.Resign) Finished = true;
        }

        public void OnAim(AimPacket aim)
        {
            float now = Time.realtimeSinceStartup;
            if (aim.Sequence <= lastAim.Sequence && now - lastAimTime < 2) return;
            lastAim = aim;
            lastAimTime = now;
        }

        public void OnChat(ulong sender, string text)
        {
            text = Trim(text, 200);
            if (text.Length == 0) return;
            Chat.Add((1 - LocalSeat, text, Time.realtimeSinceStartup));
        }

        // ---------- Матч ----------

        private void StartMatch()
        {
            var random = new System.Random();
            var start = new MatchAction
            {
                Type = MatchActionType.Start,
                Kind = hostSetup.Kind,
                TableId = hostSetup.TableId,
                RaceTo = Mathf.Clamp(hostSetup.RaceTo, 1, 15),
                Breaker = random.Next(2),
                Seed = (uint)random.Next(),
                TurnSeconds = turnSeconds,
                HostName = Trim(GameSettings.Current.Name, 24),
                GuestName = guestName.Length > 0 ? guestName : L("Гость", "Guest"),
            };
            var spec = TableSpec.Find(start.TableId);
            authority = new Match(start.Kind, spec, start.RaceTo, start.Breaker, start.Seed);
            bool pool = spec.Id.StartsWith("pool");
            authoritySim = new ShotSimulator(spec, pool ? PhysicsParams.Pool : PhysicsParams.Pyramid);
            authorityCue = pool ? CueSpec.Pool : CueSpec.Pyramid;
            State = Phase.Playing;
            Status = "";
            Record(start, null);
        }

        /// <summary>Действие своего игрока: хост решает сразу, гость отправляет заявку хосту.</summary>
        public void Submit(MatchAction a)
        {
            a.Seat = LocalSeat;
            if (IsHost) Decide(a);
            else table?.SubmitRpc(a.ToBytes());
        }

        // Хост: проверить, посчитать удар, засудить у себя и разослать.
        private void Decide(MatchAction a)
        {
            if (authority == null || Finished) return;
            string why = MatchLog.Validate(authority, a);
            if (why != null)
            {
                Debug.LogWarning($"Действие {a.Type} игрока {a.Seat} отклонено: {why}");
                return;
            }
            ShotResult shot = null;
            if (a.Type == MatchActionType.Shot)
            {
                shot = authoritySim.Simulate(authority.Frame.Balls, a.CueBall, a.Shot, authorityCue);
                a.Result = ShotRecord.Write(shot);
            }
            else if (a.Type == MatchActionType.Timeout) shot = ShotRecord.Still(authoritySim.Model, authority.Frame.Balls);
            if (a.Type != MatchActionType.Resign) MatchLog.Apply(authority, a, authoritySim.Model, shot);
            Record(a, shot);
        }

        private void Record(MatchAction a, ShotResult shot)
        {
            Add(a, a.ToBytes());
            SendTo(raw.Count - 1);
            if (a.Type == MatchActionType.Resign || authority.Over)
            {
                Finished = true;
                if (table != null) table.Deadline.Value = 0;
                return;
            }
            double show = shot != null ? shot.Duration + ShowSlack : 0;
            if (authority.Frame.Over)
            {
                if (table != null) table.Deadline.Value = 0;
                nextFrameAt = Time.realtimeSinceStartup + (float)show + NextFrameDelay;
                return;
            }
            nextFrameAt = -1;
            // Поставил биток — ход тот же, время идёт дальше.
            if (a.Type == MatchActionType.Place || table == null) return;
            table.Deadline.Value = turnSeconds > 0 ? network.ServerTime.Time + show + (a.Type == MatchActionType.Start ? 3 : 0) + turnSeconds : 0;
        }

        private void Add(MatchAction a, byte[] bytes)
        {
            actions.Add(a);
            raw.Add(bytes);
        }

        private void SendTo(int index)
        {
            if (table == null || !table.IsSpawned || guest == NoClient || Away) return;
            table.ActionRpc(index, raw[index], table.RpcTarget.Single(guest, RpcTargetUse.Temp));
        }

        private void Update()
        {
            if (!IsHost || State == Phase.Idle) return;
            if (table == null && network != null && network.IsServer && tablePrefab != null)
            {
                var spawned = Instantiate(tablePrefab);
                spawned.NetworkObject.Spawn();
            }
            if (State != Phase.Playing || Finished || authority == null) return;
            if (Away)
            {
                if (AwayLeft <= 0) Decide(new MatchAction { Type = MatchActionType.Resign, Seat = 1 });
                return;
            }
            if (nextFrameAt >= 0 && Time.realtimeSinceStartup >= nextFrameAt)
            {
                nextFrameAt = -1;
                Decide(new MatchAction { Type = MatchActionType.NextFrame, Seat = 0 });
            }
            if (table != null && table.Deadline.Value > 0 && network.ServerTime.Time >= table.Deadline.Value)
                Decide(new MatchAction { Type = MatchActionType.Timeout, Seat = MatchLog.Actor(authority.Frame) });
        }

        private void LateUpdate()
        {
            // Гость не дождался хоста — техническая победа ему.
            if (!IsHost && Away && !Finished && State == Phase.Playing && AwayLeft <= 0)
            {
                Finished = true;
                HostLost = true;
                reconnecting = false;
            }
        }

        // ---------- Для показа ----------

        /// <summary>Итоги матча показаны: выход в меню после них — уже не сдача.</summary>
        public void MarkFinished() => Finished = true;

        /// <summary>Действий журнала, ещё не показанных на столе.</summary>
        public int Pending => actions.Count - presented;

        /// <summary>Следующее действие журнала для показа и сколько ещё ждёт за ним.</summary>
        public bool TryNext(out MatchAction action, out int behind)
        {
            behind = actions.Count - presented - 1;
            if (presented >= actions.Count)
            {
                action = null;
                return false;
            }
            action = actions[presented++];
            return true;
        }

        public void SendAim(AimPacket aim)
        {
            if (table == null || !table.IsSpawned || Away) return;
            aim.Sequence = ++aimSequence;
            table.AimRpc(aim);
        }

        /// <summary>Свежий прицел соперника (последняя секунда).</summary>
        public bool TryAim(out AimPacket aim)
        {
            aim = lastAim;
            return Time.realtimeSinceStartup - lastAimTime < 1f;
        }

        public void SendChat(string text)
        {
            text = Trim(text, 200);
            if (text.Length == 0 || State != Phase.Playing) return;
            Chat.Add((LocalSeat, text, Time.realtimeSinceStartup));
            if (table != null && table.IsSpawned) table.ChatRpc(new FixedString512Bytes(text));
        }

        private static string Trim(string text, int max)
        {
            text = (text ?? "").Replace('\n', ' ').Trim();
            // FixedString считает байты UTF-8: кириллица — по два, отсюда запас.
            return text.Length > max ? text.Substring(0, max) : text;
        }
    }
}
