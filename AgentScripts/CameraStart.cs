using UnityEditor.SceneManagement;
using UnityEngine;

// Ставит камеру сцены тренировки на вид сверху, чтобы и в редакторе было видно стол.
public static class CameraStart
{
    public static string Top()
    {
        var cam = Camera.main;
        cam.transform.SetPositionAndRotation(new Vector3(0, 4.1f, 0), Quaternion.Euler(90, 0, 0));
        EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
        EditorSceneManager.SaveScene(cam.gameObject.scene);
        return cam.gameObject.scene.path;
    }
}
