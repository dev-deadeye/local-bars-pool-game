using System;
using System.Reflection;
using LocalBarsPool.Game;
using LocalBarsPool.Physics;
using UnityEditor.SceneManagement;
using UnityEngine;

// Проверка подсказок прицела агентом без мыши.
//   unity command script run --file AgentScripts/GuideCheck.cs --entry GuideCheck.Open
//   (Play Mode) --entry GuideCheck.Aim --args '[true, -1, 0.0, 0.0, 0.0, 3.0, 1]'  — подсказка, шар (−1 — курс от +X), курс°, винт, высота, наклон°, камера
public static class GuideCheck
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    public static string Open() => EditorSceneManager.OpenScene("Assets/_Project/Scenes/Training.unity").path;

    public static string Aim(bool help, int target, double headingDeg, double side, double height, double elevationDeg, int camera)
    {
        var mode = UnityEngine.Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        var aimMode = Enum.Parse(t.GetNestedType("Mode", BindingFlags.NonPublic), "Aim");
        if (t.GetField("mode", Any).GetValue(mode).ToString() == "PlaceCue")
            frame.PlaceCueBall(0, -frame.Spec.PlayLength / 4 - 0.05, 0);
        t.GetField("aimHelp", Any).SetValue(mode, help);
        t.GetMethod("SetMode", Any).Invoke(mode, new[] { aimMode });
        ((BallsView)t.GetField("ballsView", Any).GetValue(mode)).Show(frame.Balls);

        var aim = (AimControl)t.GetField("aim", Any).GetValue(mode);
        var a = typeof(AimControl);
        double heading = headingDeg * Math.PI / 180;
        int cue = (int)t.GetField("cueBall", Any).GetValue(mode);
        // С target курс отсчитывается от линии центров битка и этого шара.
        if (target >= 0)
        {
            var d = frame.Balls[target].Position - frame.Balls[cue].Position;
            heading += Math.Atan2(d.Y, d.X);
        }
        a.GetField("heading", Any).SetValue(aim, heading);
        a.GetField("side", Any).SetValue(aim, side);
        a.GetField("height", Any).SetValue(aim, height);
        a.GetField("elevation", Any).SetValue(aim, elevationDeg * Math.PI / 180);
        aim.Cameras.Mode = (CameraMode)camera;
        return "ok";
    }

    public static string Report()
    {
        var mode = UnityEngine.Object.FindFirstObjectByType<TrainingMode>();
        var preview = ((AimGuide)typeof(TrainingMode).GetField("guide", Any).GetValue(mode)).Preview;
        var frame = (LocalBarsPool.Rules.FrameRules)typeof(TrainingMode).GetProperty("Frame", Any).GetValue(mode);
        string balls = "";
        for (int i = 0; i < frame.Balls.Length; i++)
            if (frame.Balls[i].InPlay) balls += $" {i}:({frame.Balls[i].Position.X:F2},{frame.Balls[i].Position.Y:F2})";
        return (preview == null ? "no preview" : $"target {preview.Target} ghost {preview.Ghost} paths {preview.Paths.Count}") + " |" + balls;
    }

    // Сколько миллисекунд строится подсказка на текущей позиции (среднее из n).
    public static string Bench(int n)
    {
        var mode = UnityEngine.Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        var aim = (AimControl)t.GetField("aim", Any).GetValue(mode);
        var sim = new ShotSimulator(frame.Spec, frame.Spec.Id.StartsWith("pool") ? PhysicsParams.Pool : PhysicsParams.Pyramid);
        var cue = (CueSpec)t.GetField("cueSpec", Any).GetValue(mode);
        int ball = (int)t.GetField("cueBall", Any).GetValue(mode);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < n; i++) AimPreview.Build(sim, frame.Balls, ball, aim.Heading, cue);
        return $"{watch.Elapsed.TotalMilliseconds / n:F3} ms";
    }

    // Бьёт текущим прицелом (как AimControl) и сравнивает, где биток коснулся шара, с призраком подсказки, мм.
    public static string Strike(double speed)
    {
        var mode = UnityEngine.Object.FindFirstObjectByType<TrainingMode>();
        var t = typeof(TrainingMode);
        var aim = (AimControl)t.GetField("aim", Any).GetValue(mode);
        var frame = (LocalBarsPool.Rules.FrameRules)t.GetProperty("Frame", Any).GetValue(mode);
        int cue = (int)t.GetField("cueBall", Any).GetValue(mode);
        var ghost = ((AimGuide)t.GetField("guide", Any).GetValue(mode)).Preview?.Ghost;
        var shot = new ShotParams(ShotParams.PivotHeading(aim.Heading, aim.Side, frame.Spec.BallRadius), aim.Elevation, aim.Side, aim.Height, speed);
        t.GetMethod("OnStruck", Any).Invoke(mode, new object[] { shot });
        var result = (ShotResult)t.GetField("current", Any).GetValue(mode);
        foreach (var e in result.Events)
            if (e.Type == ShotEventType.BallBall && (e.Ball == cue || e.Other == cue))
                return ghost == null ? "no ghost" : $"contact off ghost by {(result.Sample(cue, e.Time).Position - ghost.Value).Horizontal.Length * 1000:F2} mm";
        return "no contact";
    }

    public static string Undo()
    {
        var mode = UnityEngine.Object.FindFirstObjectByType<TrainingMode>();
        typeof(TrainingMode).GetMethod("Undo", Any).Invoke(mode, null);
        return "undone";
    }
}
