using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class GameViewInfo
{
    public static string Show()
    {
        var type = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        string text = "";
        foreach (var w in Resources.FindObjectsOfTypeAll(type))
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            foreach (var name in new[] { "selectedSizeIndex", "lowResolutionForAspectRatios", "targetSize", "currentGameViewSize", "m_defaultScale", "forceLowResolutionAspectRatios" })
            {
                var p = type.GetProperty(name, f);
                var fi = type.GetField(name, f);
                object v = p != null ? p.GetValue(w) : fi?.GetValue(w);
                if (v != null) text += $"{name}={v}; ";
            }
            var zoom = type.GetField("m_ZoomArea", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(w);
            if (zoom != null) text += "scale=" + zoom.GetType().GetProperty("scale")?.GetValue(zoom) + "; ";
            text += "pos=" + ((EditorWindow)w).position + " | ";
        }
        return text + " dpi=" + Screen.dpi;
    }

    // Сбрасывает лупу окна Game (Scale) на 1x: при увеличении картинка растягивается и выглядит пиксельной.
    public static string ResetScale()
    {
        var type = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        foreach (var w in Resources.FindObjectsOfTypeAll(type))
        {
            type.GetMethod("SnapZoom", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(w, new object[] { 1f });
            ((EditorWindow)w).Repaint();
        }
        return Show();
    }
}
