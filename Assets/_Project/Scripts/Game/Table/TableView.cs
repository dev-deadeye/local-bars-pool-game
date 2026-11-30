using System.Collections.Generic;
using LocalBarsPool.Physics;
using UnityEngine;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Строит модель стола выбранного размера из той же геометрии, что у физики.
    /// Меши и дочерние объекты генерируются при включении и в сцену не сохраняются.
    /// </summary>
    [ExecuteAlways]
    public sealed class TableView : MonoBehaviour
    {
        [SerializeField] private string tableId = "pyramid-12ft";
        [SerializeField] private Material cloth;
        [SerializeField] private Material wood;
        [SerializeField] private Material pocket;
        [SerializeField] private Material marking;
        [Tooltip("Металл фурнитуры: латунь накладок пирамиды, накладки пула.")]
        [SerializeField] private Material metal;
        [SerializeField] private Material leather;
        [SerializeField] private Material net;

        private readonly List<Object> generated = new List<Object>();
        private bool dirty;

        public TableSpec Spec { get; private set; }
        public TableShape Shape { get; private set; }

        public string TableId
        {
            get => tableId;
            set
            {
                tableId = value;
                Rebuild();
            }
        }

        /// <summary>Скин стола: сукно, дерево, металл фурнитуры. Перестраивает модель, если что-то поменялось.</summary>
        public void Dress(Material clothSkin, Material woodSkin, Material metalSkin)
        {
            if (cloth == clothSkin && wood == woodSkin && metal == metalSkin) return;
            cloth = clothSkin;
            wood = woodSkin;
            metal = metalSkin;
            Rebuild();
        }

        // Глубина кожаного короба лузы пирамиды под сукном, м.
        private const double PyramidPocketDepth = 0.11;
        /// <summary>Глубина сетки пирамиды под кожаным коробом, м.</summary>
        private const float NetDepth = 0.17f;

        /// <summary>Дно лузы под сукном (локально, сукно — ноль): низ сетки пирамиды или дно чашки пула. Туда ложатся забитые шары.</summary>
        public float PocketBottom => Spec != null && Spec.Id.StartsWith("pyramid")
            ? (float)-PyramidPocketDepth - NetDepth - 0.02f
            : (float)-(Spec.Frame.SlateThickness + 0.12);

        private void OnEnable() => Rebuild();
        private void OnDisable() => Clear();
        private void OnValidate() => dirty = true;

        private void Update()
        {
            if (!dirty) return;
            dirty = false;
            Rebuild();
        }

        public void Rebuild()
        {
            Clear();
            Spec = TableSpec.Find(tableId);
            Shape = new TableShape(new TableGeometry(Spec));
            bool pyramid = Spec.Id.StartsWith("pyramid");
            var frame = Spec.Frame;

            Part("Bed", TableMeshes.Bed(Shape), cloth);
            Part("Cushions", TableMeshes.Rails(Shape, TableSurface.Cloth), cloth);
            Part("Rails", TableMeshes.Rails(Shape, TableSurface.Wood), wood);
            // Торец фурнитуры закрывает начало ступеньки над резиной: кожаная скоба пирамиды шире резинового кольца пула.
            // Торец фурнитуры закрывает начало ступеньки над резиной: кожаная скоба пирамиды шире резинового кольца пула.
            Part("Caps", TableMeshes.Caps(Shape, pyramid ? 0.014f : 0.0075f), wood);
            Part("Apron", TableMeshes.Apron(Shape), wood);
            Part("Markings", TableMeshes.Markings(Shape, pyramid), marking);

            var body = TableBody.Build(Shape, pyramid);
            Part("Frame", body.Wood, wood);
            var leg = TableBody.Leg(body.LegHeight, !pyramid);
            generated.Add(leg);
            foreach (var at in body.Legs)
            {
                var go = Part("Leg", leg, wood, false);
                go.transform.localPosition = new Vector3(at.x, (float)-frame.BedHeight, at.z);
            }

            if (pyramid)
            {
                // Глухой кожаный короб под лузой (пелерина), из него свисает сетка.
                Part("Pockets", TableMeshes.Pockets(Shape, PyramidPocketDepth, false), leather);
                TableBody.RussianHardware(Shape, out var lip, out var brass);
                Part("PocketLips", lip, leather);
                Part("PocketPlates", brass, metal);
                Part("Nets", TableBody.Nets(Shape, (float)-PyramidPocketDepth, NetDepth, 0.04f), net);
            }
            else
            {
                Part("Pockets", TableMeshes.Pockets(Shape, frame.SlateThickness + 0.12, true), pocket);
                TableBody.PoolHardware(Shape, out var liner, out var plates);
                Part("PocketLiners", liner, pocket);
                Part("PocketPlates", plates, metal);
            }
        }

        private GameObject Part(string name, Mesh mesh, Material material, bool ownsMesh = true)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            generated.Add(go);
            if (ownsMesh) generated.Add(mesh);
            return go;
        }

        private void Clear()
        {
            foreach (var o in generated)
                if (o != null) DestroyImmediate(o);
            generated.Clear();
        }
    }
}
