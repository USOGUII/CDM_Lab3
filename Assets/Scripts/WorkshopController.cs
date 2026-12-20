using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Оркестратор обрабатывающей ячейки (ЛР1).
/// Цикл: деталь появляется на входном конвейере -> манипулятор загрузки ставит её
/// в станок ЧПУ -> станок обрабатывает -> манипулятор выгрузки ставит деталь
/// на выходной конвейер -> тележка (AGV) забирает её на станции погрузки.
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
    public Transform cartSlot;   // посадочное место детали на тележке

    [Header("Деталь")]
    public GameObject partPrefab;
    public float spawnInterval = 6f;   // сек между появлением новых деталей
    public int maxParts = 3;           // максимум деталей «в работе» одновременно
    public Vector3 spawnLocal = new Vector3(-4.3f, 0.44f, 0f); // локально входному конвейеру

    [Header("Станции (мировые координаты)")]
    public Vector3 pickPos = new Vector3(-3.7f, 0.89f, 4.2f);    // конец входного конвейера
    public Vector3 machineInPos = new Vector3(0f, 1.2f, 5.0f);   // внутри станка
    public Vector3 placeOutPos = new Vector3(3.85f, 0.89f, 4.2f);// начало выходного конвейера
    public int loadStationIndex = 2;  // waypoint тележки, на котором происходит погрузка

    [Header("Управление линией (ЛР3)")]
    public bool lineEnabled = true;   // false: новые детали не спавнятся, цикл ячейки не стартует

    [Header("Тайминги, сек")]
    public float reachTime = 1.4f;
    public float shortMoveTime = 0.8f;

    /// Локальная цель «парковки» манипулятора (рука сложена вверх).
    public Vector3 parkLocal = new Vector3(0.7f, 1.35f, 0f);

    GameObject readyPart;
    readonly List<GameObject> waitingForCart = new List<GameObject>();
    bool machineDoneFlag;
    int inCycle; // деталей «в цикле» (в руках/в станке/на тележке по пути)

    void Start()
    {
        infeed.PartReachedEnd += OnInfeedEnd;
        outfeed.PartReachedEnd += OnOutfeedEnd;
        machine.ProcessingCompleted += OnMachineDone;
        StartCoroutine(SpawnLoop());
        StartCoroutine(CellLoop());
        StartCoroutine(CartLoadingLoop());
        ParkArm(armIn);
        ParkArm(armOut);
    }

    IEnumerator SpawnLoop()
    {
        while (true)
        {
            yield return Wait(spawnInterval);
            if (!lineEnabled) continue; // ЛР3: линия на паузе — новые детали не спавнятся
            if (infeed.PartCount + waitingForCart.Count + inCycle >= maxParts) continue;
            GameObject go = Instantiate(partPrefab, infeed.transform);
            go.transform.localPosition = spawnLocal;
            infeed.AddPart(go);
        }
    }

    void OnInfeedEnd(GameObject part)
    {
        if (readyPart == null)
        {
            readyPart = part; // деталь дошла до стопора — ждёт манипулятор
        }
        else
        {
            // Очередь: отодвигаем деталь назад и возвращаем её на конвейер,
            // чтобы не наезжать на готовую к съёму.
            Vector3 p = part.transform.localPosition;
            part.transform.localPosition = new Vector3(p.x - 1.2f, p.y, p.z);
            StartCoroutine(ReQueue(part));
        }
    }

    IEnumerator ReQueue(GameObject part)
    {
        yield return Wait(0.2f);
        if (part != null) infeed.AddPart(part);
    }

    void OnOutfeedEnd(GameObject part)
    {
        waitingForCart.Add(part);
        // Не копим готовые детали в одной точке (стопкой наезжают друг в друга):
        // выстраиваем их в очередь за стопором выходного конвейера.
        if (part != null && outfeed != null)
        {
            Vector3 p = part.transform.localPosition;
            p.x = outfeed.endLocalX - 0.9f * (waitingForCart.Count - 1);
            part.transform.localPosition = p;
        }
    }

    void OnMachineDone() { machineDoneFlag = true; }

    IEnumerator CartLoadingLoop()
    {
        while (true)
        {
            yield return null;
            if (waitingForCart.Count == 0) continue;
            if (cart != null && cart.Waiting && cart.StoppedAt == loadStationIndex)
            {
                int slot = 0;
                foreach (GameObject p in waitingForCart)
                {
                    if (p == null) continue;
                    p.transform.SetParent(cartSlot, false);
                    // разкладываем готовые детали по местам на платформе, а не в одну точку
                    p.transform.localPosition = new Vector3(0.7f * slot, 0f, 0f);
                    slot++;
                }
                waitingForCart.Clear();
                inCycle = Mathf.Max(0, inCycle - 1);
            }
        }
    }

    IEnumerator CellLoop()
    {
        while (true)
        {
            yield return new WaitUntil(() => lineEnabled); // ЛР3: пауза между циклами ячейки
            yield return new WaitUntil(() => readyPart != null);
            GameObject part = readyPart;
            readyPart = null;
            inCycle++;

            machine.SetDoor(true);
            yield return Wait(1.2f);

            // --- манипулятор загрузки:pick-up со стопора -> в станок ---
            yield return MoveArm(armIn, pickPos);
            armIn.Grip(false); yield return Wait(0.35f);
            armIn.Grip(true);  yield return Wait(0.45f);
            part.transform.SetParent(armIn.Hand, true);
            yield return MoveArm(armIn, pickPos + Vector3.up * 0.45f, shortMoveTime);
            yield return MoveArm(armIn, machineInPos);
            armIn.Grip(false); yield return Wait(0.35f);
            part.transform.SetParent(null, true);
            part.transform.position = machineInPos; // страховочная точная посадка
            yield return MoveArm(armIn, machineInPos + Vector3.up * 0.4f, shortMoveTime);
            ParkArm(armIn);

            // --- станок ЧПУ ---
            machine.SetDoor(false);
            yield return Wait(1.0f);
            machineDoneFlag = false;
            machine.StartProcessing();
            yield return new WaitUntil(() => machineDoneFlag);
            machine.SetDoor(true);
            yield return Wait(1.2f);

            // --- манипулятор выгрузки: из станка -> на выходной конвейер ---
            yield return MoveArm(armOut, machineInPos);
            armOut.Grip(false); yield return Wait(0.35f);
            armOut.Grip(true);  yield return Wait(0.45f);
            part.transform.SetParent(armOut.Hand, true);
            yield return MoveArm(armOut, machineInPos + Vector3.up * 0.45f, shortMoveTime);
            yield return MoveArm(armOut, placeOutPos);
            armOut.Grip(false); yield return Wait(0.35f);
            part.transform.SetParent(null, true);
            part.transform.position = placeOutPos;
            part.transform.SetParent(outfeed.transform, true);
            outfeed.AddPart(part);
            yield return MoveArm(armOut, machineInPos + Vector3.up * 0.4f, shortMoveTime);
            ParkArm(armOut);

            yield return Wait(1.0f);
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