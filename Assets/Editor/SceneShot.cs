#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Пакетный съём скриншота живой линии для отчёта (batch-режим, GUI не нужен):
///   Unity.exe -batchmode -quit -projectPath <путь_к_проекту> -executeMethod SceneShot.Capture -logFile <лог>
///
/// Открывает сцену WorkshopLine.unity, рендерит Main Camera в RenderTexture и сохраняет PNG.
/// (HUD живёт в OnGUI и виден только в Play-режиме — его скриншоты делаются в редакторе.)
/// </summary>
public static class SceneShot
{
    const string ScenePath = "Assets/Scenes/WorkshopLine.unity";
    const string OutDir = @"C:\Users\utesh\labs\screenshots";

    public static void Capture()
    {
        Directory.CreateDirectory(OutDir);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject camGo = GameObject.Find("Main Camera");
        if (camGo == null) { Debug.LogError("SceneShot: Main Camera not found"); return; }
        Camera cam = camGo.GetComponent<Camera>();

        SavePng(cam, Path.Combine(OutDir, "lab3_line.png"), 1920, 1080);
        Debug.Log("SceneShot: done");
    }

    static void SavePng(Camera cam, string path, int w, int h)
    {
        RenderTexture rt = new RenderTexture(w, h, 24);
        rt.Create();
        RenderTexture prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = prev;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("SceneShot: saved " + path + " (" + new FileInfo(path).Length + " bytes)");
    }
}
#endif