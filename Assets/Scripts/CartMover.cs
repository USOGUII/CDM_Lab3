using UnityEngine;

/// <summary>
/// Тележка (AGV): едет по циклу waypoint-точек с паузами (стоянками).
/// </summary>
public class CartMover : MonoBehaviour
{
    [Header("Маршрут")]
    public Transform[] waypoints;
    public float speed = 2.2f;      // м/с
    public float dwellTime = 2.5f;  // пауза в точке, сек
    public bool loop = true;

    [Header("Состояние")]
    public bool moving = true;

    public int CurrentWaypoint => nextIndex;
    public int StoppedAt { get; private set; } = -1;
    public bool Waiting => Time.time < waitUntil;

    int nextIndex;
    float waitUntil;

    void Start()
    {
        if (waypoints != null && waypoints.Length > 0)
            transform.position = waypoints[0].position;
    }

    void Update()
    {
        if (!moving || waypoints == null || waypoints.Length < 2) return;
        if (Time.time < waitUntil) return;

        Transform target = waypoints[nextIndex];
        Vector3 to = target.position - transform.position;
        to.y = 0f;

        if (to.magnitude > 0.02f)
        {
            transform.position = Vector3.MoveTowards(transform.position, target.position, speed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 5f * Time.deltaTime);
        }
        else
        {
            StoppedAt = nextIndex;
            waitUntil = Time.time + dwellTime;
            nextIndex = (nextIndex + 1) % waypoints.Length;
            if (!loop && nextIndex == 0) moving = false;
        }
    }
}