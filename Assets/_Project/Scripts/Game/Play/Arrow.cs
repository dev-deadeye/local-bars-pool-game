using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Полупрозрачная стрелка остриём вниз: отмечает выбранный или наведённый шар и лузу. Слегка покачивается.
    /// </summary>
    public sealed class Arrow
    {
        private readonly Transform root;
        private readonly Material material;
        private Vector3 tip;

        public Arrow(Transform parent, string name, Color color, float size)
        {
            var go = new GameObject(name);
            root = go.transform;
            root.SetParent(parent, false);
            root.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = Mesh();
            material = Transparent(color);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(false);
        }

        /// <summary>Полупрозрачный материал без освещения (URP Unlit).</summary>
        public static Material Transparent(Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            // Прозрачный режим URP Unlit задаётся свойствами и ключевым словом.
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetFloat("_Cull", 0);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", color);
            return material;
        }

        /// <summary>Показать стрелку остриём в точку tip (локальные координаты стола).</summary>
        public void Show(Vector3 tipPoint)
        {
            tip = tipPoint;
            root.gameObject.SetActive(true);
            Bob();
        }

        public void Hide() => root.gameObject.SetActive(false);

        public void Bob()
        {
            if (root.gameObject.activeSelf) root.localPosition = tip;
        }

        // Конус остриём в начало координат и столбик над ним; размер 1 = высота 1.
        private static Mesh Mesh()
        {
            const int sides = 20;
            var v = new List<Vector3>();
            var t = new List<int>();
            void Ring(float y, float r)
            {
                for (int s = 0; s < sides; s++)
                {
                    float a = 2 * Mathf.PI * s / sides;
                    v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                }
            }
            v.Add(Vector3.zero);
            Ring(0.45f, 0.3f);
            Ring(0.45f, 0.12f);
            Ring(1f, 0.12f);
            v.Add(new Vector3(0, 1, 0));
            for (int s = 0; s < sides; s++)
            {
                int n = (s + 1) % sides;
                t.AddRange(new[] { 0, 1 + n, 1 + s });
                t.AddRange(new[] { 1 + s, 1 + n, 1 + sides + n, 1 + s, 1 + sides + n, 1 + sides + s });
                t.AddRange(new[] { 1 + sides + s, 1 + sides + n, 1 + 2 * sides + n, 1 + sides + s, 1 + 2 * sides + n, 1 + 2 * sides + s });
                t.AddRange(new[] { 1 + 2 * sides + s, 1 + 2 * sides + n, 1 + 3 * sides });
            }
            var mesh = new Mesh { name = "Arrow" };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
