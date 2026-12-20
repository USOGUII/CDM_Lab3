#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ЛР3: строит сцену «живой линии» — сначала собирает базовый цех (WorkshopBuilder, ЛР1),
/// затем добавляет объект LiveFeed (CncDataFeed + WorkshopLiveBridge + LiveHud),
/// привязывает его к компонентам сцены и сохраняет сцену как Assets/Scenes/WorkshopLine.unity.
///
/// Меню: Workshop -> Build Live Line (Lab 3)
/// Batch: Unity.exe -batchmode -quit -projectPath <проект> -executeMethod Lab3Builder.Build
/// </summary>
public static class Lab3Builder
{
    const string LiveScenePath = "Assets/Scenes/WorkshopLine.unity";

    [MenuItem("Workshop/Build Live Line (Lab 3)")]
    public static void Build()
    {
        // 1) Базовая сцена цеха (идемпотентно пересобирается)
        WorkshopBuilder.Build();

        // 2) Живые данные + мост + HUD
        GameObject feedGo = new GameObject("LiveFeed");
        CncDataFeed feed = feedGo.AddComponent<CncDataFeed>();
        feed.url = "https://karasevv.com/test/mt_data.json";
        feed.interval = 10f;
        feed.runOnStart = true;

        WorkshopController ctrl = Object.FindAnyObjectByType<WorkshopController>();
        CncMachine machine = Object.FindAnyObjectByType<CncMachine>();
        CartMover cart = Object.FindAnyObjectByType<CartMover>();

        ConveyorBelt infeed = null, outfeed = null;
        foreach (ConveyorBelt b in Object.FindObjectsByType<ConveyorBelt>())
        {
            if (b.name.Contains("In")) infeed = b;
            else outfeed = b;
        }

        WorkshopLiveBridge bridge = feedGo.AddComponent<WorkshopLiveBridge>();
        bridge.feed = feed;
        bridge.controller = ctrl;
        bridge.machine = machine;
        bridge.infeed = infeed;
        bridge.outfeed = outfeed;
        bridge.cart = cart;

        LiveHud hud = feedGo.AddComponent<LiveHud>();
        hud.feed = feed;

        // 3) Сохранение отдельной сцены линии
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), LiveScenePath);
        Debug.Log("[Lab3Builder] Живая линия собрана: " + LiveScenePath);
    }
}
#endif