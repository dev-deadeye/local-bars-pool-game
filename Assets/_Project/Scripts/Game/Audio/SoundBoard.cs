using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Звук игры: события удара (кий, шар о шар, борт, подскок, луза) — с громкостью и высотой от скорости,
    /// фон зала (петля, плавная смена при смене зала), аплодисменты на арене, щелчки интерфейса.
    /// Кий, шары, борт, фон и аплодисменты — записи CC0 (Audio/CREDITS.txt); луза, подскок и интерфейс — синтез.
    /// Громкость групп — из настроек (удары, зал, интерфейс), общая — AudioListener.
    /// </summary>
    public sealed class SoundBoard : MonoBehaviour
    {
        private const int Variants = 4, Voices = 24;

        [SerializeField] private Wardrobe wardrobe;
        [SerializeField] private TableView table;
        [SerializeField] private AudioClip[] clicks = new AudioClip[0];
        [SerializeField] private AudioClip[] cues = new AudioClip[0];
        [SerializeField] private AudioClip[] cushions = new AudioClip[0];
        [Tooltip("Фон: бар, арена, лофт (по HallKind).")]
        [SerializeField] private AudioClip[] halls = new AudioClip[3];
        [SerializeField] private AudioClip applause;

        private AudioClip[] thuds, nets, cups, whooshes;
        private AudioClip hover, press;
        private AudioSource[] voices;
        private int nextVoice;
        private AudioSource ui, crowd;
        private readonly AudioSource[] beds = new AudioSource[2];
        private readonly AudioLowPassFilter[] walls = new AudioLowPassFilter[2];
        private int bed;
        private HallKind? playingHall;

        private ShotResult heard;
        private int nextEvent;
        private double heardTime;

        private static GameSettings S => GameSettings.Current;

        private void Awake()
        {
            thuds = Bank("Thud", SoundSynth.Thud, 41);
            nets = Bank("Net", seed => SoundSynth.Pocket(true, seed), 53);
            cups = Bank("Cup", seed => SoundSynth.Pocket(false, seed), 67);
            whooshes = Bank("Whoosh", SoundSynth.UiWhoosh, 71);
            hover = Clip("Hover", SoundSynth.UiHover());
            press = Clip("Press", SoundSynth.UiClick());

            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0.55f;
                voices[i].rolloffMode = AudioRolloffMode.Linear;
                voices[i].minDistance = 1;
                voices[i].maxDistance = 14;
                voices[i].dopplerLevel = 0;
            }
            ui = gameObject.AddComponent<AudioSource>();
            ui.playOnAwake = false;
            crowd = gameObject.AddComponent<AudioSource>();
            crowd.playOnAwake = false;
            for (int i = 0; i < 2; i++)
            {
                // Фильтр действует на все источники объекта — у каждого фона свой дочерний объект.
                var holder = new GameObject("Ambience" + i);
                holder.transform.SetParent(transform, false);
                beds[i] = holder.AddComponent<AudioSource>();
                walls[i] = holder.AddComponent<AudioLowPassFilter>();
                beds[i].loop = true;
                beds[i].playOnAwake = false;
                beds[i].volume = 0;
            }
        }

        private static AudioClip[] Bank(string name, System.Func<int, float[]> make, int seed)
        {
            var bank = new AudioClip[Variants];
            for (int v = 0; v < Variants; v++) bank[v] = Clip(name + v, make(seed + v * 101));
            return bank;
        }

        private static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SoundSynth.Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void Update() => Ambience();

        // Фон текущего зала; при смене — перекрёстное затухание за 1,5 с.
        private void Ambience()
        {
            var hall = wardrobe != null && wardrobe.Hall != null ? wardrobe.Hall.Kind : HallKind.Bar;
            var clip = (int)hall < halls.Length ? halls[(int)hall] : null;
            if (clip != null && playingHall != hall)
            {
                playingHall = hall;
                bed = 1 - bed;
                beds[bed].clip = clip;
                // Бар: зал пустой, посетители — в соседней комнате: голоса и музыка как через стену.
                walls[bed].cutoffFrequency = hall == HallKind.Bar ? 520 : 22000;
                walls[bed].lowpassResonanceQ = 1;
                beds[bed].time = Random.Range(0f, clip.length);
                beds[bed].Play();
            }
            float target = (playingHall == HallKind.Bar ? 0.55f : 0.7f) * S.Hall;
            float step = Time.unscaledDeltaTime / 1.5f;
            beds[bed].volume = Mathf.MoveTowards(beds[bed].volume, target, step);
            var other = beds[1 - bed];
            other.volume = Mathf.MoveTowards(other.volume, 0, step);
            if (other.isPlaying && other.volume <= 0) other.Stop();
        }

        /// <summary>
        /// Озвучить удар до момента time: каждое событие — один раз. Новый удар (или перемотка назад, повтор) —
        /// начинаем сначала.
        /// </summary>
        public void Hear(ShotResult result, double time)
        {
            if (result != heard || time < heardTime)
            {
                heard = result;
                nextEvent = 0;
            }
            heardTime = time;
            var events = result.Events;
            while (nextEvent < events.Count && events[nextEvent].Time <= time)
            {
                Play(result, events[nextEvent]);
                nextEvent++;
            }
        }

        private void Play(ShotResult result, in ShotEvent e)
        {
            float speed = (float)e.Speed;
            var at = table.transform.TransformPoint(PhysicsSpace.ToUnity(result.Sample(e.Ball, e.Time).Position));
            switch (e.Type)
            {
                case ShotEventType.CueStrike:
                    Voice(cues, at, Mathf.Clamp01(0.25f + speed / 7f), 0.95f + 0.1f * Mathf.Clamp01(speed / 7f));
                    break;
                case ShotEventType.BallBall:
                    if (speed < 0.02f) break;
                    // Громкость ~ скорости в степени 0,8; сильные удары чуть выше тоном.
                    // На тон ниже записи (Дэн): ×0,891.
                    Voice(clicks, at, Mathf.Clamp01(Mathf.Pow(speed / 4f, 0.8f)), 0.891f * (0.95f + 0.1f * Mathf.Clamp01(speed / 5f)));
                    break;
                case ShotEventType.Cushion:
                case ShotEventType.Jaw:
                    if (speed < 0.03f) break;
                    Voice(cushions, at, Mathf.Clamp01(Mathf.Pow(speed / 3f, 0.8f)), 0.92f + 0.1f * Random.value);
                    break;
                case ShotEventType.TableBounce:
                    if (speed < 0.05f) break;
                    Voice(thuds, at, Mathf.Clamp01(speed / 2f), 1);
                    break;
                case ShotEventType.Pocketed:
                    bool pyramid = table.Spec.Id.StartsWith("pyramid");
                    // На тон ниже исходного синтеза (Дэн): 2 полутона — ×0,891.
                    Voice(pyramid ? nets : cups, at, 0.85f, 0.891f * (0.97f + 0.06f * Random.value));
                    break;
            }
        }

        private void Voice(AudioClip[] bank, Vector3 at, float volume, float pitch)
        {
            if (volume <= 0.01f || bank.Length == 0) return;
            var v = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            v.transform.position = at;
            v.pitch = pitch * (0.97f + 0.06f * Random.value);
            v.PlayOneShot(bank[Random.Range(0, bank.Length)], volume * S.Hits);
        }

        /// <summary>Итог удара: на арене зрители хлопают забитому шару (громче за несколько).</summary>
        public void Verdict(int scored, bool foul)
        {
            if (applause == null || scored <= 0 || foul || wardrobe == null || wardrobe.Hall == null || wardrobe.Hall.Kind != HallKind.Arena) return;
            crowd.pitch = 0.95f + 0.1f * Random.value;
            crowd.PlayOneShot(applause, Mathf.Clamp01(0.45f + 0.15f * scored) * S.Hall);
        }

        public void Hover() => ui.PlayOneShot(hover, 0.35f * S.Interface);

        public void Press() => ui.PlayOneShot(press, 0.6f * S.Interface);

        public void Whoosh() => ui.PlayOneShot(whooshes[Random.Range(0, whooshes.Length)], 0.45f * S.Interface);
    }
}
