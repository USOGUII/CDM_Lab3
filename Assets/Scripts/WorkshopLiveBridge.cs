using System;
using UnityEngine;

/// <summary>
/// ЛР3: мост между живыми данными ЧПУ (CncDataFeed) и сценой цеха.
/// По каждому полученному снимку:
///  - status == "running"  -> линия работает (спавн деталей, цикл ячейки, конвейеры, тележка);
///  - иначе                -> линия на паузе (детали не спавнятся, новые циклы не стартуют);
///  - spindle.speed        -> скорость вращения шпинделя 3D-модели станка.
/// Ошибки сети/парсинга сцену не роняют: по умолчанию линия продолжает работать
/// по последнему известному состоянию (можно включить pauseLineOnError).
/// </summary>
public class WorkshopLiveBridge : MonoBehaviour
{
    [Header("Источники и цели")]
    public CncDataFeed feed;
    public WorkshopController controller;
    public CncMachine machine;
    public ConveyorBelt infeed;
    public ConveyorBelt outfeed;
    public CartMover cart;

    [Header("Поведение")]
    public bool pauseLineOnError = false; // если true — обрыв связи ставит линию на паузу

    public string LastError { get; private set; } = "";
    public bool LastRunning { get; private set; }

    void OnEnable()
    {
        if (feed != null)
        {
            feed.DataReceived += OnData;
            feed.ErrorReceived += OnError;
        }
    }

    void OnDisable()
    {
        if (feed != null)
        {
            feed.DataReceived -= OnData;
            feed.ErrorReceived -= OnError;
        }
    }

    void OnData(CncData.MachineData d)
    {
        LastError = "";
        LastRunning = string.Equals(d.status, "running", StringComparison.OrdinalIgnoreCase);

        if (controller != null) controller.lineEnabled = LastRunning;
        if (infeed != null) infeed.running = LastRunning;
        if (outfeed != null) outfeed.running = LastRunning;
        if (cart != null) cart.moving = LastRunning;

        if (machine != null && d.spindle != null)
            machine.spindleSpeedRpm = d.spindle.speed;

        Debug.Log($"[LiveBridge] status={d.status} line={LastRunning} spindle={d.spindle?.speed}");
    }

    void OnError(string e)
    {
        LastError = e;
        Debug.LogWarning("[LiveBridge] " + e);
        if (pauseLineOnError && controller != null) controller.lineEnabled = false;
    }
}