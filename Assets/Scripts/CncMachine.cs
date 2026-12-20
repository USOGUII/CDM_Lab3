using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Станок с ЧПУ: распашная дверь, вращающийся шпиндель, сигнальная лампа
/// и цикл обработки. Используется в ЛР1 (симуляция) и ЛР3 (управление по данным JSON).
/// Дверь — пустой Transform-«петля» (pivot) на левом крае дверцы: вращение вокруг Y.
/// </summary>
public class CncMachine : MonoBehaviour
{
    [Header("Визуальные части")]
    public Transform door;              // pivot двери (локальный Y = угол открывания)
    public float doorOpenAngle = 105f;  // градусов
    public float doorSpeedDeg = 260f;   // градусов в секунду (быстрое закрытие)
    public Transform spindle;           // вращается при работе
    public Renderer statusLight;        // лампа: тёмно-зелёная = покой, мигает = обработка

    [Header("Обработка")]
    public float processingTime = 8f;         // сек (полный цикл обработки)
    public float spindleSpeedRpm = 0f;        // текущие обороты (визуальные + из данных ЛР3)
    public float spindleVisualFactor = 0.08f; // rpm -> видимая скорость вращения (град/с)

    public bool IsBusy { get; private set; }
    public bool DoorOpen { get; private set; }

    public event Action ProcessingStarted;
    public event Action ProcessingCompleted;

    Material lightMat;
    readonly Color lightOffColor = new Color(0.10f, 0.30f, 0.12f);
    readonly Color lightOnColor = new Color(0.20f, 1.00f, 0.30f);

    void Awake()
    {
        if (statusLight)
        {
            lightMat = statusLight.material; // рантайм-копия материала, ассет не меняем
            lightMat.color = lightOffColor;
        }
    }

    public void SetDoor(bool open) { DoorOpen = open; }

    public void StartProcessing()
    {
        if (IsBusy) return;
        StartCoroutine(ProcessRoutine());
    }

    IEnumerator ProcessRoutine()
    {
        IsBusy = true;
        if (spindleSpeedRpm <= 0f) spindleSpeedRpm = 6000f;
        if (ProcessingStarted != null) ProcessingStarted();

        float t = 0f;
        while (t < processingTime)
        {
            t += Time.deltaTime;
            if (lightMat) lightMat.color = Mathf.Sin(t * 8f) > 0f ? lightOnColor : lightOffColor;
            yield return null;
        }

        IsBusy = false;
        spindleSpeedRpm = 0f;
        if (ProcessingCompleted != null) ProcessingCompleted();
    }

    void Update()
    {
        if (door)
        {
            float targetAngle = DoorOpen ? doorOpenAngle : 0f;
            float curAngle = door.localEulerAngles.y;
            float newAngle = Mathf.MoveTowards(curAngle, targetAngle, doorSpeedDeg * Time.deltaTime);
            door.localEulerAngles = new Vector3(0f, newAngle, 0f);
        }
        if (spindle && spindleSpeedRpm > 0f)
            spindle.Rotate(0f, spindleSpeedRpm * spindleVisualFactor * Time.deltaTime, 0f);
        if (!IsBusy && lightMat) lightMat.color = lightOffColor;
    }
}