using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Кий: точёный профиль CueArt, рисунок — материал скина. Объект стоит в конце наклейки и смотрит вдоль удара.
    /// </summary>
    public sealed class CueView : MonoBehaviour
    {
        [SerializeField] private Material material;

        private MeshRenderer view;

        private void Awake()
        {
            // Тело вращения строится вдоль +Y; поворот −90° вокруг X кладёт его назад от наклейки, по −Z.
            var model = new GameObject("Model");
            model.transform.SetParent(transform, false);
            model.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            model.AddComponent<MeshFilter>().sharedMesh =
                Shapes.Lathe("Cue", CueArt.Profile(), 48, 1, 1 / (float)CueClearance.CueLength, 30);
            view = model.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
        }

        /// <summary>Рисунок кия (скин).</summary>
        public void Dress(Material skin)
        {
            material = skin;
            if (view != null) view.sharedMaterial = skin;
        }

        /// <summary>Ставит кий перед битком; pull — насколько он отведён назад, м.</summary>
        public void Aim(Vec3 ball, double radius, double heading, double elevation, double side, double height, double pull)
        {
            var tipPoint = CueClearance.TipPoint(ball, radius, heading, elevation, side, height);
            var forward = new Vec3(System.Math.Cos(elevation) * System.Math.Cos(heading),
                System.Math.Cos(elevation) * System.Math.Sin(heading), -System.Math.Sin(elevation));
            transform.localPosition = PhysicsSpace.ToUnity(tipPoint - forward * pull);
            transform.localRotation = Quaternion.LookRotation(PhysicsSpace.ToUnity(forward), Vector3.up);
        }
    }
}
