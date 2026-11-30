using System;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>Каталог скинов: сукно, отделка стола (дерево + металл фурнитуры), наборы шаров для пирамиды и пула, кии.</summary>
    [CreateAssetMenu(menuName = "Local Bar's Pool/Looks")]
    public sealed class Looks : ScriptableObject
    {
        [Serializable]
        public sealed class Skin
        {
            public string Title;
            public Material Material;
        }

        [Serializable]
        public sealed class Finish
        {
            public string Title;
            public Material Wood;
            public Material Metal;
        }

        public Skin[] Cloths = new Skin[0];
        public Finish[] Finishes = new Finish[0];
        public BallSet[] PyramidBalls = new BallSet[0];
        public BallSet[] PoolBalls = new BallSet[0];
        public Skin[] Cues = new Skin[0];
    }
}
