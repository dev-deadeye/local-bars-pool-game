using UnityEngine;

namespace LocalBarsPool.Game
{
    public enum CameraMode { Cue, Top, Free, Showcase }

    /// <summary>
    /// Три камеры: из-за кия (идёт за прицелом), сверху на весь стол и свободный облёт вокруг стола.
    /// Четвёртая — витрина для меню: медленно облетает стол или подлетает к тому, что меняют в «Оформлении».
    /// Переходы плавные.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        [SerializeField] private Camera view;

        public CameraMode Mode = CameraMode.Cue;

        /// <summary>Камера за кием: расстояние до битка и угол взгляда сверху.</summary>
        public float CueDistance = 0.9f, CuePitch = 14f;

        /// <summary>Свободная камера: углы, расстояние, точка, вокруг которой летаем.</summary>
        public float FreeYaw = -40f, FreePitch = 35f, FreeDistance = 4f;
        public Vector3 FreeTarget;

        /// <summary>Витрина: точка (локально у стола), углы, расстояние и скорость облёта, °/с (0 — стоит).</summary>
        public Vector3 ShowTarget = new Vector3(0, 0.1f, 0);
        public float ShowYaw = -150f, ShowPitch = 24f, ShowDistance = 4.2f, ShowOrbit = 4f;

        /// <summary>Камера жёстко повторяет прицел, без запаздывания (иначе укачивает).</summary>
        public bool Tight = true;

        private float slowBlend;

        private Vector3 position;
        private CameraMode lastMode;
        private float blend;
        private Quaternion rotation = Quaternion.identity;
        private bool placed;

        public Camera View => view;

        // Короба ламп не рисуем с самого начала — и в меню, где Follow ещё не вызывался.
        private void Awake()
        {
            int lamp = LayerMask.NameToLayer(TableLamp.Layer);
            if (lamp >= 0 && view != null) view.cullingMask &= ~(1 << lamp);
        }

        /// <summary>Плавный переход к новой цели (например, после выбора другого битка).</summary>
        public void Blend() => blend = 0.5f;

        /// <summary>Неторопливый перелёт от меню к столу (около секунды).</summary>
        public void Arrive() => slowBlend = 1.4f;

        /// <summary>Обновляет камеру. ball — биток в мире Unity, heading — прицел в радианах физики, tableLength — длина поля.</summary>
        public void Follow(Vector3 ball, float heading, float tableLength, float dt)
        {
            Vector3 targetPosition;
            Quaternion targetRotation;
            switch (Mode)
            {
                case CameraMode.Top:
                    targetPosition = transform.TransformPoint(new Vector3(0, tableLength * 1.15f, 0));
                    targetRotation = transform.rotation * Quaternion.Euler(90, 0, 0);
                    break;
                case CameraMode.Free:
                    targetRotation = transform.rotation * Quaternion.Euler(FreePitch, FreeYaw, 0);
                    targetPosition = transform.TransformPoint(FreeTarget) - targetRotation * Vector3.forward * FreeDistance;
                    break;
                case CameraMode.Showcase:
                    ShowYaw += ShowOrbit * dt;
                    targetRotation = transform.rotation * Quaternion.Euler(ShowPitch, ShowYaw, 0);
                    targetPosition = transform.TransformPoint(ShowTarget) - targetRotation * Vector3.forward * ShowDistance;
                    break;
                default:
                    // Направление удара в физике (cos, sin) — в Unity это (x, z).
                    var aim = new Vector3(Mathf.Cos(heading), 0, Mathf.Sin(heading));
                    targetRotation = Quaternion.LookRotation(aim, Vector3.up) * Quaternion.Euler(CuePitch, 0, 0);
                    var look = transform.TransformPoint(ball);
                    targetPosition = look - targetRotation * Vector3.forward * CueDistance;
                    break;
            }
            // Плавно только при смене камеры или режима; в остальное время камера приклеена к цели.
            if (Mode != lastMode)
            {
                lastMode = Mode;
                blend = 0.5f;
            }
            blend -= dt;
            slowBlend -= dt;
            // Витрина и перелёт из меню — мягко; в игре камера приклеена к цели.
            float k = !placed ? 1
                : Mode == CameraMode.Showcase ? 1 - Mathf.Exp(-dt * 2.2f)
                : slowBlend > 0 ? 1 - Mathf.Exp(-dt * 4f)
                : Tight && blend <= 0 ? 1 : 1 - Mathf.Exp(-dt * 12f);
            position = Vector3.Lerp(position, targetPosition, k);
            rotation = Quaternion.Slerp(rotation, targetRotation, k);
            placed = true;
            view.transform.SetPositionAndRotation(position, rotation);
            // Сверху камера выше потолка зала: всё, что выше 2,2 м над сукном (потолок, фермы, гирлянды), срезаем.
            view.nearClipPlane = Mode == CameraMode.Top ? Mathf.Max(0.02f, tableLength * 1.15f - 2.2f) : 0.02f;
            // Короба ламп камера не рисует ни в одном режиме — они заслоняют стол; свет и блик на шарах остаются.
            int lamp = LayerMask.NameToLayer(TableLamp.Layer);
            if (lamp >= 0) view.cullingMask &= ~(1 << lamp);
        }
    }
}
