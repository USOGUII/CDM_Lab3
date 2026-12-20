using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Стеллаж-накопитель готовой продукции. Слоты — пустые Transform'ы,
/// которые расставляет WorkshopBuilder по габаритам модели стеллажа.
/// Тележка привозит цилиндры с выходной ленты и ставит их в свободные слоты.
/// </summary>
public class ShelfRack : MonoBehaviour
{
    public List<Transform> slots = new List<Transform>();

    readonly List<GameObject> occupied = new List<GameObject>();

    public bool IsFull => occupied.Count >= slots.Count;
    public int FreeCount => slots.Count - occupied.Count;
    public int StoredCount => occupied.Count;

    /// Поставить деталь в первый свободный слот. True — если удалось.
    public bool TryStore(GameObject part)
    {
        if (part == null) return false;
        occupied.RemoveAll(o => o == null);
        if (IsFull) return false;

        foreach (Transform s in slots)
        {
            if (s == null) continue;
            bool taken = false;
            foreach (GameObject o in occupied)
                if (o.transform.parent == s) { taken = true; break; }
            if (taken) continue;

            part.transform.SetParent(s, false);
            part.transform.localPosition = Vector3.zero;
            occupied.Add(part);
            return true;
        }
        return false;
    }
}