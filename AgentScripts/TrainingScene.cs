using System;
using LocalBarsPool.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Единственная сцена игры: меню, тренировка и матч с ботом — без перезагрузок, камера перелетает от меню к столу.
//   unity command script run --file AgentScripts/TrainingScene.cs --entry TrainingScene.Build
public static class TrainingScene
{
    const string Folder = "Assets/_Project/Materials";
    const string ScenePath = "Assets/_Project/Scenes/Main.unity";

    public static string Build() => Make("pyramid-12ft", ScenePath);

    static string Make(string tableId, string path)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var table = new GameObject("Table").AddComponent<TableView>();
        Set(table, "tableId", tableId);
        var looks = AssetDatabase.LoadAssetAtPath<Looks>("Assets/_Project/Looks.asset")
            ?? throw new InvalidOperationException("Нет каталога скинов: сначала BakeVisuals.All");
        Set(table, "cloth", looks.Cloths[0].Material);
        Set(table, "wood", looks.Finishes[0].Wood);
        Set(table, "metal", looks.Finishes[0].Metal);
        Set(table, "pocket", Mat("Pocket"));
        Set(table, "marking", Mat("Marking"));
        Set(table, "leather", Mat("Leather"));
        Set(table, "net", Mat("Net"));
        table.Rebuild();

        var balls = new GameObject("Balls").AddComponent<BallsView>();
        balls.transform.SetParent(table.transform, false);
        Set(balls, "material", Mat("BallLacquer"));

        var cueGo = new GameObject("Cue");
        cueGo.transform.SetParent(table.transform, false);
        var cue = cueGo.AddComponent<CueView>();
        Set(cue, "material", looks.Cues[0].Material);

        var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        camera.fieldOfView = 50;
        camera.nearClipPlane = 0.02f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.08f, 0.09f);
        camera.transform.SetPositionAndRotation(new Vector3(0, 4.1f, 0), Quaternion.Euler(90, 0, 0));
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        camera.gameObject.AddComponent<AudioListener>();
        var rig = table.gameObject.AddComponent<CameraRig>();
        Set(rig, "view", camera);

        var game = new GameObject("Game");
        var aim = game.AddComponent<AimControl>();
        Set(aim, "cue", cue);
        Set(aim, "cameras", rig);
        var wardrobe = game.AddComponent<Wardrobe>();
        Set(wardrobe, "looks", looks);
        Set(wardrobe, "table", table);
        Set(wardrobe, "balls", balls);
        Set(wardrobe, "cue", cue);
        var sound = game.AddComponent<SoundBoard>();
        Set(sound, "wardrobe", wardrobe);
        Set(sound, "table", table);
        AudioClip[] Clips(string prefix) => System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OrderBy(
            System.Linq.Enumerable.Select(AssetDatabase.FindAssets(prefix + "_ t:AudioClip", new[] { "Assets/_Project/Audio" }),
                g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g))), c => c.name));
        SetArray(sound, "clicks", Clips("Ball"));
        SetArray(sound, "cues", Clips("Cue"));
        SetArray(sound, "cushions", Clips("Cushion"));
        SetArray(sound, "halls", new UnityEngine.Object[] { Clip("Hall_Bar"), Clip("Hall_Arena"), Clip("Hall_Loft") });
        Set(sound, "applause", Clip("Applause"));
        var training = game.AddComponent<TrainingMode>();
        Set(training, "sound", sound);
        Set(training, "wardrobe", wardrobe);
        Set(training, "table", table);
        Set(training, "ballsView", balls);
        Set(training, "aim", aim);

        // Свет — лампа над столом; зал тёмный, общий фон слабый.
        EnsureLayer(TableLamp.Layer);
        var lamp = new GameObject("Lamp");
        lamp.transform.SetParent(table.transform, false);
        var tableLamp = lamp.AddComponent<TableLamp>();
        Set(tableLamp, "table", table);
        Set(tableLamp, "hood", Mat("LampHood"));
        Set(tableLamp, "glow", Mat("LampGlow"));
        // Зал вокруг стола: стены, мебель, свет и фон (бар, арена, лофт — выбор в меню «Оформление»).
        var hallGo = new GameObject("Hall");
        hallGo.transform.SetParent(table.transform, false);
        var hall = hallGo.AddComponent<HallView>();
        Set(hall, "table", table);
        Set(hall, "lamp", tableLamp);
        Set(hall, "looks", looks);
        foreach (var (field, material) in new[]
                 {
                     ("brickCream", "Hall_BrickCream"), ("brickRed", "Hall_BrickRed"), ("concrete", "Hall_Concrete"), ("tiles", "Hall_Tiles"),
                     ("plaster", "Hall_Plaster"), ("parquet", "Hall_Parquet"), ("darkWood", "Hall_DarkWood"), ("arenaFloor", "Hall_ArenaFloor"),
                     ("black", "Hall_Black"), ("iron", "Metal_Iron"), ("chrome", "Metal_Chrome"), ("pipe", "Hall_Pipe"), ("leather", "Leather"),
                     ("fabric", "Hall_Fabric"), ("plant", "Hall_Plant"), ("bulb", "LampGlow"), ("garlandBulb", "Hall_Garland"), ("stars", "Hall_Stars"), ("screen", "Hall_Screen"),
                     ("boards", "Hall_Boards"), ("city", "Hall_City"), ("neonBilliard", "Hall_NeonBilliard"), ("labels", "Hall_Labels"), ("gold", "Hall_CapGold"), ("panel", "Hall_LightPanel"), ("neonWarm", "Hall_NeonWarm"),
                     ("crowd", "Hall_Crowd"),
                 })
            Set(hall, field, Mat(material));
        SetArray(hall, "bottles", Mat("Hall_BottleAmber"), Mat("Hall_BottleGreen"), Mat("Hall_BottleClear"));
        Set(wardrobe, "hall", hall);
        // Фон: сверху тёмный зал, снизу — отсвет сукна (низ шаров не проваливается в чёрное).
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.13f, 0.12f, 0.12f);
        RenderSettings.ambientEquatorColor = new Color(0.11f, 0.10f, 0.10f);
        RenderSettings.ambientGroundColor = new Color(0.05f, 0.15f, 0.09f);
        RenderSettings.skybox = null;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = null;

        var volume = new GameObject("Look").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/TableLook.asset");

        // Интерфейс: UI Toolkit, свои стили, главное меню из UXML.
        var uiGo = new GameObject("UI");
        var document = uiGo.AddComponent<UnityEngine.UIElements.UIDocument>();
        document.panelSettings = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>("Assets/_Project/UI/PanelSettings.asset")
            ?? throw new InvalidOperationException("Нет PanelSettings: сначала BakeUI.All");
        var ui = uiGo.AddComponent<GameUI>();
        Set(ui, "document", document);
        Set(ui, "mainMenuTree", AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>("Assets/_Project/UI/MainMenu.uxml"));
        Set(ui, "panelsSheet", AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>("Assets/_Project/UI/Panels.uss"));
        Set(ui, "hudSheet", AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>("Assets/_Project/UI/Hud.uss"));
        Set(ui, "game", training);
        Set(ui, "wardrobe", wardrobe);
        Set(ui, "look", volume);
        Set(ui, "logo", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/UI/Art/Logo.png"));
        Set(ui, "sound", sound);
        SetArray(ui, "hallThumbs", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/UI/Art/Hall_0.png"),
            AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/UI/Art/Hall_1.png"), AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/UI/Art/Hall_2.png"));

        // Игра по сети: NetworkManager с транспортом (Relay подставляет сессия), сетевой стол — префаб из списка NGO.
        var netGo = new GameObject("Network");
        var transport = netGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
        transport.DisconnectTimeoutMS = 10000;
        var network = netGo.AddComponent<Unity.Netcode.NetworkManager>();
        network.NetworkConfig = new Unity.Netcode.NetworkConfig { NetworkTransport = transport, EnableSceneManagement = false, ConnectionApproval = false };
        network.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(NetworkPrefabs());
        var online = netGo.AddComponent<OnlineMatch>();
        Set(online, "tablePrefab", OnlineTablePrefab().GetComponent<OnlineTable>());

        if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("Сцена не сохранилась: " + path);
        // Сборка начинается с этой сцены; старые сцены тренировки и матча больше не нужны.
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
        foreach (var old in new[] { "Assets/_Project/Scenes/Training.unity", "Assets/_Project/Scenes/VsBot.unity" })
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(old) != null) AssetDatabase.DeleteAsset(old);
        return $"{path}: {tableId}";
    }

    const string TablePrefabPath = "Assets/_Project/Prefabs/OnlineTable.prefab";

    // Префаб сетевого стола (NetworkObject + OnlineTable), зарегистрированный в списке префабов NGO.
    static GameObject OnlineTablePrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TablePrefabPath);
        if (prefab == null)
        {
            System.IO.Directory.CreateDirectory("Assets/_Project/Prefabs");
            var go = new GameObject("OnlineTable");
            go.AddComponent<Unity.Netcode.NetworkObject>();
            go.AddComponent<OnlineTable>();
            prefab = PrefabUtility.SaveAsPrefabAsset(go, TablePrefabPath);
            UnityEngine.Object.DestroyImmediate(go);
        }
        var list = NetworkPrefabs();
        if (!list.Contains(prefab))
        {
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
        }
        return prefab;
    }

    static Unity.Netcode.NetworkPrefabsList NetworkPrefabs() =>
        AssetDatabase.LoadAssetAtPath<Unity.Netcode.NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset")
        ?? throw new InvalidOperationException("Нет списка сетевых префабов Assets/DefaultNetworkPrefabs.asset");

    // Пользовательский слой с именем name в первом свободном месте (8–31), если его ещё нет.
    static void EnsureLayer(string name)
    {
        if (LayerMask.NameToLayer(name) >= 0) return;
        var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tags.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            var layer = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(layer.stringValue)) continue;
            layer.stringValue = name;
            tags.ApplyModifiedPropertiesWithoutUndo();
            return;
        }
        throw new InvalidOperationException("Нет свободного слоя для " + name);
    }

    static void Set(UnityEngine.Object target, string field, UnityEngine.Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/_Project/Audio/{name}.wav")
        ?? throw new InvalidOperationException("Нет звука " + name);

    static void SetArray(UnityEngine.Object target, string field, params UnityEngine.Object[] values)
    {
        var so = new SerializedObject(target);
        var array = so.FindProperty(field);
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Set(UnityEngine.Object target, string field, string value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).stringValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/{name}.mat")
        ?? throw new InvalidOperationException("Нет материала " + name + ": сначала TableScene.Build");
}
