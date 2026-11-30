using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Витрина кия во вкладке «Кий»: кий стоит наклейкой вверх в воздухе за дальним бортом и медленно вращается
    /// (оборот за 8 с); сверху — узкий тёплый свет, чтобы играл лак и были видны вставки.
    /// </summary>
    public sealed class CueStand : MonoBehaviour
    {
        private const float TurnSeconds = 8f;

        private Transform model;
        private MeshRenderer view;
        private Light spot;
        private float angle;

        public static CueStand Create(Transform table)
        {
            var go = new GameObject("CueStand") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(table, false);
            var stand = go.AddComponent<CueStand>();
            stand.Build();
            go.SetActive(false);
            return stand;
        }

        private void Build()
        {
            var holder = new GameObject("Model");
            holder.transform.SetParent(transform, false);
            model = holder.transform;
            holder.AddComponent<MeshFilter>().sharedMesh = Shapes.Lathe("Cue", CueArt.Profile(), 64, 1, 1 / (float)CueClearance.CueLength, 30);
            view = holder.AddComponent<MeshRenderer>();
            var light = new GameObject("Spot");
            light.transform.SetParent(transform, false);
            light.transform.localPosition = new Vector3(0.35f, 0.9f, -0.45f);
            light.transform.localRotation = Quaternion.LookRotation(new Vector3(-0.35f, -1.2f, 0.45f));
            spot = light.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1f, 0.92f, 0.8f);
            spot.intensity = 5f;
            spot.range = 4f;
            spot.spotAngle = 48f;
            spot.innerSpotAngle = 30f;
            spot.shadows = LightShadows.None;
            // Мягкий свет спереди (со стороны камеры): видны рисунок и вставки, а не только блик сверху.
            var front = new GameObject("Front");
            front.transform.SetParent(transform, false);
            front.transform.localPosition = new Vector3(-0.35f, 0.15f, -0.7f);
            var fill = front.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1f, 0.95f, 0.9f);
            fill.intensity = 2.2f;
            fill.range = 2.5f;
            fill.shadows = LightShadows.None;
        }

        /// <summary>Поставить кий: centre — середина кия (локально у стола), материал — скин.</summary>
        public void Show(Vector3 centre, Material skin)
        {
            transform.localPosition = centre;
            view.sharedMaterial = skin;
            gameObject.SetActive(true);
        }

        public void Dress(Material skin) => view.sharedMaterial = skin;

        public void Hide() => gameObject.SetActive(false);

        private void Update()
        {
            angle = Mathf.Repeat(angle + 360f / TurnSeconds * Time.unscaledDeltaTime, 360f);
            // Тело вращения строится от наклейки вдоль +Y: переворачиваем наклейкой вверх, середина — в центре объекта.
            float half = (float)CueClearance.CueLength / 2;
            model.localRotation = Quaternion.Euler(0, angle, 0) * Quaternion.Euler(180, 0, 0);
            model.localPosition = new Vector3(0, half, 0);
        }
    }
}
