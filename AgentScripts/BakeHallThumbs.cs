using System.IO;
using LocalBarsPool.Game;
using UnityEditor;
using UnityEngine;

// Превью залов для «Оформления»: настоящий снимок каждого зала с выигрышного ракурса (640×360).
// Запускать в Play Mode сцены Main (нужны шары на столе и свет зала), по залу k = 0, 1, 2 — две команды:
//   --entry BakeHallThumbs.Prepare --args '[k]'   (зал меняется; старый удаляется только в конце кадра)
//   --entry BakeHallThumbs.Shoot --args '[k]'     (следующей командой — кадр уже прошёл)
//   --entry BakeHallThumbs.Restore --args '[k]'   (вернуть выбранный зал)
public static class BakeHallThumbs
{
    // Ракурс: камера и точка, куда смотрит (локально у стола, сукно — ноль).
    static readonly (Vector3 eye, Vector3 at)[] Views =
    {
        (new Vector3(-1.9f, 1.25f, -3.1f), new Vector3(0.6f, 0.55f, 2.4f)),   // бар: стойка, полки с пивом, неон
        (new Vector3(-3.9f, 2.4f, -3.4f), new Vector3(1.2f, 0.9f, 2.8f)),    // арена: стол, борта, трибуны
        (new Vector3(2.2f, 1.35f, 3.3f), new Vector3(-0.8f, 0.9f, -3.2f)),   // лофт: окна в ночной город
    };

    public static string Prepare(int k)
    {
        if (!Application.isPlaying) return "нужен Play Mode";
        var wardrobe = Object.FindFirstObjectByType<Wardrobe>();
        int keep = wardrobe.Choice("hall", HallView.Titles.Length);
        wardrobe.Choose("hall", k);
        return "было " + keep;
    }

    public static string Restore(int k)
    {
        Object.FindFirstObjectByType<Wardrobe>().Choose("hall", k);
        return "ok";
    }

    public static string Shoot(int only)
    {
        if (!Application.isPlaying) return "нужен Play Mode";
        var table = Object.FindFirstObjectByType<TableView>().transform;
        var camera = Camera.main;
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var old = (camera.transform.position, camera.transform.rotation, camera.fieldOfView, camera.nearClipPlane);
        for (int k = only; k <= only; k++)
        {
            camera.transform.position = table.TransformPoint(Views[k].eye);
            camera.transform.LookAt(table.TransformPoint(Views[k].at));
            camera.fieldOfView = 55;
            camera.nearClipPlane = 0.05f;
            camera.targetTexture = rt;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture.active = rt;
            shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            shot.Apply();
            RenderTexture.active = null;
            // Уменьшаем вдвое усреднением 2×2 — чище, чем мип-уровень.
            var small = new Texture2D(640, 360, TextureFormat.RGB24, false);
            var src = shot.GetPixels32();
            var dst = new Color32[640 * 360];
            for (int y = 0; y < 360; y++)
                for (int x = 0; x < 640; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            var c = src[(2 * y + dy) * 1280 + 2 * x + dx];
                            r += c.r; g += c.g; b += c.b;
                        }
                    dst[y * 640 + x] = new Color32((byte)(r / 4), (byte)(g / 4), (byte)(b / 4), 255);
                }
            small.SetPixels32(dst);
            small.Apply();
            string path = $"Assets/_Project/UI/Art/Hall_{k}.png";
            File.WriteAllBytes(path, small.EncodeToPNG());
            Object.DestroyImmediate(small);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        (camera.transform.position, camera.transform.rotation, camera.fieldOfView, camera.nearClipPlane) = old;
        Object.Destroy(rt);
        Object.Destroy(shot);
        return "превью " + only;
    }
}
