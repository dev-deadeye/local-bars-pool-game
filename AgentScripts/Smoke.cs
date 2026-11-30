using System.Reflection;
using LocalBarsPool.Game;
using LocalBarsPool.Physics;
using UnityEngine;

// Проверка тренировки без мыши: unity command script run --file AgentScripts/Smoke.cs --entry Smoke.Shoot --args '[0.0, 6.0]'
public static class Smoke
{
    public static string Shoot(double heading, double speed)
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var frame = t.GetProperty("Frame", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mode) as LocalBarsPool.Rules.FrameRules;
        var modeName = t.GetField("mode", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mode).ToString();
        if (modeName == "PlaceCue")
        {
            frame.PlaceCueBall(0, -frame.Spec.PlayLength / 4 - 0.05, 0);
            t.GetMethod("SetMode", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(mode, new object[] { System.Enum.Parse(t.GetNestedType("Mode", BindingFlags.NonPublic), "Aim") });
        }
        t.GetMethod("OnStruck", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(mode, new object[] { new ShotParams(heading, 3 * System.Math.PI / 180, 0, 0, speed) });
        return "ok, mode was " + modeName;
    }

    public static string State()
    {
        var mode = Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        return t.GetField("mode", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mode) + " | " +
               t.GetField("message", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mode);
    }
}
