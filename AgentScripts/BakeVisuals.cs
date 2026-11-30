using System;
using System.IO;
using System.Linq;
using LocalBarsPool.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Запекание визуала: unity command script run --file AgentScripts/BakeVisuals.cs --entry BakeVisuals.All
// Шары (развёртки с номерами в PNG + наборы BallSet), сукно и дерево (альбедо + нормали), материалы, профиль пост-обработки.
public static class BakeVisuals
{
    const string Textures = "Assets/_Project/Textures";
    const string Materials = "Assets/_Project/Materials";
    const string Sets = "Assets/_Project/BallSets";

    // Цвета пула по WPA: 1 жёлтый, 2 синий, 3 красный, 4 фиолетовый, 5 оранжевый, 6 зелёный, 7 бордовый, 8 чёрный.
    static readonly Color[] PoolColors =
    {
        new Color(0.95f, 0.94f, 0.90f), new Color(1f, 0.76f, 0.04f), new Color(0.04f, 0.17f, 0.68f), new Color(0.82f, 0.06f, 0.06f),
        new Color(0.32f, 0.08f, 0.52f), new Color(1f, 0.42f, 0.04f), new Color(0.03f, 0.45f, 0.17f), new Color(0.42f, 0.05f, 0.07f),
        new Color(0.025f, 0.025f, 0.025f),
    };

    public static string All()
    {
        Folder(Textures); Folder(Textures + "/Balls"); Folder(Materials); Folder(Sets);
        Vector3 east = BallArt.East, north = BallArt.North, up = BallArt.Up;
        var font = Font.CreateDynamicFontFromOSFont(new[] { "Arial Black", "Arial Bold", "Arial" }, 200);
        var glyphs = new Glyphs(font, 200);

        // Шары. Пирамида: классика — кремовые с бордовым битком (референс Дэна), жёлтый биток — второй набор.
        var ivory = new Color(0.93f, 0.90f, 0.82f);
        BallArt.Look Ivory(int b) => new BallArt.Look { Base = ivory, Number = Label(b), Ink = new Color(0.06f, 0.05f, 0.05f), DigitHeight = 0.5f };
        var pyramid = Set("Pyramid", "Классика", b => b == 0
            ? new BallArt.Look { Base = new Color(0.40f, 0.05f, 0.07f), Dots = true, DotColor = new Color(0.14f, 0.02f, 0.03f) }
            : Ivory(b), east, north, up, glyphs);
        var pyramidYellow = Set("PyramidYellow", "Жёлтый биток", b => b == 0
            ? new BallArt.Look { Base = new Color(0.97f, 0.74f, 0.08f), Dots = true, DotColor = new Color(0.75f, 0.25f, 0.02f) }
            : Ivory(b), east, north, up, glyphs);
        // Пул: классика WPA, Black (неон на чёрном), винтаж (1–7 — широкий красный пояс, белые верх и низ; 9–15 янтарные).
        var pool = Set("Pool", "Классика", b => b == 0
            ? new BallArt.Look { Base = PoolColors[0], Dots = true, DotColor = new Color(0.8f, 0.08f, 0.08f) }
            : new BallArt.Look
            {
                Base = b >= 9 ? PoolColors[0] : PoolColors[b], Band = b >= 9 ? PoolColors[b - 8] : (Color?)null,
                Number = Label(b), Disc = true, DigitHeight = 0.42f,
            },
            east, north, up, glyphs);
        var black = new Color(0.02f, 0.02f, 0.025f);
        var poolBlack = Set("PoolBlack", "Black", b => b == 0
            ? new BallArt.Look { Base = new Color(0.95f, 0.95f, 0.93f), Dots = true, DotColor = black }
            : b == 8 ? new BallArt.Look { Base = black, Number = "8", Disc = true }
            : new BallArt.Look
            {
                Base = b > 8 ? black : Neon[b], Band = b > 8 ? Neon[b - 8] : (Color?)null, BandHalfAngle = 36,
                Number = Label(b), Disc = true, DigitHeight = 0.42f,
            },
            east, north, up, glyphs);
        var cream = new Color(0.92f, 0.86f, 0.72f);
        var poolVintage = Set("PoolVintage", "Винтаж", b => b == 0
            ? new BallArt.Look { Base = cream, Dots = true, DotColor = black }
            : b == 8 ? new BallArt.Look { Base = black, Number = "8", Disc = true }
            : b < 8 ? new BallArt.Look { Base = cream, Band = new Color(0.46f, 0.04f, 0.07f), BandHalfAngle = 46, Number = Label(b), Disc = true }
            : new BallArt.Look { Base = new Color(0.98f, 0.66f, 0.08f), Number = Label(b), Disc = true },
            east, north, up, glyphs);

        SurfaceArt.Cloth(1024, out var clothAlbedo, out var clothHeight);
        var clothMap = Png(Textures + "/ClothAlbedo.png", clothAlbedo, 1024, false);
        var clothNormal = Png(Textures + "/ClothNormal.png", SurfaceArt.Normals(clothHeight, 1024, 2.5f), 1024, true);
        Material Cloth(string name, Color color)
        {
            var m = Material("Cloth_" + name, "Universal Render Pipeline/Lit");
            Maps(m, clothMap, clothNormal, 0.6f, 1 / 0.3f);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.1f);
            return m;
        }
        var cloths = new[]
        {
            Skin("Синее", Cloth("Blue", new Color(0.035f, 0.13f, 0.46f))),
            Skin("Зелёное", Cloth("Green", new Color(0.035f, 0.24f, 0.14f))),
            Skin("Бежевое", Cloth("Beige", new Color(0.74f, 0.66f, 0.52f))),
            Skin("Бирюзовое", Cloth("Turquoise", new Color(0.02f, 0.34f, 0.36f))),
        };

        var woods = Woods();
        Material Metal(string name, Color color, float smoothness)
        {
            var m = Material("Metal_" + name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", 1);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }
        var brass = Metal("Brass", new Color(0.74f, 0.56f, 0.30f), 0.62f);
        var chrome = Metal("Chrome", new Color(0.62f, 0.62f, 0.64f), 0.72f);
        var iron = Metal("Iron", new Color(0.13f, 0.13f, 0.14f), 0.45f);
        var finishes = new[]
        {
            new Looks.Finish { Title = "Орех", Wood = woods[0], Metal = brass },
            new Looks.Finish { Title = "Сапелли", Wood = woods[1], Metal = brass },
            new Looks.Finish { Title = "Чёрный лак", Wood = woods[2], Metal = chrome },
            new Looks.Finish { Title = "Светлый дуб", Wood = woods[3], Metal = iron },
            new Looks.Finish { Title = "Рустик", Wood = woods[4], Metal = iron },
        };

        var leather = Material("Leather", "Universal Render Pipeline/Lit");
        leather.SetTexture("_BumpMap", clothNormal);
        leather.SetFloat("_BumpScale", 0.25f);
        leather.EnableKeyword("_NORMALMAP");
        leather.SetTextureScale("_BaseMap", new Vector2(1 / 0.08f, 1 / 0.08f));
        leather.SetColor("_BaseColor", new Color(0.32f, 0.16f, 0.07f));
        leather.SetFloat("_Smoothness", 0.5f);

        var netMap = Png(Textures + "/Net.png", SurfaceArt.Net(256), 256, false);
        var net = Material("Net", "Universal Render Pipeline/Lit");
        net.SetTexture("_BaseMap", netMap);
        net.SetColor("_BaseColor", new Color(0.86f, 0.80f, 0.68f));
        net.SetFloat("_Smoothness", 0.15f);
        net.SetFloat("_AlphaClip", 1);
        net.SetFloat("_Cutoff", 0.45f);
        net.EnableKeyword("_ALPHATEST_ON");
        net.SetFloat("_Cull", 0);
        net.doubleSidedGI = true;
        net.renderQueue = (int)RenderQueue.AlphaTest;

        // Кии: развёртка 256 по кругу × 2048 по длине, альбедо + металличность/гладкость.
        Folder(Textures + "/Cue");
        Material Cue(string name, CueArt.Design design)
        {
            CueArt.Paint(256, 2048, design, out var albedo, out var metalGloss);
            var m = Material("Cue_" + name, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", Png($"{Textures}/Cue/{name}.png", albedo, 256, false, 2048));
            m.SetTexture("_MetallicGlossMap", Png($"{Textures}/Cue/{name}_MG.png", metalGloss, 256, false, 2048, true));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0);
            m.SetFloat("_Smoothness", 1);
            m.SetFloat("_Metallic", 1);
            m.SetColor("_BaseColor", Color.white);
            return m;
        }
        var maple = new Color(0.86f, 0.70f, 0.47f);
        var ivoryInlay = new Color(0.92f, 0.88f, 0.78f);
        var cues = new[]
        {
            Skin("Классика", Cue("Classic", new CueArt.Design
            {
                Shaft = maple, Joint = new Color(0.03f, 0.03f, 0.03f), Forearm = maple, Point = new Color(0.03f, 0.03f, 0.035f),
                Butt = new Color(0.035f, 0.035f, 0.04f), Sleeve = new Color(0.035f, 0.035f, 0.04f), Ring = ivoryInlay, RingMetal = false,
            })),
            Skin("Чёрный премиум", Cue("BlackPremium", new CueArt.Design
            {
                Shaft = new Color(0.035f, 0.035f, 0.04f), ShaftGloss = 0.6f, Joint = new Color(0.80f, 0.80f, 0.82f), JointMetal = true,
                Forearm = new Color(0.03f, 0.03f, 0.03f), Point = ivoryInlay, Points = 6, Veneers = new[] { black, ivoryInlay },
                Diamonds = true, Diamond = ivoryInlay, DiamondCore = black, Wrap = CueArt.WrapKind.Leather, WrapColor = new Color(0.05f, 0.05f, 0.05f),
                Sleeve = new Color(0.90f, 0.86f, 0.76f), SleeveDiamonds = true,
            })),
            Skin("Русский", Cue("Russian", new CueArt.Design
            {
                Shaft = new Color(0.90f, 0.76f, 0.52f), Joint = new Color(0.85f, 0.65f, 0.32f), JointMetal = true, Forearm = new Color(0.90f, 0.76f, 0.52f),
                Point = new Color(0.22f, 0.08f, 0.04f), Veneers = new[] { ivoryInlay, black }, Butt = new Color(0.20f, 0.07f, 0.035f),
                Sleeve = new Color(0.20f, 0.07f, 0.035f), Ring = new Color(0.85f, 0.65f, 0.32f),
            })),
            Skin("Бордо", Cue("Bordeaux", new CueArt.Design
            {
                Shaft = maple, Joint = ivoryInlay, Forearm = new Color(0.32f, 0.04f, 0.06f), Point = ivoryInlay, Veneers = new[] { black },
                Wrap = CueArt.WrapKind.Linen, WrapColor = new Color(0.90f, 0.90f, 0.88f), WrapColor2 = new Color(0.05f, 0.05f, 0.05f),
                Butt = new Color(0.32f, 0.04f, 0.06f), Sleeve = new Color(0.32f, 0.04f, 0.06f), SleeveDiamonds = true,
                Diamond = ivoryInlay, DiamondCore = new Color(0.32f, 0.04f, 0.06f),
            })),
            Skin("Ночной синий", Cue("NightBlue", new CueArt.Design
            {
                Shaft = maple, Joint = new Color(0.80f, 0.80f, 0.82f), JointMetal = true, Forearm = new Color(0.03f, 0.06f, 0.16f),
                Point = new Color(0.85f, 0.85f, 0.88f), Veneers = new[] { black, new Color(0.35f, 0.55f, 1f) }, Diamonds = true,
                Diamond = new Color(0.35f, 0.55f, 1f), DiamondCore = new Color(0.9f, 0.9f, 0.92f), Wrap = CueArt.WrapKind.Leather,
                WrapColor = new Color(0.03f, 0.05f, 0.12f), Butt = new Color(0.03f, 0.06f, 0.16f), Sleeve = new Color(0.03f, 0.06f, 0.16f),
            })),
        };

        string catalog = "Assets/_Project/Looks.asset";
        var looks = AssetDatabase.LoadAssetAtPath<Looks>(catalog);
        if (looks == null)
        {
            looks = ScriptableObject.CreateInstance<Looks>();
            AssetDatabase.CreateAsset(looks, catalog);
        }
        looks.Cloths = cloths;
        looks.Finishes = finishes;
        looks.PyramidBalls = new[] { pyramid, pyramidYellow };
        looks.PoolBalls = new[] { pool, poolBlack, poolVintage };
        looks.Cues = cues;
        EditorUtility.SetDirty(looks);

        var lacquer = Material("BallLacquer", "Universal Render Pipeline/Complex Lit");
        lacquer.SetColor("_BaseColor", Color.white);
        lacquer.SetFloat("_Smoothness", 0.78f);
        lacquer.SetFloat("_Metallic", 0);
        lacquer.SetFloat("_ClearCoatMask", 1);
        lacquer.SetFloat("_ClearCoatSmoothness", 0.97f);
        lacquer.EnableKeyword("_CLEARCOAT");

        var hood = Material("LampHood", "Universal Render Pipeline/Lit");
        hood.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.05f));
        hood.SetFloat("_Metallic", 0.8f);
        hood.SetFloat("_Smoothness", 0.5f);
        var glow = Material("LampGlow", "Universal Render Pipeline/Lit");
        glow.SetColor("_BaseColor", Color.black);
        glow.SetColor("_EmissionColor", new Color(1f, 0.93f, 0.82f) * 6f);
        glow.EnableKeyword("_EMISSION");
        glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

        Halls();
        Profile();
        AssetDatabase.SaveAssets();
        return $"шары: {looks.PyramidBalls.Length}+{looks.PoolBalls.Length} наборов, сукно {cloths.Length}, отделка {finishes.Length}, кии {cues.Length}";
    }

    // Black: неоновые цвета (1–7 сплошные, 9–15 пояс на чёрном).
    static readonly Color[] Neon =
    {
        Color.white, new Color(1f, 0.86f, 0.05f), new Color(0.05f, 0.38f, 1f), new Color(1f, 0.10f, 0.16f), new Color(1f, 0.36f, 0.70f),
        new Color(1f, 0.50f, 0.05f), new Color(0.10f, 0.86f, 0.36f), new Color(0.62f, 0.28f, 1f),
    };

    static Looks.Skin Skin(string title, Material material) => new Looks.Skin { Title = title, Material = material };

    // Только залы (быстрая доводка): --entry BakeVisuals.HallOnly
    public static string HallOnly()
    {
        Halls();
        AssetDatabase.SaveAssets();
        return "залы";
    }

    // Текстуры и материалы залов: кирпич, бетон, плитка, паркет, город за окном, табло, борта, неон, толпа.
    static void Halls()
    {
        string folder = Textures + "/Hall";
        Folder(folder);
        var glyphs = new Glyphs(Font.CreateDynamicFontFromOSFont(new[] { "Arial Black", "Arial Bold", "Arial" }, 200), 200,
            new string("LOCAL BAR'S POOL ИГРОК 1 2 3".Distinct().ToArray()));

        Material Surface(string name, Texture2D albedo, Texture2D normal, float metres, float bump, float smoothness, Color tint)
        {
            var m = Material(name, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", new Vector2(1 / metres, 1 / metres));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            return m;
        }
        Material Plain(string name, Color color, float smoothness, float metallic = 0)
        {
            var m = Material(name, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }
        Material Glow(string name, Texture2D map, float intensity)
        {
            var m = Material(name, "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", map);
            m.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.05f));
            m.SetTexture("_EmissionMap", map);
            m.SetColor("_EmissionColor", Color.white * intensity);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetFloat("_Smoothness", 0.4f);
            return m;
        }
        Texture2D Normal(string name, float[] height, int size, float strength) =>
            Png($"{folder}/{name}_N.png", SurfaceArt.Normals(height, size, strength), size, true);

        HallArt.Bricks(1024, new[] { new Color(0.86f, 0.8f, 0.68f), new Color(0.78f, 0.72f, 0.6f), new Color(0.9f, 0.86f, 0.76f), new Color(0.72f, 0.64f, 0.52f) },
            new Color(0.62f, 0.6f, 0.56f), 3, out var cream, out var creamHeight);
        Surface("Hall_BrickCream", Png($"{folder}/BrickCream.png", cream, 1024, false), Normal("BrickCream", creamHeight, 1024, 6f), 1, 1, 0.12f, Color.white);
        HallArt.Bricks(1024, new[] { new Color(0.48f, 0.2f, 0.13f), new Color(0.56f, 0.25f, 0.16f), new Color(0.4f, 0.17f, 0.12f), new Color(0.6f, 0.33f, 0.22f) },
            new Color(0.5f, 0.48f, 0.45f), 5, out var red, out var redHeight);
        Surface("Hall_BrickRed", Png($"{folder}/BrickRed.png", red, 1024, false), Normal("BrickRed", redHeight, 1024, 6f), 1, 1, 0.12f, Color.white);

        HallArt.Concrete(1024, new Color(0.62f, 0.61f, 0.59f), 9, out var concrete, out var concreteHeight);
        var concreteMap = Png($"{folder}/Concrete.png", concrete, 1024, false);
        var concreteNormal = Normal("Concrete", concreteHeight, 1024, 2f);
        Surface("Hall_Concrete", concreteMap, concreteNormal, 3, 0.6f, 0.2f, Color.white);
        Surface("Hall_Plaster", concreteMap, concreteNormal, 3, 0.15f, 0.15f, new Color(1.3f, 1.25f, 1.15f));
        Surface("Hall_ArenaFloor", concreteMap, concreteNormal, 3, 0.4f, 0.3f, new Color(0.16f, 0.16f, 0.17f));

        HallArt.Tiles(1024, new Color(0.72f, 0.71f, 0.68f), new Color(0.3f, 0.31f, 0.32f), 13, out var tiles, out var tilesHeight);
        Surface("Hall_Tiles", Png($"{folder}/Tiles.png", tiles, 1024, false), Normal("Tiles", tilesHeight, 1024, 3f), 1, 0.7f, 0.35f, Color.white);

        var walnut = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "/Wood/Walnut.png");
        var parquet = Surface("Hall_Parquet", walnut, null, 1, 0, 0.5f, new Color(0.62f, 0.56f, 0.52f));
        parquet.SetTextureScale("_BaseMap", new Vector2(1 / SurfaceArt.WoodLength, 1 / SurfaceArt.WoodWidth));
        var dark = Surface("Hall_DarkWood", walnut, null, 1, 0, 0.6f, new Color(0.42f, 0.36f, 0.34f));
        dark.SetTextureScale("_BaseMap", new Vector2(1 / SurfaceArt.WoodLength, 1 / SurfaceArt.WoodWidth));

        var clothMap = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "/ClothAlbedo.png");
        var clothNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "/ClothNormal.png");
        Surface("Hall_Fabric", clothMap, clothNormal, 0.3f, 0.8f, 0.1f, new Color(0.34f, 0.34f, 0.36f));

        var garland = Plain("Hall_Garland", Color.black, 0.5f);
        garland.SetColor("_EmissionColor", new Color(1f, 0.68f, 0.32f) * 5f);
        garland.EnableKeyword("_EMISSION");
        garland.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        Plain("Hall_Black", new Color(0.025f, 0.025f, 0.03f), 0.3f);
        Plain("Hall_Pipe", new Color(0.55f, 0.56f, 0.58f), 0.45f, 0.9f);
        Plain("Hall_Plant", new Color(0.09f, 0.26f, 0.07f), 0.3f);
        Plain("Hall_BottleGreen", new Color(0.04f, 0.2f, 0.07f), 0.93f);
        Plain("Hall_BottleAmber", new Color(0.17f, 0.07f, 0.018f), 0.95f);
        Plain("Hall_CapGold", new Color(0.83f, 0.66f, 0.3f), 0.75f, 1f);
        // Этикетки пива: свои сорта, шрифты Windows (рукописный, с засечками, плакатный, мелкий без засечек).
        var fonts = new[] { "Segoe Script", "Georgia", "Impact", "Segoe UI" };
        var labelGlyphs = new Glyphs[fonts.Length];
        for (int f = 0; f < fonts.Length; f++)
        {
            int font = f;
            var texts = HallArt.Beers.SelectMany(b => font == 3 ? new[] { b.Top, b.Style } : b.Font == font ? new[] { b.Brand } : new string[0]);
            labelGlyphs[f] = new Glyphs(Font.CreateDynamicFontFromOSFont(fonts[f], 200), 200, new string(string.Concat(texts).Distinct().ToArray()));
        }
        Surface("Hall_Labels", Png($"{folder}/Labels.png", HallArt.Labels(512, (font, text) => labelGlyphs[font].For(text)), 2048, false, 1024),
            null, 1, 0, 0.35f, Color.white);
        Plain("Hall_BottleClear", new Color(0.62f, 0.66f, 0.64f), 0.95f);

        Glow("Hall_City", Png($"{folder}/City.png", HallArt.City(2048, 1024, 21), 2048, false, 1024), 1.2f);
        Glow("Hall_Stars", Png($"{folder}/Stars.png", HallArt.Stars(1024, 4), 1024, false), 3f).SetTextureScale("_BaseMap", new Vector2(1 / 6f, 1 / 6f));
        string[] lines = { "LOCAL BAR'S POOL", "ИГРОК 1", "ИГРОК 2", "3", "2" };
        var screens = lines.Select(l => glyphs.For(l)).ToArray();
        Glow("Hall_Screen", Png($"{folder}/Screen.png", HallArt.Scoreboard(1024, 512, (line, x, y) => screens[line](x, y)), 1024, false, 512), 1.6f);
        // Борта арены: Segoe UI Bold с наращиванием — надписи (Arial Black и Segoe UI Black Unity не видит, см. Font.GetOSInstalledFontNames),
        // Bahnschrift (как DIN) — слоган вразрядку.
        var heavy = new Glyphs(Font.CreateDynamicFontFromOSFont("Segoe UI Bold", 200), 200,
            new string("LOCAL BAR'S POOL ПИРАМИДА · 8-BALL".Distinct().ToArray()));
        var din = new Glyphs(Font.CreateDynamicFontFromOSFont("Bahnschrift", 200), 200, new string("OPEN CHAMPIONSHIP 2026".Distinct().ToArray()));
        var boards = HallArt.Boards(1536, heavy.For("LOCAL BAR'S POOL", 1f), din.For("OPEN CHAMPIONSHIP 2026", 1.3f),
            heavy.For("ПИРАМИДА · 8-BALL", 1f), heavy.For("8"), out int boardsHeight);
        Glow("Hall_Boards", Png($"{folder}/Boards.png", boards, 3072, false, boardsHeight), 1.5f);
        // Световой короб над столом на арене: холодный белый.
        var panel = Plain("Hall_LightPanel", Color.black, 0.3f);
        panel.SetColor("_EmissionColor", new Color(0.92f, 0.95f, 1f) * 4f);
        panel.EnableKeyword("_EMISSION");
        panel.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        // Вывеска бара висит без подложки: аддитивный unlit — чёрное прозрачно, ореол ложится на кирпич.
        var neon = Material("Hall_NeonBilliard", "Universal Render Pipeline/Unlit");
        neon.SetTexture("_BaseMap", Png($"{folder}/NeonBilliard.png", HallArt.NeonBilliard(1024, 768), 1024, false, 768));
        neon.SetColor("_BaseColor", new Color(1.8f, 1.8f, 1.8f, 1));
        neon.SetFloat("_Surface", 1);
        neon.SetFloat("_Blend", 2);
        neon.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        neon.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        neon.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        neon.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        neon.SetFloat("_ZWrite", 0);
        neon.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        neon.SetOverrideTag("RenderType", "Transparent");
        neon.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        Glow("Hall_NeonWarm", Png($"{folder}/NeonWarm.png", HallArt.NeonWord(1024, 316, "LOFT", new Color(1f, 0.62f, 0.28f)), 1024, false, 316), 3.5f);

        // Палитра толпы: 16 пикселей, без фильтрации и сжатия.
        string palettePath = $"{folder}/Crowd.png";
        var palette = new Texture2D(16, 1, TextureFormat.RGBA32, false);
        palette.SetPixels32(HallArt.CrowdPalette());
        palette.Apply();
        File.WriteAllBytes(palettePath, palette.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(palette);
        AssetDatabase.ImportAsset(palettePath);
        var paletteImporter = (TextureImporter)AssetImporter.GetAtPath(palettePath);
        paletteImporter.filterMode = FilterMode.Point;
        paletteImporter.mipmapEnabled = false;
        paletteImporter.textureCompression = TextureImporterCompression.Uncompressed;
        paletteImporter.SaveAndReimport();
        var crowd = Material("Hall_Crowd", "Universal Render Pipeline/Lit");
        crowd.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath));
        crowd.SetColor("_BaseColor", Color.white);
        crowd.SetFloat("_Smoothness", 0.15f);
    }

    // Только дерево (быстрая доводка): unity command script run --file AgentScripts/BakeVisuals.cs --entry BakeVisuals.WoodOnly
    public static string WoodOnly()
    {
        var woods = Woods();
        AssetDatabase.SaveAssets();
        return "дерево: " + woods.Length;
    }

    // Породы: орех, сапелли, чёрный лак, светлый дуб, рустик. Текстура 4096×2048 покрывает 2,4×1,2 м (SurfaceArt.Wood*),
    // лакированные — Complex Lit с прозрачным лаком, промасленные — Lit с рельефом пор.
    static Material[] Woods()
    {
        Folder(Textures + "/Wood");
        return new[]
        {
            Wood("Walnut", new SurfaceArt.WoodLook
            {
                Light = new Color(0.53f, 0.345f, 0.215f), Dark = new Color(0.26f, 0.15f, 0.085f), Figure = 0.42f, Pores = 0.2f, Spacing = 0.0055f,
                Depth = new Vector2(0.02f, 0.06f), Seed = 3,
            }, true, 0.5f, 0),
            Wood("Sapelli", new SurfaceArt.WoodLook
            {
                Light = new Color(0.52f, 0.23f, 0.13f), Dark = new Color(0.28f, 0.10f, 0.05f), Figure = 0.45f, Pores = 0.18f, Spacing = 0.004f,
                Depth = new Vector2(0.04f, 0.12f), Seed = 5,
            }, true, 0.5f, 0),
            Wood("Ebony", new SurfaceArt.WoodLook
            {
                Light = new Color(0.075f, 0.064f, 0.058f), Dark = new Color(0.03f, 0.026f, 0.024f), Figure = 0.6f, Pores = 0.15f, Spacing = 0.004f,
                Depth = new Vector2(0.02f, 0.06f), Seed = 7,
            }, true, 0.55f, 0),
            Wood("Oak", new SurfaceArt.WoodLook
            {
                Light = new Color(0.80f, 0.66f, 0.47f), Dark = new Color(0.60f, 0.45f, 0.30f), Figure = 0.6f, Pores = 0.4f, Spacing = 0.0045f,
                Depth = new Vector2(0.015f, 0.05f), Seed = 9,
            }, false, 0.42f, 0.12f),
            Wood("Rustic", new SurfaceArt.WoodLook
            {
                Light = new Color(0.42f, 0.39f, 0.35f), Dark = new Color(0.17f, 0.16f, 0.15f), Figure = 0.5f, Pores = 0.4f, Spacing = 0.006f,
                Depth = new Vector2(0.035f, 0.09f), Seed = 11,
            }, false, 0.15f, 0.45f),
        };
    }

    static Material Wood(string name, SurfaceArt.WoodLook look, bool lacquer, float smoothness, float bump)
    {
        const int width = 4096, rows = 2048;
        SurfaceArt.Wood(width, rows, look, out var albedo, out var height);
        var m = Material("Wood_" + name, lacquer ? "Universal Render Pipeline/Complex Lit" : "Universal Render Pipeline/Lit");
        m.SetTexture("_BaseMap", Png($"{Textures}/Wood/{name}.png", albedo, width, false, rows, false, true));
        m.SetTextureScale("_BaseMap", new Vector2(1 / SurfaceArt.WoodLength, 1 / SurfaceArt.WoodWidth));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", smoothness);
        if (bump > 0)
        {
            m.SetTexture("_BumpMap", Png($"{Textures}/Wood/{name}_N.png", SurfaceArt.Normals(height, width, rows, 1.5f), width, true, rows, false, true));
            m.SetFloat("_BumpScale", bump);
            m.EnableKeyword("_NORMALMAP");
        }
        else
        {
            m.SetTexture("_BumpMap", null);
            m.DisableKeyword("_NORMALMAP");
        }
        if (lacquer)
        {
            // Прозрачный лак поверх дерева: глубокое отражение, как на полированном столе.
            m.SetFloat("_ClearCoatMask", 1);
            m.SetFloat("_ClearCoatSmoothness", 0.9f);
            m.EnableKeyword("_CLEARCOAT");
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static string Label(int ball) => ball == 6 || ball == 9 ? ball + "_" : ball.ToString();

    static BallSet Set(string name, string title, Func<int, BallArt.Look> look, Vector3 east, Vector3 north, Vector3 up, Glyphs glyphs)
    {
        Folder(Textures + "/Balls/" + name);
        string path = $"{Sets}/{name}.asset";
        var set = AssetDatabase.LoadAssetAtPath<BallSet>(path);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<BallSet>();
            AssetDatabase.CreateAsset(set, path);
        }
        set.Title = title;
        for (int b = 0; b < 16; b++)
        {
            var l = look(b);
            var sampler = glyphs.For(l.Number);
            var pixels = BallArt.Paint(1024, 512, l, east, north, up, sampler, b * 31 + name.Length);
            set.Balls[b] = Png($"{Textures}/Balls/{name}/{b:00}.png", pixels, 1024, false, 512);
        }
        EditorUtility.SetDirty(set);
        return set;
    }

    /// <summary>Надписи из атласа системного шрифта: покрытие в точке, где высота цифр = 1, центр надписи — ноль.</summary>
    sealed class Glyphs
    {
        readonly Font font;
        readonly int size;
        readonly Texture2D atlas;
        readonly float cap, bottom;
        // Метрики снимаем сразу вместе с атласом: позже шрифт может пересобрать текстуру, и UV уедут.
        readonly System.Collections.Generic.Dictionary<char, CharacterInfo> infos = new System.Collections.Generic.Dictionary<char, CharacterInfo>();

        public Glyphs(Font font, int size, string chars = "0123456789")
        {
            this.font = font;
            this.size = size;
            font.RequestCharactersInTexture(chars + "0_ ", size, FontStyle.Bold);
            var source = font.material.mainTexture;
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(source, rt);
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            atlas = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            atlas.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            atlas.Apply();
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            foreach (char ch in chars + "0 ")
            {
                font.GetCharacterInfo(ch, out var info, size, FontStyle.Bold);
                infos[ch] = info;
            }
            cap = infos['0'].maxY - infos['0'].minY;
            bottom = infos['0'].minY;
        }

        // tracking — шаг между буквами в долях advance: 0,92 — плотные номера шаров, больше 1 — разрядка слогана.
        public Func<float, float, float> For(string text, float tracking = 0.92f)
        {
            if (string.IsNullOrEmpty(text)) return (x, y) => 0;
            // Подчёркивание «_» у 6 и 9 рисуем сами: коротким штрихом под цифрой.
            bool underline = text.EndsWith("_");
            string digits = underline ? text.TrimEnd('_') : text;
            var chars = new CharacterInfo[digits.Length];
            var starts = new float[digits.Length];
            float pen = 0;
            for (int i = 0; i < digits.Length; i++)
            {
                chars[i] = infos[digits[i]];
                starts[i] = pen;
                pen += chars[i].advance * (i < digits.Length - 1 ? tracking : 1f);
            }
            float width = pen, half = width / 2;
            return (x, y) =>
            {
                // В пиксели шрифта: высота цифр cap, центр надписи в нуле.
                float px = x * cap + half, py = y * cap + cap / 2 + bottom;
                if (underline && py < bottom - cap * 0.08f && py > bottom - cap * 0.2f && Mathf.Abs(px - half) < width * 0.36f) return 1;
                // Рамки соседних букв рукописного шрифта налезают друг на друга — берём наибольшее покрытие, не первое.
                float k = 0;
                for (int i = 0; i < chars.Length; i++)
                {
                    var c = chars[i];
                    float gx0 = starts[i] + c.minX, gx1 = starts[i] + c.maxX;
                    if (px < gx0 || px > gx1 || py < c.minY || py > c.maxY) continue;
                    float s = (px - gx0) / (gx1 - gx0), t = (py - c.minY) / (c.maxY - c.minY);
                    var uv = Vector2.Lerp(Vector2.Lerp(c.uvBottomLeft, c.uvBottomRight, s), Vector2.Lerp(c.uvTopLeft, c.uvTopRight, s), t);
                    k = Mathf.Max(k, atlas.GetPixelBilinear(uv.x, uv.y).a);
                }
                return k;
            };
        }
    }

    static Texture2D Png(string path, Color32[] pixels, int width, bool normal, int height = -1, bool linear = false, bool tile = false)
    {
        if (height < 0) height = width;
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal && !linear;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 8;
        importer.wrapModeU = TextureWrapMode.Repeat;
        importer.wrapModeV = height == width || tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        importer.maxTextureSize = Mathf.Max(1024, Mathf.NextPowerOfTwo(Mathf.Max(width, height)));
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material Material(string name, string shader)
    {
        string path = $"{Materials}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader.name != shader) material.shader = Shader.Find(shader);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void Maps(Material m, Texture2D albedo, Texture2D normal, float bump, float perMetre)
    {
        m.SetTexture("_BaseMap", albedo);
        m.SetTexture("_BumpMap", normal);
        m.SetFloat("_BumpScale", bump);
        m.EnableKeyword("_NORMALMAP");
        m.SetTextureScale("_BaseMap", new Vector2(perMetre, perMetre));
    }

    // Пост-обработка: ACES, мягкий bloom от лампы, виньетка, чуть контраста.
    static void Profile()
    {
        string path = "Assets/_Project/Settings/TableLook.asset";
        Folder("Assets/_Project/Settings");
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.35f);
        bloom.scatter.Override(0.65f);
        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.3f);
        vignette.smoothness.Override(0.45f);
        var color = profile.Add<ColorAdjustments>(true);
        color.contrast.Override(8f);
        color.saturation.Override(6f);
        color.postExposure.Override(0f);
        foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
