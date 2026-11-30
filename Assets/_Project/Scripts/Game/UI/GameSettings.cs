using System;
using System.Collections.Generic;
using System.Linq;
using LocalBarsPool.Bots;
using LocalBarsPool.Rules;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LocalBarsPool.Game
{
    /// <summary>Выбор перед партией: игра, стол, лузы, соперник, до скольких побед. Запоминается отдельно для бота и тренировки.</summary>
    [Serializable]
    public sealed class MatchSetup
    {
        public GameKind Kind = GameKind.FreePyramid;
        /// <summary>Размер стола: «12ft», «10ft», «9ft», «8ft» у пирамиды; «9ft», «8ft», «7ft» у пула.</summary>
        public string Size = "12ft";
        public bool Amateur;
        public bool Practice;
        /// <summary>Тренировка без правил: бить любым шаром, фолов и счёта нет (только в тренировке).</summary>
        public bool Open = true;
        /// <summary>Соперник-бот; в тренировке можно без бота (бьёшь за обоих).</summary>
        public bool VsBot = true;
        public BotLevel Level = BotLevel.Amateur;
        public int RaceTo = 3;

        public bool Pool => Kind != GameKind.FreePyramid;

        public static readonly string[] PyramidSizes = { "12ft", "10ft", "9ft", "8ft" };

        public string[] Sizes => PyramidSizes;

        /// <summary>Правила пула, выбранные последними (при переключении с русского бильярда обратно).</summary>
        public GameKind PoolKind = GameKind.EightBallCallEight;

        /// <summary>Стол по выбору: пул — всегда 9 футов; пирамида — размер и лузы по выбору.</summary>
        public string TableId
        {
            get
            {
                if (Pool) return "pool-9ft";
                string size = PyramidSizes.Contains(Size) ? Size : PyramidSizes[0];
                return "pyramid-" + size + (Amateur ? LocalBarsPool.Physics.TableSpec.AmateurSuffix : "");
            }
        }

        public MatchSetup Copy() => (MatchSetup)MemberwiseClone();
    }

    /// <summary>Статистика матчей с ботом: победы и поражения по уровням, текущая и лучшая серия побед.</summary>
    [Serializable]
    public sealed class ProfileStats
    {
        public int[] Wins = new int[3];
        public int[] Losses = new int[3];
        public int Streak, BestStreak;
        /// <summary>Сетевые матчи — отдельно от игр с ботом.</summary>
        public int OnlineWins, OnlineLosses;

        public void RecordOnline(bool won)
        {
            if (won) OnlineWins++;
            else OnlineLosses++;
        }

        public int TotalWins => Wins.Sum();
        public int TotalMatches => Wins.Sum() + Losses.Sum();

        public void Record(BotLevel level, bool won)
        {
            int i = Mathf.Clamp((int)level, 0, 2);
            if (won)
            {
                Wins[i]++;
                Streak++;
                BestStreak = Mathf.Max(BestStreak, Streak);
            }
            else
            {
                Losses[i]++;
                Streak = 0;
            }
        }
    }

    /// <summary>
    /// Настройки игры и профиль: хранятся одной JSON-строкой в PlayerPrefs, применяются сразу при изменении.
    /// Качество — уровни Quality Settings (Низкое…Ультра, у каждого свой URP-ассет), свечение, виньетка и яркость —
    /// в копии профиля пост-обработки сцены.
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        private const string Key = "settings.v1";

        // Графика
        public int Quality = 2;
        public int Width, Height;
        public FullScreenMode Window = FullScreenMode.FullScreenWindow;
        public bool VSync = true;
        public int FpsLimit = 1;
        public float Brightness;
        public bool Bloom = true;
        public bool Vignette = true;

        // Игра
        public int LanguageChoice = -1;
        public bool AimHelp = true;
        public float AimSensitivity = 1f;
        public float StrokeSensitivity = 1f;
        public bool InvertY;
        public bool FastBot;
        /// <summary>Камера после удара: 0 — следит за битком, 1 — сверху, 2 — остаётся на месте.</summary>
        public int AfterShot;

        // Звук (сами звуки — этап 10; громкость по группам читают их источники)
        public float Master = 1f, Hits = 1f, Hall = 0.7f, Interface = 0.8f;

        // Профиль
        public string PlayerName = "";
        public ProfileStats Stats = new ProfileStats();

        public MatchSetup BotMatch = new MatchSetup { Practice = false, VsBot = true, Open = false };
        public MatchSetup PracticeMatch = new MatchSetup { Practice = true, VsBot = false, RaceTo = 1 };
        /// <summary>Комната для игры по сети: игра, стол, матч до побед.</summary>
        public MatchSetup OnlineMatch = new MatchSetup { Practice = false, VsBot = false, Open = false, RaceTo = 3 };
        /// <summary>Время на ход в сетевой игре, с; 0 — без таймера.</summary>
        public int OnlineTimer = 60;

        public string Bindings = "";

        public static readonly int[] FpsLimits = { 30, 60, 120, 144, 0 };

        private static GameSettings current;

        public static GameSettings Current => current ??= Load();

        private static GameSettings Load()
        {
            var settings = new GameSettings();
            string json = PlayerPrefs.GetString(Key, "");
            if (!string.IsNullOrEmpty(json))
            {
                try { JsonUtility.FromJsonOverwrite(json, settings); }
                catch (Exception e) { Debug.LogWarning("Настройки не прочитались, беру стандартные: " + e.Message); }
            }
            if (settings.Width <= 0 || settings.Height <= 0)
            {
                settings.Width = Screen.currentResolution.width;
                settings.Height = Screen.currentResolution.height;
            }
            // Эксклюзивный полный экран на DX12 роняет игру при Alt+Tab (SetFullscreenState → потеря устройства): только окно на весь экран.
            if (settings.Window != FullScreenMode.Windowed) settings.Window = FullScreenMode.FullScreenWindow;
            settings.Stats ??= new ProfileStats();
            if (settings.Stats.Wins == null || settings.Stats.Wins.Length != 3) settings.Stats.Wins = new int[3];
            if (settings.Stats.Losses == null || settings.Stats.Losses.Length != 3) settings.Stats.Losses = new int[3];
            settings.BotMatch ??= new MatchSetup { Practice = false, VsBot = true, Open = false };
            settings.PracticeMatch ??= new MatchSetup { Practice = true, VsBot = false, RaceTo = 1 };
            settings.OnlineMatch ??= new MatchSetup { Practice = false, VsBot = false, Open = false, RaceTo = 3 };
            settings.OnlineMatch.Practice = false;
            settings.OnlineMatch.VsBot = false;
            settings.OnlineMatch.Open = false;
            settings.BotMatch.Practice = false;
            settings.BotMatch.VsBot = true;
            settings.BotMatch.Open = false;
            settings.PracticeMatch.Practice = true;
            settings.PracticeMatch.VsBot = false;
            return settings;
        }

        public void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public Language Language => LanguageChoice < 0 ? Loc.System : (Language)LanguageChoice;

        public string Name => string.IsNullOrWhiteSpace(PlayerName) ? Loc.L("Игрок", "Player") : PlayerName.Trim();

        /// <summary>Разрешения монитора без повторов, по возрастанию.</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().OrderBy(r => r.x * 10000 + r.y).ToList();
            var now = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
            if (!list.Contains(now)) list.Add(now);
            return list;
        }

        /// <summary>Всё сразу: язык, графика, кадры, звук.</summary>
        public void ApplyAll(Volume volume)
        {
            Loc.Set(Language);
            ApplyDisplay();
            ApplyQuality();
            ApplyFrames();
            ApplyLook(volume);
            ApplyAudio();
        }

        public void ApplyQuality()
        {
            int levels = QualitySettings.names.Length;
            if (levels == 0) return;
            QualitySettings.SetQualityLevel(Mathf.Clamp(Quality, 0, levels - 1), true);
            ApplyFrames();
        }

        public void ApplyDisplay()
        {
            if (Application.isEditor) return;
            Screen.SetResolution(Width, Height, Window);
        }

        public void ApplyFrames()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            int limit = FpsLimits[Mathf.Clamp(FpsLimit, 0, FpsLimits.Length - 1)];
            Application.targetFrameRate = VSync || limit <= 0 ? -1 : limit;
        }

        private static Volume lookVolume;
        private static float baseExposure;
        private static bool exposureKnown;

        /// <summary>Яркость, свечение и виньетка — в копии профиля (ассет на диске не меняется).</summary>
        public void ApplyLook(Volume volume)
        {
            if (volume != null && volume != lookVolume)
            {
                lookVolume = volume;
                exposureKnown = false;
            }
            if (lookVolume == null) return;
            var profile = lookVolume.profile;
            if (!profile.TryGet(out ColorAdjustments color)) color = profile.Add<ColorAdjustments>(true);
            if (!exposureKnown)
            {
                baseExposure = color.postExposure.overrideState ? color.postExposure.value : 0;
                exposureKnown = true;
            }
            color.postExposure.Override(baseExposure + Brightness);
            if (profile.TryGet(out Bloom bloom)) bloom.active = Bloom;
            if (profile.TryGet(out Vignette vignette)) vignette.active = Vignette;
        }

        public void ApplyAudio() => AudioListener.volume = Mathf.Clamp01(Master);
    }
}
