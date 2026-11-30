using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Переход между физикой (X вдоль стола, Y поперёк, Z вверх) и Unity (Y вверх).
    /// Сукно на высоте 0, центр поля в начале координат объекта стола.
    /// </summary>
    public static class PhysicsSpace
    {
        public static Vector3 ToUnity(Vec3 p) => new Vector3((float)p.X, (float)p.Z, (float)p.Y);

        public static Vec3 ToPhysics(Vector3 p) => new Vec3(p.x, p.z, p.y);
    }
}
