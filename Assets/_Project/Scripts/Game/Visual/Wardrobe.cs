using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Выбранные скины: хранятся в PlayerPrefs, применяются к столу, шарам и кию сразу при выборе в меню.
    /// </summary>
    public sealed class Wardrobe : MonoBehaviour
    {
        [SerializeField] private Looks looks;
        [SerializeField] private TableView table;
        [SerializeField] private BallsView balls;
        [SerializeField] private CueView cue;
        [SerializeField] private HallView hall;

        private const string Prefix = "look.";

        private static int Load(string key, int count) => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + key, 0), 0, Mathf.Max(0, count - 1));

        private void Awake() => Apply();

        /// <summary>Одеть стол, шары (набор под игру на столе) и кий в выбранные скины.</summary>
        public void Apply()
        {
            var finish = looks.Finishes[Load("finish", looks.Finishes.Length)];
            table.Dress(looks.Cloths[Load("cloth", looks.Cloths.Length)].Material, finish.Wood, finish.Metal);
            bool pool = table.Spec != null && !table.Spec.Id.StartsWith("pyramid");
            balls.Paint(pool ? looks.PoolBalls[Load("pool", looks.PoolBalls.Length)] : looks.PyramidBalls[Load("pyramid", looks.PyramidBalls.Length)]);
            cue.Dress(looks.Cues[Load("cue", looks.Cues.Length)].Material);
            if (hall != null) hall.Show((HallKind)Load("hall", HallView.Titles.Length));
        }

        public Looks Catalog => looks;
        public HallView Hall => hall;

        /// <summary>Что выбрано: hall, cloth, finish, pyramid, pool, cue.</summary>
        public int Choice(string key, int count) => Load(key, count);

        /// <summary>Выбрать скин и сразу одеть стол.</summary>
        public void Choose(string key, int index)
        {
            PlayerPrefs.SetInt(Prefix + key, index);
            PlayerPrefs.Save();
            Apply();
        }
    }
}
