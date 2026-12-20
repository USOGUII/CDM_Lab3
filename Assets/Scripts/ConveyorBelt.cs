using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Конвейер: двигает добавленные детали вдоль локальной +X.
/// Детали не стакаются в одну точку: каждая догоняет только ведущую перед ней
/// и останавливается на расстоянии minGap, а ведущая упирается в стопор в конце
/// ленты (endLocalX). Когда ведущая деталь впервые достигает конца, ровно один
/// раз срабатывает событие PartReachedEnd; после этого деталь стоит на ленте
/// (образуя очередь), пока WorkshopController не заберёт её через RemovePart.
/// </summary>
public class ConveyorBelt : MonoBehaviour
{
    public float speed = 1.1f;       // м/с
    public float endLocalX = 5f;     // конец конвейера в локальных координатах
    public float minGap = 0.85f;     // минимальный зазор между деталями в очереди
    public bool running = true;      // пауза (ЛР3: линия встаёт, если статус станка ≠ running)
    public Transform[] rollers;      // валики (крутятся для анимации)
    public float rollerSpinDeg = 240f;

    // parts[0] — ведущая деталь (ближе всех к концу). Список отсортирован по убыванию X.
    public List<GameObject> Parts => parts;
    readonly List<GameObject> parts = new List<GameObject>();
    readonly Dictionary<GameObject, bool> reachedEnd = new Dictionary<GameObject, bool>();

    public event Action<GameObject> PartReachedEnd;
    public int PartCount => parts.Count;

    /// Деталь должна быть уже дочерним объектом этого конвейера.
    public void AddPart(GameObject part)
    {
        if (part == null || parts.Contains(part)) return;
        parts.Add(part);
        reachedEnd[part] = false;
        parts.Sort((a, b) => b.transform.localPosition.x.CompareTo(a.transform.localPosition.x));
    }

    /// Забрать деталь с ленты (съём манипулятором или погрузка на тележку).
    public void RemovePart(GameObject part)
    {
        parts.Remove(part);
        reachedEnd.Remove(part);
    }

    void Update()
    {
        if (running)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                GameObject p = parts[i];
                if (p == null) { parts.RemoveAt(i); reachedEnd.Remove(p); i--; continue; }

                Transform pt = p.transform;
                float limit = (i == 0) ? endLocalX : parts[i - 1].transform.localPosition.x - minGap;
                float target = Mathf.Min(pt.localPosition.x + speed * Time.deltaTime, limit);
                target = Mathf.Min(target, endLocalX);
                pt.localPosition = new Vector3(target, pt.localPosition.y, pt.localPosition.z);

                if (target >= endLocalX - 0.001f)
                {
                    bool was = reachedEnd.TryGetValue(p, out bool v) && v;
                    if (!was)
                    {
                        reachedEnd[p] = true;
                        if (PartReachedEnd != null) PartReachedEnd(p);
                    }
                }
            }
        }

        if (rollers != null)
            foreach (Transform r in rollers)
                if (r) r.Rotate(0f, -rollerSpinDeg * Time.deltaTime, 0f, Space.Self);
    }
}