using LocalBarsPool.Game;
using UnityEngine;

// Камера для снимков агентом: свободный облёт вокруг точки стола.
//   unity command script run --file AgentScripts/Shot.cs --entry Shot.View --args '[-30.0, 25.0, 0.7, 0.9, 0.0]' — рысканье°, наклон°, расстояние, x, z
public static class Shot
{
    public static string View(float yaw, float pitch, float distance, float x, float z)
    {
        var rig = Object.FindFirstObjectByType<CameraRig>();
        rig.Mode = CameraMode.Free;
        rig.FreeYaw = yaw;
        rig.FreePitch = pitch;
        rig.FreeDistance = distance;
        rig.FreeTarget = new Vector3(x, 0.03f, z);
        return "ok";
    }

    // Как View, но точка облёта на высоте y над сукном (вывески, табло, стены): --entry Shot.Look --args '[yaw, pitch, dist, x, y, z]'
    public static string Look(float yaw, float pitch, float distance, float x, float y, float z)
    {
        View(yaw, pitch, distance, x, z);
        Object.FindFirstObjectByType<CameraRig>().FreeTarget = new Vector3(x, y, z);
        return "ok";
    }

    // Камера сверху на весь стол: --entry Shot.Top
    public static string Top()
    {
        Object.FindFirstObjectByType<CameraRig>().Mode = CameraMode.Top;
        return "ok";
    }
}
