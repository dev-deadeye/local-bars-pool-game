using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Лампа над столом: короб со светящейся панелью снизу (её отражение — живой блик на лаке шаров), споты по длине
    /// стола с мягкими тенями и проба отражений, снятая при включении. Размер — по столу.
    /// </summary>
    [ExecuteAlways]
    public sealed class TableLamp : MonoBehaviour
    {
        /// <summary>Слой коробов лампы: камера игрока его не рисует (короба закрывают стол), проба отражений — рисует.</summary>
        public const string Layer = "Lamp";

        [SerializeField] private TableView table;
        [SerializeField] private Material hood;
        [SerializeField] private Material glow;
        [Tooltip("Высота светящейся панели над сукном, м.")]
        [SerializeField] private float height = 0.95f;
        [SerializeField] private float intensity = 3f;
        [SerializeField] private Color color = new Color(1f, 0.93f, 0.82f);

        private readonly List<GameObject> generated = new List<GameObject>();
        private ReflectionProbe probe;
        private string builtFor;

        private void OnEnable() => Rebuild();
        private void OnDisable()
        {
            Clear();
            if (probe == null) return;
            if (Application.isPlaying) Destroy(probe.gameObject);
            else DestroyImmediate(probe.gameObject);
            probe = null;
        }

        private void Update()
        {
            // Стол мог смениться (другая игра): лампа подстраивается под длину.
            if (table != null && table.Spec != null && table.Spec.Id != builtFor) Rebuild();
        }

        public void Rebuild()
        {
            Clear();
            if (table == null || table.Spec == null) return;
            HallView.Glow(glow);
            builtFor = table.Spec.Id;
            float length = (float)table.Spec.PlayLength, width = (float)table.Spec.PlayWidth;
            int shades = length > 2.2f ? 3 : 2;
            float span = length * 0.75f;
            for (int i = 0; i < shades; i++)
            {
                float x = shades == 1 ? 0 : -span / 2 + span * i / (shades - 1);
                var at = new Vector3(x, height, 0);
                Box("Hood", at + Vector3.up * 0.06f, new Vector3(span / shades * 0.9f, 0.12f, width * 0.42f), hood);
                Box("Glow", at, new Vector3(span / shades * 0.8f, 0.004f, width * 0.36f), glow);
                var light = Make("Light").AddComponent<Light>();
                light.transform.localPosition = at - Vector3.up * 0.02f;
                light.transform.localRotation = Quaternion.Euler(90, 0, 0);
                light.type = LightType.Spot;
                // Широкий ровный конус: пятна соседних плафонов перекрываются, середина стола не проваливается.
                light.spotAngle = 150;
                light.innerSpotAngle = 110;
                light.range = 4;
                light.intensity = intensity;
                light.color = color;
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.85f;
                light.shadowNearPlane = 0.1f;
            }
            // Пробу не пересоздаём: уничтоженная проба ещё сидит в результатах отсечения кадра, и URP падает на ней.
            if (probe == null)
            {
                var go = new GameObject("Reflections") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                probe = go.AddComponent<ReflectionProbe>();
            }
            probe.transform.localPosition = new Vector3(0, 0.35f, 0);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(length + 4, 3, width + 4);
            probe.boxProjection = true;
            probe.resolution = 256;
            probe.hdr = true;
            // Фон отражений — тёмный зал, а не небо по умолчанию (иначе дерево и лак отливают синим).
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = new Color(0.015f, 0.013f, 0.012f);
            probe.RenderProbe();
        }

        /// <summary>Свет зала: яркость и цвет спотов над столом. Перестраивает лампу, если что-то поменялось.</summary>
        public void Tune(float lampIntensity, Color lampColor)
        {
            if (Mathf.Approximately(intensity, lampIntensity) && color == lampColor) return;
            intensity = lampIntensity;
            color = lampColor;
            Rebuild();
        }

        /// <summary>Переснять отражения (после смены зала или стола).</summary>
        public void Refresh()
        {
            if (probe != null) probe.RenderProbe();
        }

        private void Box(string name, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.hideFlags = HideFlags.DontSave;
            if (Application.isPlaying) Destroy(go.GetComponent<Collider>());
            else DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            int layer = LayerMask.NameToLayer(Layer);
            if (layer >= 0) go.layer = layer;
            go.transform.localPosition = at;
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            generated.Add(go);
        }

        private GameObject Make(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            generated.Add(go);
            return go;
        }

        private void Clear()
        {
            foreach (var go in generated)
            {
                if (go == null) continue;
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
            generated.Clear();
        }
    }
}
