using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Оркестратор обрабатывающей ячейки (ЛР1).
/// Цикл: деталь появляется на входном конвейере и едет в очередь к стопору;
/// когда деталь достигла конца входной ленты, манипулятор загрузки ставит её
/// в станок ЧПУ -> станок обрабатывает -> манипулятор выгрузки ставит деталь
/// на выходной конвейер (очередь без стаканных деталей) -> тележка-погрузчик
/// забирает готовые цилиндры со stations погрузки и ставит их на стеллаж-накопитель.
/// Станок не начинает новую партию, пока выходная лента заполнена.
/// Всё запускается автоматически при старте (Play).
/// </summary>
public class WorkshopController : MonoBehaviour
{
    [Header("Ссылки на ячейку")]
    public CncMachine machine;
    public RobotArm armIn;
    public RobotArm armOut;
    public ConveyorBelt infeed;
    public ConveyorBelt outfeed;
    public CartMover cart;
    public Transform[] cartSlots;   // посадочные места деталей на тележке
    public ShelfRack rack;          // стеллаж-накопитель готовой продукции

    [Header("Деталь")]
    public GameObject partPrefab;
    public float spawnInterval = 4f;    // сек между появлением новых деталей
    public int maxParts = 6;            // максимум деталей «в работе» одновременно
    public Vector3 spawnLocal = new Vector3(-4.3f, 0.5f, 0f);  // локально входному конвейеру

    [Header("Станции (мировые координаты)")]
    public Vector3 pickPos = new Vector3(-3.7f, 0.97f, 4.2f);    // конец входного конвейера
    public Vector3 machineInPos = new Vector3(0f, 1.85f, 4.7f);   // центр дверного проёма новой модели (дверь 0.83..2.83 м, грань -Z)
    public Vector3 placeOutPos = new Vector3(3.85f, 0.97f, 4.2f);// начало выходного конвейера
    public int loadStationIndex = 0;    // waypoint тележки, на котором происходит погрузка
    public int unloadStationIndex = 3;  // waypoint тележки, на котором происходит выгрузка
    public int outfeedCapacity = 4;     // выходная лента «заполнена» при таком числе деталей

    [Header("Управление линией (ЛР3)")]
    public bool lineEnabled = true;   // false: новые детали не спавнятся, цикл ячейки не стартует

    [Header("Тайминги, сек")]
    public float reachTime = 1.0f;
    public float shortMoveTime = 0.55f;

    /// Локальная цель «парковки» манипулятора (рука сложена вверх).
    public Vector3 parkLocal = new Vector3(0.7f, 1.35f, 0f);

    GameObject readyPart;
    bool machineDoneFlag;
    int inCycle; // деталей «в цикле» (на ленте/в руках/в станке)

    void Start()
    {
        infeed.PartReachedEnd += OnInfeedEnd;
        machine.ProcessingCompleted += OnMachineDone;
        StartCoroutine(SpawnLoop());
        StartCoroutine(CellLoop());
        StartCoroutine(CartLogisticsLoop());
        ParkArm(armIn);
        ParkArm(armOut);
    }

    IEnumerator SpawnLoop()
    {
        while (true)
        {
            yield return Wait(spawnInterval);
            if (!lineEnabled) continue; // ЛР3: линия на паузе — новые детали не спавнятся
            if (infeed.PartCount + inCycle >= maxParts) continue;
            GameObject go = Instantiate(partPrefab, infeed.transform);
            go.transform.localPosition = spawnLocal;
            infeed.AddPart(go);
        }
    }

    /// Деталь достигла конца входной ленты. Станок берёт её только теперь:
    /// если ячейка свободна — деталь становится готовой к съёму; если занята —
    /// она просто стоит в очереди на ленте (зазор держит ConveyorBelt).
    void OnInfeedEnd(GameObject part)
    {
        if (readyPart == null) readyPart = part;
    }

    void OnMachineDone() { machineDoneFlag = true; }

    // ---------------- Логистика тележки ----------------

    IEnumerator CartLogisticsLoop()
    {
        while (true)
        {
            yield return null;
            if (cart == null || !cart.Waiting) continue;
            if (cart.StoppedAt == loadStationIndex) LoadCart();
            else if (cart.StoppedAt == unloadStationIndex) UnloadCart();
        }
    }

    void LoadCart()
    {
        if (outfeed == null || cartSlots == null) return;
        foreach (Transform s in cartSlots)
        {
            if (outfeed.PartCount == 0) break;
            if (PartOn(s) != null) continue;          // слот занят
            GameObject part = outfeed.Parts[0];       // ведущая деталь у стопора
            outfeed.RemovePart(part);
            part.transform.SetParent(s, false);
            part.transform.localPosition = Vector3.zero;
            inCycle = Mathf.Max(0, inCycle - 1);
        }
    }

    void UnloadCart()
    {
        if (rack == null || cartSlots == null) return;
        foreach (Transform s in cartSlots)
        {
            if (rack.IsFull) break;
            GameObject part = PartOn(s);
            if (part == null) continue;
            rack.TryStore(part);
        }
    }

    static GameObject PartOn(Transform slot)
    {
        if (slot == null) return null;
        for (int i = 0; i < slot.childCount; i++)
        {
            Transform c = slot.GetChild(i);
            if (c != null) return c.gameObject;
        }
        return null;
    }

    // ---------------- Цикл ячейки ----------------

    IEnumerator CellLoop()
    {
        while (true)
        {
            yield return new WaitUntil(() => lineEnabled);          // ЛР3: пауза между циклами
            // станок не начинает новую партию, пока выходная лента заполнена
            yield return new WaitUntil(() => outfeed == null || outfeed.PartCount < outfeedCapacity);
            yield return new WaitUntil(() => readyPart != null);    // ждём прибытие детали в конец 1-й ленты
            GameObject part = readyPart;
            readyPart = null;

            machine.SetDoor(true);
            yield return Wait(0.5f);

            // --- манипулятор загрузки: pick-up со стопора -> в станок ---
            yield return MoveArm(armIn, pickPos);
            armIn.Grip(false); yield return Wait(0.35f);
            armIn.Grip(true);  yield return Wait(0.45f);
            armIn.AttachPart(part);          // цилиндр телепортируется в захват
            // Очередь сдвигается только ПОСЛЕ захвата: следующая деталь
            // приезжает на место, когда рука уже держит предыдущую.
            infeed.RemovePart(part);
            inCycle++;
            yield return MoveArm(armIn, pickPos + Vector3.up * 0.45f, shortMoveTime);
            yield return MoveArm(armIn, machineInPos);
            armIn.Grip(false); yield return Wait(0.35f);
            part.transform.SetParent(null, true);
            part.transform.position = machineInPos; // страховочная точная посадка
            yield return MoveArm(armIn, machineInPos + Vector3.up * 0.4f, shortMoveTime);
            ParkArm(armIn);

            // --- станок ЧПУ: дверь закрывается быстро (260°/с), ждём минимум ---
            machine.SetDoor(false);
            yield return Wait(0.4f);
            machineDoneFlag = false;
            machine.StartProcessing();
            yield return new WaitUntil(() => machineDoneFlag);
            machine.SetDoor(true);
            yield return Wait(0.5f);

            // --- манипулятор выгрузки: из станка -> на выходной конвейер ---
            yield return MoveArm(armOut, machineInPos);
            armOut.Grip(false); yield return Wait(0.35f);
            armOut.Grip(true);  yield return Wait(0.45f);
            armOut.AttachPart(part);         // цилиндр телепортируется в захват
            yield return MoveArm(armOut, machineInPos + Vector3.up * 0.45f, shortMoveTime);
            yield return MoveArm(armOut, placeOutPos);
            armOut.Grip(false); yield return Wait(0.35f);
            part.transform.SetParent(null, true);
            part.transform.position = placeOutPos;
            part.transform.SetParent(outfeed.transform, true);
            outfeed.AddPart(part);
            yield return MoveArm(armOut, machineInPos + Vector3.up * 0.4f, shortMoveTime);
            ParkArm(armOut);

            yield return Wait(0.6f);
        }
    }

    void ParkArm(RobotArm arm) { arm.ReachLocal(parkLocal); }

    IEnumerator MoveArm(RobotArm arm, Vector3 worldTarget, float? time = null)
    {
        arm.ReachWorld(worldTarget);
        yield return Wait(time ?? reachTime);
    }

    IEnumerator Wait(float t)
    {
        float end = Time.time + t;
        while (Time.time < end) yield return null;
    }
}