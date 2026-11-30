using System.IO;
using LocalBarsPool.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

// Ассеты интерфейса: unity command script run --file AgentScripts/BakeUI.cs --entry BakeUI.All
// Шрифты (TTF из Google Fonts → динамические SDF-ассеты UI Toolkit), неоновый логотип, PanelSettings.
public static class BakeUI
{
    const string Root = "Assets/_Project/UI";

    public static string All()
    {
        int fonts = Fonts();
        Logo();
        Icon();
        Panel();
        Quality();
        AssetDatabase.SaveAssets();
        return $"шрифтов {fonts}";
    }

    // Динамический атлас: глифы добавляются по мере появления в тексте (кириллица, цифры — что встретится).
    static int Fonts()
    {
        int count = 0;
        foreach (var ttf in Directory.GetFiles($"{Root}/Fonts", "*.ttf"))
        {
            string path = Path.ChangeExtension(ttf, ".asset").Replace('\\', '/');
            if (AssetDatabase.LoadAssetAtPath<FontAsset>(path) != null) continue;
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttf.Replace('\\', '/'));
            var asset = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            asset.name = Path.GetFileNameWithoutExtension(ttf);
            AssetDatabase.CreateAsset(asset, path);
            asset.atlasTextures[0].name = asset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            EditorUtility.SetDirty(asset);
            count++;
        }
        return count;
    }

    // Логотип: неоновая вывеска на тёмной подложке (HallArt.NeonLogo).
    static void Logo()
    {
        Directory.CreateDirectory($"{Root}/Art");
        var pixels = HallArt.NeonLogo(560, out int width);
        Png($"{Root}/Art/Logo.png", pixels, width, 560);
        Debug.Log($"Логотип {width}×560");
        Glow();
    }

    // Мягкое радиальное пятно (белое, альфа спадает к краю) — свечение карточек, красится USS-тинтом.
    static void Glow()
    {
        const int size = 256;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                float a = Mathf.Clamp01(1 - d);
                pixels[y * size + x] = new Color(1, 1, 1, a * a * (3 - 2 * a));
            }
        Png($"{Root}/Art/Glow.png", pixels, size, size);
    }

    // Иконка exe и панели задач: неоновая восьмёрка (HallArt.NeonIcon), назначается иконкой по умолчанию.
    public static string Icon()
    {
        const int size = 1024;
        string path = $"{Root}/Art/Icon.png";
        Png(path, HallArt.NeonIcon(size), size, size);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.isReadable = true;
        importer.SaveAndReimport();
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
        return path;
    }

    static void Png(string path, Color32[] pixels, int width, int height)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    // Четыре уровня качества, у каждого своя копия URP-ассета ПК: сглаживание, масштаб кадра, тени.
    static void Quality()
    {
        const string source = "Assets/Settings/PC_RPAsset.asset";
        var levels = new[]
        {
            (name: "Low", msaa: 1, scale: 0.8f, shadow: 5f, map: 1024, cascades: 1, soft: 1),
            (name: "Medium", msaa: 2, scale: 1f, shadow: 6f, map: 2048, cascades: 2, soft: 2),
            (name: "High", msaa: 4, scale: 1f, shadow: 8f, map: 4096, cascades: 4, soft: 3),
            (name: "Ultra", msaa: 8, scale: 1.25f, shadow: 10f, map: 4096, cascades: 4, soft: 3),
        };
        var assets = new RenderPipelineAsset[levels.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            string path = $"Assets/Settings/Quality_{levels[i].name}.asset";
            if (AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(path) == null) AssetDatabase.CopyAsset(source, path);
            var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(path);
            var so = new SerializedObject(asset);
            so.FindProperty("m_MSAA").intValue = levels[i].msaa;
            so.FindProperty("m_RenderScale").floatValue = levels[i].scale;
            so.FindProperty("m_ShadowDistance").floatValue = levels[i].shadow;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = levels[i].map;
            so.FindProperty("m_ShadowCascadeCount").intValue = levels[i].cascades;
            so.FindProperty("m_SoftShadowQuality").intValue = levels[i].soft;
            so.ApplyModifiedPropertiesWithoutUndo();
            assets[i] = asset;
        }

        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        var list = quality.FindProperty("m_QualitySettings");
        // Образец — уровень PC (последний); лишние уровни убираем, недостающие копируем.
        int template = list.arraySize - 1;
        list.MoveArrayElement(template, 0);
        while (list.arraySize > 1) list.DeleteArrayElementAtIndex(list.arraySize - 1);
        while (list.arraySize < levels.Length) list.InsertArrayElementAtIndex(0);
        for (int i = 0; i < levels.Length; i++)
        {
            var level = list.GetArrayElementAtIndex(i);
            level.FindPropertyRelative("name").stringValue = levels[i].name;
            level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = assets[i];
            level.FindPropertyRelative("antiAliasing").intValue = levels[i].msaa > 1 ? levels[i].msaa : 0;
            level.FindPropertyRelative("vSyncCount").intValue = 0;
        }
        quality.FindProperty("m_CurrentQuality").intValue = 2;
        var defaults = quality.FindProperty("m_PerPlatformDefaultQuality");
        for (int i = 0; i < defaults.arraySize; i++) defaults.GetArrayElementAtIndex(i).FindPropertyRelative("second").intValue = 2;
        quality.ApplyModifiedPropertiesWithoutUndo();
    }

    // Масштаб под 1920×1080, тема — свои стили (без стандартной темы Unity).
    static void Panel()
    {
        string path = $"{Root}/PanelSettings.asset";
        var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            AssetDatabase.CreateAsset(settings, path);
        }
        settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        settings.referenceResolution = new Vector2Int(1920, 1080);
        settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        settings.match = 0.5f;
        settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>($"{Root}/Theme.tss");
        EditorUtility.SetDirty(settings);
    }
}
