using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace CncData
{
    [Serializable] public class AxisData { public float min_position; public float max_position; public float current_position; public string units; }
    [Serializable] public class AxesData { public AxisData x, y, z, a, c; }
    [Serializable] public class SpindleData { public float position; public float speed; public string units; }
    [Serializable] public class ToolChangerData { public int current_tool; public string position; }
    [Serializable] public class WorkpieceZeroData { public float x, y, z; }

    [Serializable]
    public class MachineData
    {
        public string machine_id;
        public string model;
        public AxesData axes;
        public SpindleData spindle;
        public ToolChangerData tool_changer;
        public WorkpieceZeroData workpiece_zero;
        public string timestamp;
        public string status;
    }

    [Serializable]
    public class Snapshot { public MachineData cnc_machine; }
}

/// <summary>
/// ЛР3: опрашивает JSON-источник данных ЧПУ (https://karasevv.com/test/mt_data.json),
/// разбирает его и раздаёт снимки подписчикам. Ошибки сети/парсинга — не роняют
/// сцену, а сообщаются через ErrorReceived.
/// </summary>
public class CncDataFeed : MonoBehaviour
{
    public string url = "https://karasevv.com/test/mt_data.json";
    public float interval = 10f;   // секунд между запросами
    public int timeoutSec = 10;
    public bool runOnStart = true;

    public CncData.MachineData LastData { get; private set; }
    public bool HasData => LastData != null;

    public event Action<CncData.MachineData> DataReceived;
    public event Action<string> ErrorReceived;

    IEnumerator Start()
    {
        if (!runOnStart) yield break;
        while (enabled)
        {
            yield return FetchRoutine();
            yield return new WaitForSeconds(interval);
        }
    }

    public void RequestOnce() { StartCoroutine(FetchRoutine()); }

    IEnumerator FetchRoutine()
    {
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.timeout = timeoutSec * 1000;
            yield return req.SendWebRequest();

            bool failed = req.result != UnityWebRequest.Result.Success;
            if (failed)
            {
                if (ErrorReceived != null) ErrorReceived("Запрос не удался: " + req.error);
                yield break;
            }

            CncData.Snapshot snap = null;
            try { snap = JsonUtility.FromJson<CncData.Snapshot>(req.downloadHandler.text); }
            catch (Exception e) { if (ErrorReceived != null) ErrorReceived("Ошибка разбора JSON: " + e.Message); }

            if (snap == null || snap.cnc_machine == null)
            {
                if (ErrorReceived != null) ErrorReceived("JSON не содержит блок cnc_machine");
                yield break;
            }

            LastData = snap.cnc_machine;
            if (DataReceived != null) DataReceived(LastData);
        }
    }
}