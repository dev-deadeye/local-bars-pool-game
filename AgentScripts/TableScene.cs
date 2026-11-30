using System;
using LocalBarsPool.Game;
using LocalBarsPool.Physics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Собирает тестовую сцену стола: unity command script run --file AgentScripts/TableScene.cs --entry TableScene.Build --args '["pyramid-12ft"]'
public static class TableScene
{
    const string Folder = "Assets/_Project/Materials";
    const string ScenePath = "Assets/_Project/Scenes/TableTest.unity";

    public static string Build(string tableId)
    {
        var spec = TableSpec.Find(tableId);
        var cloth = MaterialAsset("Cloth", new Color(0.05f, 0.33f, 0.21f), 0.12f, 0);
        var wood = MaterialAsset("Wood", new Color(0.30f, 0.14f, 0.06f), 0.55f, 0);
        var pocket = MaterialAsset("Pocket", new Color(0.07f, 0.045f, 0.035f), 0.35f, 0);
        var marking = MaterialAsset("Marking", new Color(0.92f, 0.90f, 0.84f), 0.6f, 0);
        var ivory = MaterialAsset("BallIvory", new Color(0.93f, 0.90f, 0.82f), 0.92f, 0);
        var yellow = MaterialAsset("BallCue", new Color(0.95f, 0.75f, 0.10f), 0.92f, 0);
        var floor = MaterialAsset("Floor", new Color(0.22f, 0.20f, 0.19f), 0.3f, 0);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var table = new GameObject("Table");
        var view = table.AddComponent<TableView>();
        var so = new SerializedObject(view);
        so.FindProperty("tableId").stringValue = tableId;
        so.FindProperty("cloth").objectReferenceValue = cloth;
        so.FindProperty("wood").objectReferenceValue = wood;
        so.FindProperty("pocket").objectReferenceValue = pocket;
        so.FindProperty("marking").objectReferenceValue = marking;
        so.ApplyModifiedPropertiesWithoutUndo();
        view.Rebuild();

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Floor";
        ground.transform.position = new Vector3(0, (float)-spec.Frame.BedHeight, 0);
        ground.transform.localScale = new Vector3(3, 1, 3);
        ground.GetComponent<MeshRenderer>().sharedMaterial = floor;

        // Пирамида на задней отметке и биток на передней: видно масштаб шаров к лузам.
        double r = spec.BallRadius, apex = spec.PlayLength / 4;
        Ball("Cue", new Vec3(-apex, 0, r), r, yellow);
        for (int row = 0; row < 5; row++)
            for (int k = 0; k <= row; k++)
                Ball("Ball", new Vec3(apex + row * Math.Sqrt(3) * r, (k - row / 2.0) * 2 * r, r), r, ivory);
        Ball("Ball", new Vec3(spec.PlayLength / 2 - 0.12, spec.PlayWidth / 2 - 0.12, r), r, ivory);

        var sun = new GameObject("Light").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.6f;
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(62, -25, 0);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.32f, 0.32f, 0.34f);

        float hl = (float)spec.PlayLength / 2, hw = (float)spec.PlayWidth / 2;
        Camera("Cam_Head", new Vector3(-hl - 1.3f, 1.15f, 0), new Vector3(hl * 0.3f, 0, 0), 50);
        Camera("Cam_Top", new Vector3(0, hl * 2.35f, 0), Vector3.zero, 45);
        Camera("Cam_Corner", new Vector3(hl + 0.55f, 0.75f, hw + 0.45f), new Vector3(hl - 0.1f, 0, hw - 0.1f), 50);
        Camera("Cam_Pocket", new Vector3(hl - 0.35f, 0.33f, hw - 0.30f), new Vector3(hl + 0.02f, 0, hw + 0.02f), 50);

        if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes")) AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Сцена не сохранилась: " + ScenePath);
        return $"{ScenePath}: {tableId}";
    }

    static void Ball(string name, Vec3 at, double radius, Material material)
    {
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        UnityEngine.Object.DestroyImmediate(ball.GetComponent<Collider>());
        ball.name = name;
        ball.transform.position = PhysicsSpace.ToUnity(at);
        ball.transform.localScale = Vector3.one * (float)(2 * radius);
        ball.GetComponent<MeshRenderer>().sharedMaterial = material;
    }

    static void Camera(string name, Vector3 position, Vector3 target, float fov)
    {
        var cam = new GameObject(name).AddComponent<Camera>();
        cam.transform.position = position;
        cam.transform.LookAt(target);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.02f;
        cam.backgroundColor = new Color(0.08f, 0.08f, 0.09f);
        cam.clearFlags = CameraClearFlags.SolidColor;
    }

    static Material MaterialAsset(string name, Color color, float smoothness, float metallic)
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Project", "Materials");
        string path = $"{Folder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }
}
