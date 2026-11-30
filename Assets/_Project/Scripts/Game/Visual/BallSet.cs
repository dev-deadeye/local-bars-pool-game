using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>Набор шаров (скин): текстура на каждый шар, индекс — номер шара, 0 — биток.</summary>
    [CreateAssetMenu(menuName = "Local Bar's Pool/Ball Set")]
    public sealed class BallSet : ScriptableObject
    {
        public string Title;
        public Texture2D[] Balls = new Texture2D[16];
    }
}
