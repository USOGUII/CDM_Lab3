using UnityEngine;

/// <summary>
/// Промышленный манипулятор: поворот основания + два звена (плоская 2R-математика, IK)
/// + захват. Цели задаются точками в локальных координатах корня (ReachLocal)
/// или в мировых (ReachWorld). Суставы плавно доводятся MoveTowards.
/// </summary>
public class RobotArm : MonoBehaviour
{
    [Header("Ступени (пустые Transform-ы)")]
    public Transform yawJoint;      // вращение вокруг Y
    public Transform shoulderJoint; // наклон первого звена вокруг Z
    public Transform elbowJoint;    // наклон второго звена вокруг Z
    public Transform wristJoint;    // кисть (она же Hand)
    public Transform fingerLeft;    // левый палец захвата (локально +Z от кисти)
    public Transform fingerRight;   // правый палец захвата (локально -Z от кисти)

    [Header("Геометрия звеньев, м")]
    public float length1 = 1.45f;
    public float length2 = 1.15f;

    [Header("Плавность")]
    public float jointSpeedDeg = 120f; // градусов в секунду
    public float gripSpeed = 2.5f;     // скорость закрытия захвата (0..1)

    const float GripTravel = 0.07f; // ход каждого пальца, м

    Vector3 ikTarget;
    bool hasTarget;
    float[] cur = new float[3]; // yaw, shoulder, elbow (градусы)
    float grip;
    bool gripClosed;
    Vector3 fingerLeftBase, fingerRightBase;

    public Transform Hand => wristJoint != null ? wristJoint : shoulderJoint;
    public bool IsGripping => grip > 0.9f;

    void Awake()
    {
        if (fingerLeft) fingerLeftBase = fingerLeft.localPosition;
        if (fingerRight) fingerRightBase = fingerRight.localPosition;
        hasTarget = false;
    }

    /// Цель в локальных координатах манипулятора.
    public void ReachLocal(Vector3 target) { ikTarget = target; hasTarget = true; }

    /// Цель в мировых координатах.
    public void ReachWorld(Vector3 target) { ReachLocal(transform.InverseTransformPoint(target)); }

    /// Захват/отпускание детали.
    public void Grip(bool closed) { gripClosed = closed; }

    /// Деталь телепортируется прямо в захват (между пальцами), остаётся
    /// вертикальной — рука всегда «держит» цилиндр, а не берёт его издалека.
    public void AttachPart(GameObject part)
    {
        if (part == null) return;
        part.transform.SetParent(Hand, true);
        part.transform.position = Hand.position;
        part.transform.rotation = Quaternion.identity;
    }

    void Update()
    {
        float yawT = cur[0], shoulderT = cur[1], elbowT = cur[2];
        if (hasTarget) SolveIk(ikTarget, out yawT, out shoulderT, out elbowT);

        cur[0] = Mathf.MoveTowards(cur[0], yawT, jointSpeedDeg * Time.deltaTime);
        cur[1] = Mathf.MoveTowards(cur[1], shoulderT, jointSpeedDeg * Time.deltaTime);
        cur[2] = Mathf.MoveTowards(cur[2], elbowT, jointSpeedDeg * Time.deltaTime);

        if (yawJoint) yawJoint.localEulerAngles = new Vector3(0f, cur[0], 0f);
        if (shoulderJoint) shoulderJoint.localEulerAngles = new Vector3(0f, 0f, cur[1]);
        if (elbowJoint) elbowJoint.localEulerAngles = new Vector3(0f, 0f, cur[2]);
        // Кисть «доливает» наклон, чтобы инструмент оставался примерно горизонтальным.
        if (wristJoint) wristJoint.localEulerAngles = new Vector3(0f, 0f, -(cur[1] + cur[2]));

        float gripT = gripClosed ? 1f : 0f;
        grip = Mathf.MoveTowards(grip, gripT, gripSpeed * Time.deltaTime);
        if (fingerLeft) fingerLeft.localPosition = fingerLeftBase + Vector3.forward * (-grip * GripTravel);
        if (fingerRight) fingerRight.localPosition = fingerRightBase + Vector3.forward * (grip * GripTravel);
    }

    /// Планарная 2R-задача: цель задана в локальных координатах корня манипулятора.
    /// Конфигурация — «локоть вверх» (elbow-up).
    void SolveIk(Vector3 target, out float yawDeg, out float shoulderDeg, out float elbowDeg)
    {
        float horiz = new Vector2(target.x, target.z).magnitude;
        float vert = target.y;
        float d = Mathf.Sqrt(horiz * horiz + vert * vert);
        float minD = Mathf.Abs(length1 - length2) + 0.05f;
        float maxD = length1 + length2 - 0.05f;
        d = Mathf.Clamp(d, minD, maxD);

        yawDeg = Mathf.Atan2(target.z, target.x) * Mathf.Rad2Deg;

        float cosA = (d * d + length1 * length1 - length2 * length2) / (2f * d * length1);
        float a1 = Mathf.Acos(Mathf.Clamp(cosA, -1f, 1f));
        float baseAng = Mathf.Atan2(vert, horiz);
        shoulderDeg = (baseAng + a1) * Mathf.Rad2Deg;

        float cosB = (length1 * length1 + length2 * length2 - d * d) / (2f * length1 * length2);
        float interior = Mathf.Acos(Mathf.Clamp(cosB, -1f, 1f));
        elbowDeg = -(Mathf.PI - interior) * Mathf.Rad2Deg;
    }
}