using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Конвейер: двигает добавленные детали вдоль локальной +X.
/// Когда деталь доходит до конца (endLocalX) — она перестаёт двигаться
/// и срабатывает событие PartReachedEnd (дальше судьбой детали
/// управляет WorkshopController).
/// </summary>
public class ConveyorBelt : MonoBehaviour
{
    public float speed = 1.1f;       // м/с
    public float endLocalX = 5f;     // конец конвейера в локальных координатах
    public bool running = true;      // пауза (ЛР3: линия встаёт, если статус станка ≠ running)
    public Transform[] rollers;      // валики (крутятся для анимации)
    public float rollerSpinDeg = 240f;

    readonly List<GameObject> parts = new List<GameObject>();

    public event Action<GameObject> PartReachedEnd;
    public int PartCount => parts.Count;

    /// Деталь должна быть уже дочерним объектом этого конвейера.
    public void AddPart(GameObject part)
    {
        if (part != null && !parts.Contains(part)) parts.Add(part);
    }

    void Update()
    {
        if (!running) return;   // на паузе конвейер и валики полностью останавливаются
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            GameObject p = parts[i];
            if (p == null) { parts.RemoveAt(i); continue; }

            p.transform.localPosition += Vector3.right * (speed * Time.deltaTime);
            if (p.transform.localPosition.x >= endLocalX)
            {
                parts.RemoveAt(i);
                if (PartReachedEnd != null) PartReachedEnd(p);
            }
        }

        if (rollers != null)
            foreach (Transform r in rollers)
                if (r) r.Rotate(0f, -rollerSpinDeg * Time.deltaTime, 0f, Space.Self);
    }
}