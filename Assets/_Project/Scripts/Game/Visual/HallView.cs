using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LocalBarsPool.Game
{
    public enum HallKind { Bar, Arena, Loft }

    /// <summary>
    /// Зал вокруг стола: стены, пол, потолок, мебель и свет. Строится процедурно при включении и при смене зала или стола,
    /// в сцену не сохраняется. Стены, пол и потолок смотрят внутрь и с обратной стороны не видны — камера снаружи комнаты
    /// видит стол сквозь стену. Всё выше 2,2 м над сукном камера сверху срезает ближней плоскостью (CameraRig).
    /// </summary>
    [ExecuteAlways]
    public sealed class HallView : MonoBehaviour
    {
        public static readonly string[] Titles = { "Тёмный бар", "Турнирная арена", "Лофт" };

        [SerializeField] private TableView table;
        [SerializeField] private TableLamp lamp;
        [SerializeField] private Looks looks;
        [SerializeField] private HallKind kind;
        [Header("Поверхности")]
        [SerializeField] private Material brickCream;
        [SerializeField] private Material brickRed;
        [SerializeField] private Material concrete;
        [SerializeField] private Material tiles;
        [SerializeField] private Material plaster;
        [SerializeField] private Material parquet;
        [SerializeField] private Material darkWood;
        [SerializeField] private Material arenaFloor;
        [SerializeField] private Material black;
        [SerializeField] private Material iron;
        [SerializeField] private Material chrome;
        [SerializeField] private Material pipe;
        [SerializeField] private Material leather;
        [SerializeField] private Material fabric;
        [SerializeField] private Material plant;
        [SerializeField] private Material[] bottles = new Material[0];   // стекло: 0 — коричневое, 1 — зелёное, 2 — прозрачное
        [SerializeField] private Material labels;
        [SerializeField] private Material gold;
        [Header("Светящееся")]
        [SerializeField] private Material bulb;
        [SerializeField] private Material garlandBulb;
        [SerializeField] private Material stars;
        [SerializeField] private Material screen;
        [SerializeField] private Material panel;
        [SerializeField] private Material boards;
        [SerializeField] private Material city;
        [SerializeField] private Material neonBilliard;
        [SerializeField] private Material neonWarm;
        [SerializeField] private Material crowd;

        private readonly List<Object> generated = new List<Object>();
        private string builtFor;
        private HallKind builtKind;
        private float floor;
        private System.Random random;

        public HallKind Kind => kind;

        /// <summary>Картинка зала для плитки в «Оформлении»: кремовый кирпич, борт арены, красный кирпич.</summary>
        public Texture Swatch(HallKind hall) =>
            (hall == HallKind.Arena ? boards : hall == HallKind.Loft ? brickRed : brickCream)?.mainTexture;

        /// <summary>
        /// Включает свечение материала, если у него задан цвет эмиссии. Переимпорт ассета сбрасывает ключевое слово
        /// _EMISSION у части материалов URP — без этого вывески и лампочки не светятся.
        /// </summary>
        public static void Glow(Material material)
        {
            if (material == null || !material.HasProperty("_EmissionColor")) return;
            if (material.GetColor("_EmissionColor").maxColorComponent > 0.01f && !material.IsKeywordEnabled("_EMISSION"))
                material.EnableKeyword("_EMISSION");
        }

        private void OnEnable() => Rebuild();
        private void OnDisable() => Clear();

        private void Update()
        {
            if (table != null && table.Spec != null && (table.Spec.Id != builtFor || kind != builtKind)) Rebuild();
        }

        /// <summary>Поставить зал (перестраивает, только если он другой).</summary>
        public void Show(HallKind hall)
        {
            if (hall == kind && builtFor != null && table != null && table.Spec != null && table.Spec.Id == builtFor) return;
            kind = hall;
            Rebuild();
        }

        public void Rebuild()
        {
            Clear();
            if (table == null || table.Spec == null) return;
            builtFor = table.Spec.Id;
            builtKind = kind;
            floor = (float)-table.Spec.Frame.BedHeight;
            random = new System.Random(7 + (int)kind);
            var bag = new Bag();
            switch (kind)
            {
                case HallKind.Arena: Arena(bag); break;
                case HallKind.Loft: Loft(bag); break;
                default: Bar(bag); break;
            }
            bag.Build(transform, generated);
            if (lamp != null) lamp.Refresh();
        }

        // ---------- Тёмный бар: кирпич, тёмное дерево, барная стойка с неоном, стойка с киями, бра ----------

        private void Bar(Bag bag)
        {
            const float x = 5f, z = 4f, h = 3.3f;
            Room(bag, x, z, h, parquet, brickCream, brickCream, plaster);
            // Нижние панели и пилястры тёмного дерева по периметру.
            foreach (var (from, to, inward) in Walls(x, z))
            {
                var along = (to - from).normalized;
                var front = from + inward * 0.04f;
                bag.Quad(darkWood, front + Up(0), to + inward * 0.04f + Up(0), to + inward * 0.04f + Up(0.95f), front + Up(0.95f), inward);
                bag.Box(darkWood, Min(from + inward * 0.07f + Up(0.95f), to + Up(1.0f)), Max(from + inward * 0.07f + Up(0.95f), to + Up(1.0f)));
                float length = (to - from).magnitude;
                for (float s = 0.6f; s < length - 0.3f; s += 2.4f)
                {
                    var p = from + along * s;
                    bag.Box(darkWood, Min(p - along * 0.17f, p + along * 0.17f + inward * 0.12f + Up(h)),
                        Max(p - along * 0.17f, p + along * 0.17f + inward * 0.12f + Up(h)));
                }
            }
            // Балки потолка.
            for (float bx = -x + 1; bx < x; bx += 2)
                bag.Box(darkWood, new Vector3(bx - 0.1f, floor + h - 0.24f, -z), new Vector3(bx + 0.1f, floor + h, z));

            // Двери в торце.
            foreach (float dz in new[] { -1.7f, 1.7f })
            {
                bag.Box(darkWood, new Vector3(x - 0.1f, floor, dz - 0.55f), new Vector3(x - 0.02f, floor + 2.25f, dz + 0.55f));
                bag.Box(darkWood, new Vector3(x - 0.13f, floor + 0.15f, dz - 0.38f), new Vector3(x - 0.1f, floor + 1.0f, dz + 0.38f));
                bag.Box(darkWood, new Vector3(x - 0.13f, floor + 1.15f, dz - 0.38f), new Vector3(x - 0.1f, floor + 2.05f, dz + 0.38f));
                bag.Box(chrome, new Vector3(x - 0.17f, floor + 1.0f, dz + 0.3f), new Vector3(x - 0.13f, floor + 1.06f, dz + 0.42f));
            }

            // Барная стойка у длинной стены.
            float bz = z - 0.95f;
            bag.Box(darkWood, new Vector3(-3.2f, floor, bz), new Vector3(1.6f, floor + 1.02f, bz + 0.55f));
            bag.Box(darkWood, new Vector3(-3.3f, floor + 1.02f, bz - 0.1f), new Vector3(1.7f, floor + 1.08f, bz + 0.62f));
            bag.Mesh(chrome, Cylinder, Matrix4x4.TRS(new Vector3(-3.2f, floor + 0.22f, bz - 0.12f), Quaternion.Euler(0, 0, -90), new Vector3(0.022f, 4.8f, 0.022f)));
            for (float sx = -2.6f; sx < 1.4f; sx += 1.0f)
                Stool(bag, new Vector3(sx, floor, bz - 0.55f), chrome, leather);
            // Полки с пивом (сорта группами, в два ряда), карниз; под полкой и карнизом — тёплая лента, свет вниз на бутылки.
            foreach (float sy in new[] { 1.35f, 1.8f })
            {
                bag.Box(darkWood, new Vector3(-3.2f, floor + sy - 0.03f, z - 0.28f), new Vector3(1.6f, floor + sy, z));
                BeerRow(bag, -3.12f, 1.52f, floor + sy, z);
            }
            bag.Box(darkWood, new Vector3(-3.3f, floor + 2.2f, z - 0.3f), new Vector3(1.7f, floor + 2.24f, z));
            foreach (float sy in new[] { 1.8f, 2.2f })
            {
                bag.Box(garlandBulb, new Vector3(-3.15f, floor + sy - 0.042f, z - 0.27f), new Vector3(1.55f, floor + sy - 0.03f, z - 0.255f));
                for (float lx = -2.6f; lx < 1.6f; lx += 1.2f)
                    Spot(new Vector3(lx, floor + sy - 0.05f, z - 0.24f), Vector3.down, new Color(1f, 0.7f, 0.4f), 0.5f, 1.6f, 130f);
            }
            // Неон «BILLIARD» по фото Дэна: в пролёте между пилястрами (−2,8 и −0,4), под балкой потолка (низ балки 3,06 м),
            // висит на тросиках в 10 см от кирпича; подвесы — по бокам, не перед ним.
            var signAt = new Vector3(-1.6f, floor + 2.65f, z - 0.1f);
            Panel(bag, neonBilliard, signAt, Vector3.back, 1.08f, 0.81f);
            foreach (float s in new[] { -0.25f, 0.25f })
            {
                var hook = signAt + new Vector3(s, 0.3f, 0);
                bag.Mesh(black, Cylinder, Matrix4x4.TRS(hook, Quaternion.identity, new Vector3(0.0015f, floor + h - hook.y, 0.0015f)));
            }
            Point(signAt + new Vector3(0, -0.2f, -1.5f), new Color(1f, 0.55f, 0.4f), 0.9f, 4f);
            foreach (float lx in new[] { -2.7f, -0.2f, 1.2f })
                Pendant(bag, new Vector3(lx, floor + h, bz + 0.25f), 1.15f, new Color(1f, 0.78f, 0.5f), 2f);

            // Стойка с киями на противоположной стене.
            CueRack(bag, new Vector3(-1.1f, floor, -z + 0.04f), Vector3.forward);

            // Бра на стенах: над стойкой с киями, у дверей, в углу с креслами.
            foreach (float sx in new[] { -2.4f, 0.2f, 3.2f })
                Sconce(bag, new Vector3(sx, floor + 2.0f, -z + 0.04f), Vector3.forward);
            Sconce(bag, new Vector3(3.4f, floor + 2.0f, z - 0.04f), Vector3.back);
            foreach (float sz in new[] { -2.6f, 2.6f })
                Sconce(bag, new Vector3(-x + 0.04f, floor + 2.0f, sz), Vector3.right);

            // Уголок: столик на одной ноге, два кожаных кресла по бокам — развёрнуты к столику и чуть в зал.
            var lounge = new Vector3(-x + 1.15f, floor, -z + 2.0f);
            foreach (float s in new[] { -1f, 1f })
                Armchair(bag, lounge + new Vector3(-0.2f, 0, s * 0.95f), lounge + new Vector3(0.9f, 0, 0));
            bag.Mesh(darkWood, Cylinder, Matrix4x4.TRS(lounge, Quaternion.identity, new Vector3(0.22f, 0.03f, 0.22f)));
            bag.Mesh(darkWood, Cylinder, Matrix4x4.TRS(lounge, Quaternion.identity, new Vector3(0.04f, 0.52f, 0.04f)));
            bag.Mesh(darkWood, Cylinder, Matrix4x4.TRS(lounge + Up(0.52f), Quaternion.identity, new Vector3(0.34f, 0.035f, 0.34f)));
            Pendant(bag, new Vector3(lounge.x, floor + h, lounge.z), 1.4f, new Color(1f, 0.75f, 0.48f), 1.6f);

            // Тёплые споты у стен между пилястрами: кирпич светится по всей комнате (у барной стены — только вне полок).
            foreach (var (from, to, inward) in Walls(x, z))
            {
                var along = (to - from).normalized;
                float length = (to - from).magnitude;
                for (float s = 1.8f; s < length - 0.5f; s += 2.4f)
                {
                    var p = from + along * s;
                    if (inward.z < -0.5f && p.x > -3.4f && p.x < 1.8f) continue;
                    Washer(bag, p + inward * 0.4f + Up(h), inward);
                }
            }

            Ambient(new Color(0.22f, 0.165f, 0.12f), new Color(0.19f, 0.14f, 0.1f), new Color(0.13f, 0.1f, 0.07f));
            Fill(new Color(1f, 0.82f, 0.62f), 0.38f);
            if (lamp != null) lamp.Tune(3f, new Color(1f, 0.9f, 0.75f));
        }

        // ---------- Турнирная арена: трибуны со зрителями, светодиодные борта, табло, звёздный потолок ----------

        private void Arena(Bag bag)
        {
            const float x = 13.5f, z = 12.3f, h = 10f;
            Room(bag, x, z, h, arenaFloor, black, black, stars);
            // Борта из целых плашек (надпись не режется): длинные — две, торцевые — одна; углы открыты — проходы. Ковёр игровой зоны.
            const float bx = 4.6f, bzEdge = 3.5f, tile = HallArt.BoardTile;
            foreach (float s in new[] { -1f, 1f })
            {
                Board(bag, new Vector3(-tile, floor, s * bzEdge), new Vector3(tile, floor, s * bzEdge), new Vector3(0, 0, -s));
                Board(bag, new Vector3(s * bx, floor, -tile / 2), new Vector3(s * bx, floor, tile / 2), new Vector3(-s, 0, 0));
            }
            bag.Box(fabric, new Vector3(-bx + 0.1f, floor, -bzEdge + 0.1f), new Vector3(bx - 0.1f, floor + 0.006f, bzEdge - 0.1f));

            // Трибуны: 8 ярусов с каждой стороны, на них зрители лицом к столу.
            var seats = new List<(Vector3, float)>();
            const int tiers = 8;
            const float step = 0.85f, rise = 0.45f, sideStart = 4.8f, endStart = 6.0f;
            for (int i = 0; i < tiers; i++)
            {
                float top = floor + (i + 1) * rise;
                foreach (float s in new[] { -1f, 1f })
                {
                    float inner = sideStart + i * step;
                    bag.Box(arenaFloor, new Vector3(-5.3f, floor, s > 0 ? inner : -z), new Vector3(5.3f, top, s > 0 ? z : -inner));
                    for (float px = -5.0f; px <= 5.0f; px += 0.56f) seats.Add((new Vector3(px, top, s * (inner + 0.4f)), s > 0 ? 180 : 0));
                    float innerEnd = endStart + i * step;
                    bag.Box(arenaFloor, new Vector3(s > 0 ? innerEnd : -x, floor, -4.0f), new Vector3(s > 0 ? x : -innerEnd, top, 4.0f));
                    for (float pz = -3.7f; pz <= 3.7f; pz += 0.56f) seats.Add((new Vector3(s * (innerEnd + 0.4f), top, pz), s > 0 ? -90 : 90));
                }
            }
            var people = Crowd(seats);
            generated.Add(people);
            bag.Mesh(crowd, people, Matrix4x4.identity);

            // Ферма над игровой зоной с прожекторами (видна из-за кия, сверху срезана).
            float rig = floor + 6.2f;
            foreach (float s in new[] { -1f, 1f })
            {
                bag.Box(black, new Vector3(-5.2f, rig, s * 4.2f - 0.15f), new Vector3(5.2f, rig + 0.3f, s * 4.2f + 0.15f));
                bag.Box(black, new Vector3(s * 5.2f - 0.15f, rig, -4.2f), new Vector3(s * 5.2f + 0.15f, rig + 0.3f, 4.2f));
                for (float px = -4.6f; px <= 4.6f; px += 1.15f)
                    bag.Mesh(bulb, Sphere, Matrix4x4.TRS(new Vector3(px, rig - 0.08f, s * 4.2f), Quaternion.identity, Vector3.one * 0.09f));
                // Поперечины фермы — на них висит световой короб.
                bag.Box(black, new Vector3(s * 2.6f - 0.12f, rig, -4.2f), new Vector3(s * 2.6f + 0.12f, rig + 0.25f, 4.2f));
            }
            Canopy(bag, rig);
            // Табло на торцах.
            foreach (float s in new[] { -1f, 1f })
            {
                var centre = new Vector3(s * 7.4f, floor + 7.9f, 0);
                bag.Box(black, centre + new Vector3(s * 0.15f - 0.1f, -1.35f, -2.55f), centre + new Vector3(s * 0.15f + 0.1f, 1.35f, 2.55f));
                Panel(bag, screen, centre, new Vector3(-s, 0, 0), 4.8f, 2.4f);
            }

            // Свет как на трансляции: прожекторы с фермы на каждую трибуну (по три на длинные, по два на торцы), яркий фон.
            var flood = new Color(0.96f, 0.97f, 1f);
            foreach (float s in new[] { -1f, 1f })
            {
                foreach (float fx in new[] { -3.6f, 0f, 3.6f })
                {
                    var from = new Vector3(fx, rig - 0.2f, s * 4.2f);
                    Spot(from, new Vector3(fx, floor + 2f, s * 8.6f) - from, flood, 70f, 22f, 62f);
                }
                foreach (float fz in new[] { -2f, 2f })
                {
                    var from = new Vector3(s * 5.2f, rig - 0.2f, fz);
                    Spot(from, new Vector3(s * 9.6f, floor + 2f, fz) - from, flood, 70f, 22f, 62f);
                }
            }
            Ambient(new Color(0.34f, 0.35f, 0.38f), new Color(0.3f, 0.3f, 0.32f), new Color(0.18f, 0.18f, 0.19f));
            Fill(new Color(0.9f, 0.95f, 1f), 0.7f);
            if (lamp != null) lamp.Tune(4.6f, new Color(0.97f, 0.98f, 1f));
        }

        // ---------- Лофт: красный кирпич, бетон, окна в ночной город, трубы, гирлянды, диван ----------

        private void Loft(Bag bag)
        {
            const float x = 6f, z = 4.5f, h = 3.9f;
            // Пол, потолок, торцы и стена напротив окон; стена с окнами — кусками вокруг проёмов.
            bag.Quad(tiles, new Vector3(-x, floor, -z), new Vector3(x, floor, -z), new Vector3(x, floor, z), new Vector3(-x, floor, z), Vector3.up);
            bag.Quad(concrete, new Vector3(-x, floor + h, -z), new Vector3(x, floor + h, -z), new Vector3(x, floor + h, z), new Vector3(-x, floor + h, z), Vector3.down);
            foreach (var (from, to, inward) in Walls(x, z))
            {
                if (inward.z > 0.5f) continue;
                var material = Mathf.Abs(inward.z) > 0.5f ? brickRed : concrete;
                bag.Quad(material, from + Up(0), to + Up(0), to + Up(h), from + Up(h), inward);
            }
            const float sill = 0.55f, head = 3.25f, wide = 2.3f;
            float[] centres = { -3.4f, 0f, 3.4f };
            float wz = -z;
            float left = -x;
            foreach (float c in centres)
            {
                WallPiece(bag, brickRed, left, c - wide / 2, 0, h, wz);
                WallPiece(bag, brickRed, c - wide / 2, c + wide / 2, 0, sill, wz);
                WallPiece(bag, brickRed, c - wide / 2, c + wide / 2, head, h, wz);
                // Стальные рамы: контур и переплёт.
                float y0 = floor + sill, y1 = floor + head, x0 = c - wide / 2, x1 = c + wide / 2;
                bag.Box(iron, new Vector3(x0, y0, wz - 0.03f), new Vector3(x1, y0 + 0.06f, wz + 0.06f));
                bag.Box(iron, new Vector3(x0, y1 - 0.06f, wz - 0.03f), new Vector3(x1, y1, wz + 0.06f));
                bag.Box(iron, new Vector3(x0, y0, wz - 0.03f), new Vector3(x0 + 0.06f, y1, wz + 0.06f));
                bag.Box(iron, new Vector3(x1 - 0.06f, y0, wz - 0.03f), new Vector3(x1, y1, wz + 0.06f));
                for (int m = 1; m < 3; m++)
                {
                    float mx = x0 + (x1 - x0) * m / 3;
                    bag.Box(iron, new Vector3(mx - 0.02f, y0, wz - 0.02f), new Vector3(mx + 0.02f, y1, wz + 0.04f));
                }
                for (int m = 1; m < 3; m++)
                {
                    float my = y0 + (y1 - y0) * m / 3;
                    bag.Box(iron, new Vector3(x0, my - 0.02f, wz - 0.02f), new Vector3(x1, my + 0.02f, wz + 0.04f));
                }
                // Подоконник.
                bag.Box(concrete, new Vector3(x0 - 0.05f, y0 - 0.05f, wz), new Vector3(x1 + 0.05f, y0, wz + 0.25f));
                left = c + wide / 2;
            }
            WallPiece(bag, brickRed, left, x, 0, h, wz);
            // Город за окнами.
            Panel(bag, city, new Vector3(0, floor + 1.9f, wz - 1.2f), Vector3.forward, 2 * x + 4, 4.6f);

            // Двутавровые балки и трубы под потолком.
            for (float bx = -x + 1.2f; bx < x; bx += 2.4f)
            {
                bag.Box(iron, new Vector3(bx - 0.1f, floor + h - 0.32f, -z), new Vector3(bx + 0.1f, floor + h - 0.29f, z));
                bag.Box(iron, new Vector3(bx - 0.015f, floor + h - 0.29f, -z), new Vector3(bx + 0.015f, floor + h, z));
            }
            bag.Mesh(pipe, Cylinder, Matrix4x4.TRS(new Vector3(-x, floor + h - 0.55f, z - 0.55f), Quaternion.Euler(0, 0, -90), new Vector3(0.24f, 2 * x, 0.24f)));
            for (float px = -x + 1.5f; px < x; px += 3f)
                bag.Box(iron, new Vector3(px - 0.03f, floor + h - 0.55f, z - 0.58f), new Vector3(px + 0.03f, floor + h, z - 0.52f));
            foreach (float py in new[] { 2.75f, 2.95f })
                bag.Mesh(iron, Cylinder, Matrix4x4.TRS(new Vector3(-x, floor + py, -z + 0.12f), Quaternion.Euler(0, 0, -90), new Vector3(0.045f, 2 * x, 0.045f)));
            bag.Mesh(pipe, Cylinder, Matrix4x4.TRS(new Vector3(x - 0.15f, floor, z - 0.15f), Quaternion.identity, new Vector3(0.06f, h, 0.06f)));

            // Гирлянды: провис между стенами, лампочки через полметра.
            foreach (float gz in new[] { -2.6f, 0f, 2.6f })
                Garland(bag, new Vector3(-x, floor + h - 0.35f, gz), new Vector3(x, floor + h - 0.35f, gz + 0.4f), 0.32f);
            // Тёплый свет гирлянд: по точечному источнику на каждую четверть каждой нити.
            foreach (float gz in new[] { -2.6f, 0f, 2.6f })
                foreach (float gx in new[] { -3.6f, -1.2f, 1.2f, 3.6f })
                    Point(new Vector3(gx, floor + h - 0.6f, gz), new Color(1f, 0.72f, 0.42f), 0.9f, 4.5f);

            // Неон «LOFT» на кирпиче, диван с подушками, столик, стеллаж, торшер.
            Sign(bag, neonWarm, new Vector3(-2.6f, floor + 2.35f, z - 0.03f), Vector3.back, 2.0f, 0.62f);
            var sofa = new Vector3(x - 1.2f, floor, 0.4f);
            bag.Box(fabric, sofa + new Vector3(-0.45f, 0.15f, -1.2f), sofa + new Vector3(0.45f, 0.45f, 1.2f));
            bag.Box(fabric, sofa + new Vector3(0.25f, 0.45f, -1.2f), sofa + new Vector3(0.5f, 0.95f, 1.2f));
            foreach (float s in new[] { -1f, 1f })
                bag.Box(fabric, sofa + new Vector3(-0.45f, 0.15f, s * 1.2f - 0.12f), sofa + new Vector3(0.5f, 0.65f, s * 1.2f + 0.12f));
            bag.Box(black, sofa + new Vector3(-0.42f, 0, -1.15f), sofa + new Vector3(0.45f, 0.15f, 1.15f));
            for (int c = 0; c < 3; c++)
                bag.Box(leather, sofa + new Vector3(0.05f, 0.45f, -1.0f + c * 0.72f), sofa + new Vector3(0.22f, 0.8f, -0.45f + c * 0.72f));
            var coffee = new Vector3(x - 2.4f, floor, 0.4f);
            bag.Box(darkWood, coffee + new Vector3(-0.35f, 0.4f, -0.6f), coffee + new Vector3(0.35f, 0.45f, 0.6f));
            foreach (float s in new[] { -1f, 1f })
                bag.Box(iron, coffee + new Vector3(-0.32f, 0, s * 0.55f - 0.02f), coffee + new Vector3(0.32f, 0.4f, s * 0.55f + 0.02f));
            Shelf(bag, new Vector3(2.4f, floor, z - 0.2f));
            Shelf(bag, new Vector3(3.9f, floor, z - 0.2f));
            bag.Box(leather, new Vector3(2.75f, floor, -0.9f), new Vector3(5.4f, floor + 0.008f, 1.7f));
            Armchair(bag, new Vector3(3.6f, floor, -1.55f), coffee);
            var lampBase = new Vector3(x - 0.5f, floor, -1.5f);
            bag.Mesh(iron, Cylinder, Matrix4x4.TRS(lampBase, Quaternion.identity, new Vector3(0.15f, 0.03f, 0.15f)));
            bag.Mesh(iron, Cylinder, Matrix4x4.TRS(lampBase, Quaternion.identity, new Vector3(0.015f, 1.55f, 0.015f)));
            bag.Mesh(bulb, Sphere, Matrix4x4.TRS(lampBase + Up(1.55f), Quaternion.identity, Vector3.one * 0.16f));
            Point(lampBase + Up(1.5f), new Color(1f, 0.8f, 0.55f), 0.8f, 3.5f);
            Plant(bag, new Vector3(-x + 0.5f, floor, z - 0.5f), 1.1f);
            Plant(bag, new Vector3(x - 0.5f, floor, -z + 0.6f), 1.1f);
            Plant(bag, new Vector3(-x + 0.55f, floor, -z + 0.6f), 1.3f);
            Plant(bag, new Vector3(x - 0.55f, floor, z - 0.6f), 0.9f);

            // Скамья под средним окном: деревянный короб и кожаная подушка — зрители сидят лицом к столу.
            bag.Box(darkWood, new Vector3(-1.1f, floor, -z + 0.08f), new Vector3(1.1f, floor + 0.42f, -z + 0.5f));
            bag.Box(leather, new Vector3(-1.05f, floor + 0.42f, -z + 0.1f), new Vector3(1.05f, floor + 0.5f, -z + 0.48f));

            // Торцевая бетонная стена: стойка с киями; по бокам — высокие столики с табуретами под лампами.
            CueRack(bag, new Vector3(-x + 0.04f, floor, 0), Vector3.right);
            foreach (float s in new[] { -1f, 1f })
            {
                var high = new Vector3(-x + 1.5f, floor, s * 2.0f);
                HighTable(bag, high);
                Pendant(bag, new Vector3(high.x, floor + h, high.z), 1.5f, new Color(1f, 0.74f, 0.45f), 1.5f);
            }

            // Консоль под вывеской: железная рама, столешница, на ней пиво, стопка книг, растение; внизу — ящики.
            var console = new Vector3(-2.6f, floor, z - 0.25f);
            bag.Box(darkWood, console + new Vector3(-1.0f, 0.82f, -0.2f), console + new Vector3(1.0f, 0.86f, 0.2f));
            bag.Box(darkWood, console + new Vector3(-0.97f, 0.16f, -0.18f), console + new Vector3(0.97f, 0.19f, 0.18f));
            foreach (float s in new[] { -0.97f, 0.97f })
                foreach (float d in new[] { -0.18f, 0.18f })
                    bag.Box(iron, console + new Vector3(s - 0.02f, 0, d - 0.02f), console + new Vector3(s + 0.02f, 0.82f, d + 0.02f));
            int brand = random.Next(HallArt.Beers.Length);
            for (int i = 0; i < 4; i++) Beer(bag, brand, console + new Vector3(-0.85f + i * 0.075f, 0.86f, 0));
            float stack = 0.86f;
            foreach (var (material, thick) in new[] { (leather, 0.05f), (fabric, 0.04f), (darkWood, 0.035f) })
            {
                bag.Box(material, console + new Vector3(0.2f, stack, -0.12f), console + new Vector3(0.48f, stack + thick, 0.09f));
                stack += thick;
            }
            Plant(bag, console + new Vector3(0.78f, 0.86f, 0), 0.4f);
            foreach (float cx in new[] { -0.55f, 0.1f })
                bag.Box(darkWood, console + new Vector3(cx, 0.19f, -0.15f), console + new Vector3(cx + 0.5f, 0.5f, 0.15f));

            Ambient(new Color(0.2f, 0.19f, 0.2f), new Color(0.17f, 0.15f, 0.14f), new Color(0.1f, 0.09f, 0.08f));
            Fill(new Color(0.7f, 0.8f, 1f), 0.4f);
            if (lamp != null) lamp.Tune(3f, new Color(1f, 0.88f, 0.7f));
        }

        // ---------- Детали ----------

        private static Vector3 Up(float height) => Vector3.up * height;

        private static Vector3 Min(Vector3 a, Vector3 b) => Vector3.Min(a, b);
        private static Vector3 Max(Vector3 a, Vector3 b) => Vector3.Max(a, b);

        // Четыре стены по периметру на уровне пола: начало, конец, нормаль внутрь.
        private IEnumerable<(Vector3, Vector3, Vector3)> Walls(float x, float z)
        {
            yield return (new Vector3(-x, floor, -z), new Vector3(x, floor, -z), Vector3.forward);
            yield return (new Vector3(x, floor, z), new Vector3(-x, floor, z), Vector3.back);
            yield return (new Vector3(-x, floor, z), new Vector3(-x, floor, -z), Vector3.right);
            yield return (new Vector3(x, floor, -z), new Vector3(x, floor, z), Vector3.left);
        }

        private void Room(Bag bag, float x, float z, float h, Material floorMaterial, Material longWalls, Material endWalls, Material ceiling)
        {
            bag.Quad(floorMaterial, new Vector3(-x, floor, -z), new Vector3(x, floor, -z), new Vector3(x, floor, z), new Vector3(-x, floor, z), Vector3.up);
            bag.Quad(ceiling, new Vector3(-x, floor + h, -z), new Vector3(x, floor + h, -z), new Vector3(x, floor + h, z), new Vector3(-x, floor + h, z), Vector3.down);
            foreach (var (from, to, inward) in Walls(x, z))
                bag.Quad(Mathf.Abs(inward.z) > 0.5f ? longWalls : endWalls, from, to, to + Up(h), from + Up(h), inward);
        }

        // Кусок стены с окнами (плоскость z = wz, лицом в комнату) от x0 до x1 по высоте от y0 до y1 над полом.
        private void WallPiece(Bag bag, Material material, float x0, float x1, float y0, float y1, float wz)
        {
            if (x1 - x0 < 1e-3f || y1 - y0 < 1e-3f) return;
            bag.Quad(material, new Vector3(x0, floor + y0, wz), new Vector3(x1, floor + y0, wz), new Vector3(x1, floor + y1, wz),
                new Vector3(x0, floor + y1, wz), Vector3.forward);
        }

        // Светодиодный борт: чёрный короб с кантом сверху, на обеих гранях — экран из целых плашек HallArt.BoardTile
        // (картинка — две плашки, u = длина / две плашки).
        private void Board(Bag bag, Vector3 from, Vector3 to, Vector3 inward)
        {
            const float thick = 0.12f, foot = 0.06f;
            float height = foot + HallArt.BoardHeight + 0.04f;
            var half = inward * (thick / 2);
            bag.Box(black, Vector3.Min(from - half, to + half), Vector3.Max(from - half, to + half + Up(height)));
            bag.Box(black, Vector3.Min(from - half * 1.5f, to + half * 1.5f) + Up(height), Vector3.Max(from - half * 1.5f, to + half * 1.5f) + Up(height + 0.025f));
            float length = (to - from).magnitude;
            var screenHeight = Up(HallArt.BoardHeight);
            foreach (float side in new[] { 1f, -1f })
            {
                var offset = inward * (thick / 2 + 0.002f) * side + Up(foot);
                // Надпись читается слева направо для того, кто смотрит на грань: a→b вдоль Cross(лицо, вверх).
                bool forward = Vector3.Dot(to - from, Vector3.Cross(inward * side, Vector3.up)) > 0;
                var a = forward ? from : to;
                var b = forward ? to : from;
                bag.Quad(boards, a + offset, b + offset, b + offset + screenHeight, a + offset + screenHeight, inward * side,
                    Vector2.zero, new Vector2(length / (2 * HallArt.BoardTile), 1));
            }
        }

        // Плоская светящаяся панель (табло, город за окном) с картинкой 0..1.
        private void Panel(Bag bag, Material material, Vector3 centre, Vector3 facing, float width, float height)
        {
            // «Вправо» для того, кто смотрит на панель: Cross(лицо, вверх) — иначе картинка зеркальная.
            var right = Vector3.Cross(facing, Vector3.up).normalized;
            var a = centre - right * (width / 2) - Vector3.up * (height / 2);
            var b = centre + right * (width / 2) - Vector3.up * (height / 2);
            bag.Quad(material, a, b, b + Vector3.up * height, a + Vector3.up * height, facing, Vector2.zero, Vector2.one);
        }

        // Неоновая вывеска на чёрной подложке.
        private void Sign(Bag bag, Material material, Vector3 centre, Vector3 facing, float width, float height)
        {
            var right = Vector3.Cross(Vector3.up, facing).normalized;
            bag.Box(black, Vector3.Min(centre - right * (width / 2 + 0.05f) - Vector3.up * (height / 2 + 0.05f) - facing * 0.02f,
                    centre + right * (width / 2 + 0.05f) + Vector3.up * (height / 2 + 0.05f)),
                Vector3.Max(centre - right * (width / 2 + 0.05f) - Vector3.up * (height / 2 + 0.05f) - facing * 0.02f,
                    centre + right * (width / 2 + 0.05f) + Vector3.up * (height / 2 + 0.05f)));
            Panel(bag, material, centre + facing * 0.003f, facing, width, height);
        }

        private void Pendant(Bag bag, Vector3 ceiling, float drop, Color color, float intensity)
        {
            var low = ceiling - Vector3.up * drop;
            bag.Mesh(black, Cylinder, Matrix4x4.TRS(low, Quaternion.identity, new Vector3(0.006f, drop, 0.006f)));
            bag.Mesh(iron, Shade, Matrix4x4.TRS(low - Vector3.up * 0.2f, Quaternion.identity, Vector3.one));
            bag.Mesh(bulb, Sphere, Matrix4x4.TRS(low - Vector3.up * 0.17f, Quaternion.identity, Vector3.one * 0.09f));
            Point(low - Vector3.up * 0.3f, color, intensity, 3.5f);
        }

        private void Sconce(Bag bag, Vector3 at, Vector3 facing)
        {
            var right = Vector3.Cross(Vector3.up, facing);
            bag.Box(darkWood, Vector3.Min(at - right * 0.08f - Vector3.up * 0.12f, at + right * 0.08f + Vector3.up * 0.12f + facing * 0.03f),
                Vector3.Max(at - right * 0.08f - Vector3.up * 0.12f, at + right * 0.08f + Vector3.up * 0.12f + facing * 0.03f));
            bag.Mesh(bulb, Sphere, Matrix4x4.TRS(at + facing * 0.12f + Vector3.up * 0.05f, Quaternion.identity, Vector3.one * 0.12f));
            Point(at + facing * 0.3f, new Color(1f, 0.72f, 0.45f), 1.3f, 4f);
        }

        // Спот в потолке у стены: чёрный стакан со светящимся низом, свет вниз и к стене.
        private void Washer(Bag bag, Vector3 ceiling, Vector3 inward)
        {
            bag.Mesh(black, Cylinder, Matrix4x4.TRS(ceiling - Up(0.07f), Quaternion.identity, new Vector3(0.05f, 0.07f, 0.05f)));
            bag.Mesh(bulb, Cylinder, Matrix4x4.TRS(ceiling - Up(0.075f), Quaternion.identity, new Vector3(0.035f, 0.006f, 0.035f)));
            Spot(ceiling - Up(0.1f), Vector3.down - inward * 0.45f, new Color(1f, 0.74f, 0.48f), 3.4f, 5.5f, 105f);
        }

        // Пиво на полке: один ряд, сорта группами по 3–5 бутылок, между группами просвет 15–35 см, этикеткой в зал.
        private void BeerRow(Bag bag, float x0, float x1, float shelfY, float wallZ)
        {
            const float pitch = 0.072f;
            int last = -1;
            float x = x0 + (float)random.NextDouble() * 0.15f;
            while (x < x1)
            {
                int beer;
                do beer = random.Next(HallArt.Beers.Length); while (beer == last);
                last = beer;
                int count = 3 + random.Next(3);
                for (int i = 0; i < count && x < x1; i++, x += pitch)
                    Beer(bag, beer, new Vector3(x, shelfY, wallZ - 0.15f));
                x += 0.15f + (float)random.NextDouble() * 0.2f;
            }
        }

        private void Beer(Bag bag, int index, Vector3 at)
        {
            var beer = HallArt.Beers[index];
            // Перед этикетки (u = 0,5) у тела вращения смотрит в −x; поворот на −90° — в зал (−z), плюс небрежность ±12°.
            var m = Matrix4x4.TRS(at, Quaternion.Euler(0, -90 + ((float)random.NextDouble() - 0.5f) * 24, 0), Vector3.one);
            bag.Mesh(bottles[beer.Glass], BeerGlass, m);
            bag.Mesh(beer.Cap == 1 ? gold : beer.Cap == 2 ? black : chrome, BeerCap, m);
            float w = 1f / HallArt.LabelColumns, cellH = 1f / HallArt.LabelRows;
            float u0 = index % HallArt.LabelColumns * w, v0 = index / HallArt.LabelColumns * cellH;
            bag.Mesh(labels, BodyLabel, m * Matrix4x4.Translate(Up(HallArt.BodyLabelBottom)), new Vector4(w, cellH * HallArt.BodyV, u0, v0));
            bag.Mesh(labels, NeckLabel, m * Matrix4x4.Translate(Up(HallArt.NeckLabelBottom)),
                new Vector4(w, cellH * (HallArt.NeckV1 - HallArt.NeckV0), u0, v0 + cellH * HallArt.NeckV0));
        }

        // Кожаное кресло на коротких ножках, смотрит на точку lookAt (перед кресла — локальный −z).
        private void Armchair(Bag bag, Vector3 at, Vector3 lookAt)
        {
            var dir = lookAt - at;
            var r = Quaternion.Euler(0, Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg, 0);
            void Part(Material material, Vector3 min, Vector3 max) =>
                bag.Mesh(material, UnitBox, Matrix4x4.TRS(at + r * ((min + max) / 2), r, max - min));
            Part(leather, new Vector3(-0.42f, 0.12f, -0.4f), new Vector3(0.42f, 0.4f, 0.4f));
            Part(leather, new Vector3(-0.36f, 0.4f, -0.42f), new Vector3(0.36f, 0.5f, 0.26f));
            Part(leather, new Vector3(-0.42f, 0.12f, 0.25f), new Vector3(0.42f, 0.95f, 0.45f));
            Part(leather, new Vector3(-0.5f, 0.12f, -0.4f), new Vector3(-0.36f, 0.66f, 0.45f));
            Part(leather, new Vector3(0.36f, 0.12f, -0.4f), new Vector3(0.5f, 0.66f, 0.45f));
            foreach (var (lx, lz) in new[] { (-0.45f, -0.36f), (0.45f, -0.36f), (-0.45f, 0.41f), (0.45f, 0.41f) })
                Part(darkWood, new Vector3(lx - 0.025f, 0, lz - 0.025f), new Vector3(lx + 0.025f, 0.12f, lz + 0.025f));
        }

        // Барный табурет: опора, стойка, подножка, сиденье.
        private void Stool(Bag bag, Vector3 at, Material legs, Material seat)
        {
            bag.Mesh(legs, Cylinder, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(0.2f, 0.02f, 0.2f)));
            bag.Mesh(legs, Cylinder, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(0.025f, 0.72f, 0.025f)));
            bag.Mesh(legs, Cylinder, Matrix4x4.TRS(at + Up(0.27f), Quaternion.identity, new Vector3(0.15f, 0.012f, 0.15f)));
            bag.Mesh(seat, Cylinder, Matrix4x4.TRS(at + Up(0.72f), Quaternion.identity, new Vector3(0.19f, 0.07f, 0.19f)));
        }

        // Высокий столик на одной ноге и три табурета вокруг.
        private void HighTable(Bag bag, Vector3 at)
        {
            bag.Mesh(iron, Cylinder, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(0.24f, 0.025f, 0.24f)));
            bag.Mesh(iron, Cylinder, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(0.035f, 1.02f, 0.035f)));
            bag.Mesh(darkWood, Cylinder, Matrix4x4.TRS(at + Up(1.02f), Quaternion.identity, new Vector3(0.38f, 0.04f, 0.38f)));
            foreach (float a in new[] { 30f, 150f, 270f })
                Stool(bag, at + Quaternion.Euler(0, a, 0) * Vector3.forward * 0.62f, iron, darkWood);
        }

        // Растение в кадке: стебли и несколько крон разного размера вместо одного шара.
        private void Plant(Bag bag, Vector3 at, float size)
        {
            bag.Mesh(black, Cylinder, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(0.2f, 0.42f, 0.2f) * size));
            for (int k = 0; k < 7; k++)
            {
                float a = k * 2.4f, spread = k == 0 ? 0 : 0.17f * size;
                var top = at + new Vector3(Mathf.Cos(a) * spread, (0.6f + 0.11f * k + (float)random.NextDouble() * 0.15f) * size, Mathf.Sin(a) * spread);
                var stem = top - (at + Up(0.4f * size));
                bag.Mesh(plant, Cylinder, Matrix4x4.TRS(at + Up(0.4f * size), Quaternion.FromToRotation(Vector3.up, stem), new Vector3(0.012f, stem.magnitude, 0.012f)));
                bag.Mesh(plant, Sphere, Matrix4x4.TRS(top, Quaternion.Euler(0, k * 50, 0), new Vector3(0.42f, 0.3f, 0.42f) * size * (1 - 0.06f * k)));
            }
        }

        // Стойка с киями на стене: задник, верхняя планка, подставка, восемь киёв из скинов. facing — от стены в зал.
        private void CueRack(Bag bag, Vector3 wall, Vector3 facing)
        {
            var right = Vector3.Cross(Vector3.up, facing);
            void Slab(float y0, float y1, float depth)
            {
                var a = wall - right * 0.8f + Up(y0);
                var b = wall + right * 0.8f + facing * depth + Up(y1);
                bag.Box(darkWood, Vector3.Min(a, b), Vector3.Max(a, b));
            }
            Slab(0.3f, 1.95f, 0.05f);
            Slab(1.45f, 1.52f, 0.14f);
            Slab(0.3f, 0.38f, 0.16f);
            if (looks == null) return;
            for (int c = 0; c < 8; c++)
                bag.Mesh(looks.Cues[c % looks.Cues.Length].Material, Cue,
                    Matrix4x4.TRS(wall + right * (-0.7f + c * 0.2f) + facing * 0.1f + Up(1.88f), Quaternion.Euler(180, 0, 0), Vector3.one));
        }

        // Световой короб над столом, как на трансляции: рама, 8 панелей вниз, тросы к поперечинам фермы, споты по полу
        // вокруг стола. Выше 2,2 м над сукном — камера сверху его срезает.
        private void Canopy(Bag bag, float rig)
        {
            const float w = 2.6f, d = 1.6f, y = 2.7f, bar = 0.06f;
            foreach (float s in new[] { -1f, 1f })
                bag.Box(black, new Vector3(-w, y, s * d - bar), new Vector3(w, y + 0.2f, s * d + bar));
            foreach (float cx in new[] { -w, -w / 2, 0, w / 2, w })
                bag.Box(black, new Vector3(cx - bar, y, -d), new Vector3(cx + bar, y + 0.2f, d));
            bag.Box(black, new Vector3(-w, y + 0.1f, -bar), new Vector3(w, y + 0.2f, bar));
            for (int i = 0; i < 4; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float x0 = -w + i * w / 2 + bar, x1 = -w + (i + 1) * w / 2 - bar;
                    float z0 = s > 0 ? bar : -d + bar, z1 = s > 0 ? d - bar : -bar;
                    bag.Quad(panel, new Vector3(x0, y + 0.03f, z0), new Vector3(x1, y + 0.03f, z0), new Vector3(x1, y + 0.03f, z1),
                        new Vector3(x0, y + 0.03f, z1), Vector3.down);
                }
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    var corner = new Vector3(sx * w, y + 0.2f, sz * d);
                    bag.Mesh(black, Cylinder, Matrix4x4.TRS(corner, Quaternion.identity, new Vector3(0.008f, rig - corner.y, 0.008f)));
                    Spot(new Vector3(sx * w, y - 0.05f, sz * d), new Vector3(sx * 0.5f, -1, sz * 0.4f), new Color(0.95f, 0.97f, 1f), 14f, 9f, 110f);
                }
        }

        private void Shelf(Bag bag, Vector3 at)
        {
            foreach (float s in new[] { -0.7f, 0.7f })
                bag.Box(iron, at + new Vector3(s - 0.02f, 0, -0.3f), at + new Vector3(s + 0.02f, 2.2f, 0.02f));
            for (int k = 0; k < 5; k++)
            {
                float y = 0.1f + k * 0.5f;
                bag.Box(darkWood, at + new Vector3(-0.7f, y, -0.3f), at + new Vector3(0.7f, y + 0.03f, 0.02f));
                if (k == 4) break;
                for (float bx = -0.62f; bx < 0.55f; bx += 0.12f + (float)random.NextDouble() * 0.2f)
                {
                    float hb = 0.18f + (float)random.NextDouble() * 0.15f;
                    var material = random.NextDouble() < 0.3 ? plant : random.NextDouble() < 0.5 ? leather : bottles[random.Next(bottles.Length)];
                    bag.Box(material, at + new Vector3(bx, y + 0.03f, -0.24f), at + new Vector3(bx + 0.06f + (float)random.NextDouble() * 0.06f, y + 0.03f + hb, -0.06f));
                }
            }
        }

        private void Garland(Bag bag, Vector3 from, Vector3 to, float sag)
        {
            const int steps = 24;
            var previous = from;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                var p = Vector3.Lerp(from, to, t) - Vector3.up * (sag * 4 * t * (1 - t));
                var d = p - previous;
                bag.Mesh(black, Cylinder, Matrix4x4.TRS(previous, Quaternion.FromToRotation(Vector3.up, d), new Vector3(0.004f, d.magnitude, 0.004f)));
                if (i % 2 == 0 && i < steps)
                    bag.Mesh(garlandBulb, Sphere, Matrix4x4.TRS(p - Vector3.up * 0.04f, Quaternion.identity, Vector3.one * 0.05f));
                previous = p;
            }
        }

        // Зрители: туловище и голова, цвет — пиксель палитры (одежда 0–11, кожа 12–15), часть мест пустует.
        private Mesh Crowd(List<(Vector3 at, float yaw)> seats)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            void Add(Mesh part, Matrix4x4 m, int paletteIndex)
            {
                int start = vertices.Count;
                var u = new Vector2((paletteIndex + 0.5f) / 16f, 0.5f);
                var nm = m.inverse.transpose;
                foreach (var v in part.vertices) vertices.Add(m.MultiplyPoint3x4(v));
                foreach (var n in part.normals) normals.Add(nm.MultiplyVector(n).normalized);
                for (int i = 0; i < part.vertexCount; i++) uv.Add(u);
                foreach (int t in part.triangles) triangles.Add(start + t);
            }
            foreach (var (at, yaw) in seats)
            {
                if (random.NextDouble() < 0.1) continue;
                float scale = 0.9f + (float)random.NextDouble() * 0.18f;
                var jitter = new Vector3((float)random.NextDouble() - 0.5f, 0, (float)random.NextDouble() - 0.5f) * 0.12f;
                var rotation = Quaternion.Euler(0, yaw + ((float)random.NextDouble() - 0.5f) * 30, 0);
                var basePoint = at + jitter;
                Add(Torso, Matrix4x4.TRS(basePoint, rotation, Vector3.one * scale), random.Next(12));
                Add(Sphere, Matrix4x4.TRS(basePoint + Vector3.up * 0.62f * scale, rotation, Vector3.one * 0.2f * scale), 12 + random.Next(4));
            }
            var mesh = new Mesh { name = "Crowd", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Свет и окружение ----------

        private void Point(Vector3 at, Color color, float intensity, float range)
        {
            var light = MakeLight("Point", at);
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        private void Spot(Vector3 at, Vector3 direction, Color color, float intensity, float range, float angle)
        {
            var light = MakeLight("Spot", at);
            light.transform.localRotation = Quaternion.LookRotation(direction);
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * 0.6f;
            light.shadows = LightShadows.None;
        }

        // Мягкая заливка зала без теней: корпус стола и мебель не проваливаются в черноту.
        private void Fill(Color color, float intensity)
        {
            var light = MakeLight("Fill", Vector3.zero);
            light.transform.localRotation = Quaternion.Euler(35, -30, 0);
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        private Light MakeLight(string name, Vector3 at)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            generated.Add(go);
            return go.AddComponent<Light>();
        }

        private static void Ambient(Color sky, Color equator, Color ground)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
        }

        private void Clear()
        {
            foreach (var o in generated)
            {
                if (o == null) continue;
                if (Application.isPlaying) Destroy(o);
                else DestroyImmediate(o);
            }
            generated.Clear();
            builtFor = null;
        }

        // ---------- Заготовки мешей (общие на все залы) ----------

        private static Mesh cylinder, sphere, beerGlass, beerCap, bodyLabel, neckLabel, shade, torso, cue, unitBox;

        // Цилиндр радиуса 1 и высоты 1 вдоль +Y от нуля.
        private static Mesh Cylinder => cylinder != null ? cylinder : cylinder = Shapes.Lathe("Cylinder",
            new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }, 20, 1, 1);

        // Сфера диаметра 1 с центром в нуле.
        private static Mesh Sphere
        {
            get
            {
                if (sphere != null) return sphere;
                var profile = new List<Vector2>();
                for (int k = 0; k <= 10; k++)
                {
                    float a = Mathf.PI * k / 10;
                    profile.Add(new Vector2(-0.5f * Mathf.Cos(a), 0.5f * Mathf.Sin(a)));
                }
                return sphere = Shapes.Lathe("Sphere", profile, 16, 1, 1, 80);
            }
        }

        // Пивная бутылка 0,33 л (лонгнек, 22,5 см): фаска у дна, плавные плечи, венчик под кронен-пробку.
        private static Mesh BeerGlass
        {
            get
            {
                if (beerGlass != null) return beerGlass;
                var profile = new List<Vector2> { new Vector2(0, 0), new Vector2(0, 0.027f), new Vector2(0.004f, 0.031f), new Vector2(0.12f, 0.031f) };
                for (int k = 1; k <= 8; k++)
                {
                    float t = k / 8f;
                    profile.Add(new Vector2(0.12f + 0.058f * t, 0.0128f + 0.0182f * (0.5f + 0.5f * Mathf.Cos(Mathf.PI * t))));
                }
                profile.AddRange(new[] { new Vector2(0.212f, 0.0128f), new Vector2(0.2125f, 0.0146f), new Vector2(0.218f, 0.0146f), new Vector2(0.2185f, 0.0125f) });
                return beerGlass = Shapes.Lathe("Beer", profile, 16, 1, 1, 40);
            }
        }

        private static Mesh BeerCap => beerCap != null ? beerCap : beerCap = Shapes.Lathe("BeerCap", new[]
        {
            new Vector2(0.2165f, 0.0149f), new Vector2(0.2235f, 0.0149f), new Vector2(0.2248f, 0.013f), new Vector2(0.225f, 0),
        }, 16, 1, 1, 40);

        // Кольца этикеток от нуля вверх: u — по окружности 0..1, v — по высоте 0..1 (ячейку атласа задаёт Bag.Mesh).
        private static Mesh BodyLabel => bodyLabel != null ? bodyLabel : bodyLabel = Band("BodyLabel", HallArt.BodyLabelRadius, HallArt.BodyLabelHeight);
        private static Mesh NeckLabel => neckLabel != null ? neckLabel : neckLabel = Band("NeckLabel", HallArt.NeckLabelRadius, HallArt.NeckLabelHeight);
        private static Mesh Band(string name, float radius, float height) =>
            Shapes.Lathe(name, new[] { new Vector2(0, radius), new Vector2(height, radius) }, 24, 1, 1 / height);

        private static Mesh Shade => shade != null ? shade : shade = Shapes.Lathe("Shade", new[]
        {
            new Vector2(0, 0.2f), new Vector2(0.02f, 0.19f), new Vector2(0.12f, 0.08f), new Vector2(0.19f, 0.035f), new Vector2(0.2f, 0),
        }, 24, 1, 1, 60);

        private static Mesh Torso => torso != null ? torso : torso = Shapes.Lathe("Torso", new[]
        {
            new Vector2(0, 0), new Vector2(0, 0.17f), new Vector2(0.22f, 0.19f), new Vector2(0.42f, 0.18f), new Vector2(0.5f, 0.12f),
            new Vector2(0.54f, 0.05f), new Vector2(0.54f, 0),
        }, 8, 1, 1, 60);

        private static Mesh Cue => cue != null ? cue : cue = Shapes.Lathe("Cue", CueArt.Profile(), 16, 1, 1 / (float)Physics.CueClearance.CueLength, 30);

        private static Mesh UnitBox
        {
            get
            {
                if (unitBox != null) return unitBox;
                var v = new List<Vector3>();
                var t = new List<int>();
                Shapes.Box(v, t, -Vector3.one * 0.5f, Vector3.one * 0.5f);
                unitBox = new Mesh { name = "UnitBox", hideFlags = HideFlags.DontSave };
                unitBox.SetVertices(v);
                unitBox.SetTriangles(t, 0);
                unitBox.RecalculateNormals();
                var uv = new Vector2[v.Count];
                for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].x + v[i].z, v[i].y);
                unitBox.uv = uv;
                return unitBox;
            }
        }

        /// <summary>
        /// Сборщик: всё одного материала — в один меш. Грани с проекцией развёртки в метрах по главной оси нормали,
        /// материал задаёт, сколько метров на текстуру.
        /// </summary>
        private sealed class Bag
        {
            private sealed class Part
            {
                public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
                public readonly List<Vector2> UV = new List<Vector2>();
                public readonly List<int> T = new List<int>();
            }

            private readonly Dictionary<Material, Part> parts = new Dictionary<Material, Part>();

            private Part Of(Material material)
            {
                if (!parts.TryGetValue(material, out var part)) parts[material] = part = new Part();
                return part;
            }

            public void Quad(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
            {
                var n = facing.normalized;
                Quad(material, a, b, c, d, facing, Project(a, n), Project(b, n), Project(c, n), Project(d, n));
            }

            // Четырёхугольник с картинкой: uv0 — у a, uv1 — у c.
            public void Quad(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Vector2 uv0, Vector2 uv1) =>
                Quad(material, a, b, c, d, facing, uv0, new Vector2(uv1.x, uv0.y), uv1, new Vector2(uv0.x, uv1.y));

            private void Quad(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                if (material == null) return;
                var part = Of(material);
                int i = part.V.Count;
                var n = facing.normalized;
                part.V.Add(a); part.V.Add(b); part.V.Add(c); part.V.Add(d);
                for (int k = 0; k < 4; k++) part.N.Add(n);
                part.UV.Add(ua); part.UV.Add(ub); part.UV.Add(uc); part.UV.Add(ud);
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0;
                part.T.AddRange(flip ? new[] { i, i + 2, i + 1, i, i + 3, i + 2 } : new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            public void Box(Material material, Vector3 min, Vector3 max)
            {
                Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
                Quad(material, P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0), Vector3.back);
                Quad(material, P(1, 0, 1), P(0, 0, 1), P(0, 1, 1), P(1, 1, 1), Vector3.forward);
                Quad(material, P(0, 0, 1), P(0, 0, 0), P(0, 1, 0), P(0, 1, 1), Vector3.left);
                Quad(material, P(1, 0, 0), P(1, 0, 1), P(1, 1, 1), P(1, 1, 0), Vector3.right);
                Quad(material, P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), Vector3.up);
                Quad(material, P(0, 0, 1), P(1, 0, 1), P(1, 0, 0), P(0, 0, 0), Vector3.down);
            }

            public void Mesh(Material material, Mesh mesh, Matrix4x4 m) => Mesh(material, mesh, m, new Vector4(1, 1, 0, 0));

            // uvRect: масштаб (x, y) и сдвиг (z, w) развёртки — ячейка атласа.
            public void Mesh(Material material, Mesh mesh, Matrix4x4 m, Vector4 uvRect)
            {
                if (material == null) return;
                var part = Of(material);
                int start = part.V.Count;
                var nm = m.inverse.transpose;
                foreach (var v in mesh.vertices) part.V.Add(m.MultiplyPoint3x4(v));
                foreach (var n in mesh.normals) part.N.Add(nm.MultiplyVector(n).normalized);
                var uv = mesh.uv;
                for (int i = 0; i < mesh.vertexCount; i++)
                {
                    var t = i < uv.Length ? uv[i] : Vector2.zero;
                    part.UV.Add(new Vector2(t.x * uvRect.x + uvRect.z, t.y * uvRect.y + uvRect.w));
                }
                foreach (int t in mesh.triangles) part.T.Add(start + t);
            }

            private static Vector2 Project(Vector3 p, Vector3 n)
            {
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                return ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }

            public void Build(Transform parent, List<Object> generated)
            {
                foreach (var pair in parts)
                {
                    var part = pair.Value;
                    var mesh = new Mesh { name = pair.Key.name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(part.V);
                    mesh.SetNormals(part.N);
                    mesh.SetUVs(0, part.UV);
                    mesh.SetTriangles(part.T, 0);
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    var go = new GameObject(pair.Key.name) { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    Glow(pair.Key);
                    renderer.sharedMaterial = pair.Key;
                    // Светящееся и толпа теней не дают — иначе споты стола рисуют тени от табло и вывесок.
                    if (pair.Key.IsKeywordEnabled("_EMISSION") || pair.Key.renderQueue >= (int)RenderQueue.Transparent)
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    generated.Add(go);
                    generated.Add(mesh);
                }
            }
        }
    }
}
