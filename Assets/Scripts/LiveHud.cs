using UnityEngine;

/// <summary>
/// ЛР3: HUD-панель в углу экрана, показывающая живые данные станка ЧПУ
/// (через CncDataFeed): статус, отметка времени, положения осей с диапазонами,
/// обороты шпинделя, инструмент. Значения осей вне указанного в JSON диапазона
/// подсвечиваются красным (валидация как в парсере ЛР2).
/// Подписи — латиницей (встроенный шрифт Unity может не содержать кириллицу).
/// </summary>
public class LiveHud : MonoBehaviour
{
    public CncDataFeed feed;

    public int AnomalyCount { get; private set; }
    private string _err = "";
    private GUIStyle _title, _label, _warn, _ok;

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
        _err = "";
        Validate(d);
    }

    void OnError(string e) { _err = e; }

    static bool OutOfRange(CncData.AxisData ax)
        => ax != null && (ax.current_position < ax.min_position || ax.current_position > ax.max_position);

    void Validate(CncData.MachineData d)
    {
        AnomalyCount = 0;
        if (d.axes == null) return;
        if (OutOfRange(d.axes.x)) AnomalyCount++;
        if (OutOfRange(d.axes.y)) AnomalyCount++;
        if (OutOfRange(d.axes.z)) AnomalyCount++;
        if (OutOfRange(d.axes.a)) AnomalyCount++;
        if (OutOfRange(d.axes.c)) AnomalyCount++;
    }

    void EnsureStyles()
    {
        if (_title != null) return;
        _title = new GUIStyle(GUI.skin.box)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        _label = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        _warn = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        _warn.normal.textColor = Color.red;
        _ok = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        _ok.normal.textColor = new Color(0.25f, 0.9f, 0.35f);
    }

    void OnGUI()
    {
        EnsureStyles();
        GUILayout.BeginArea(new Rect(12, 12, 370, 280));
        GUILayout.Box("CNC-001  |  LIVE DATA (Lab 3)", _title, GUILayout.Height(26));

        if (feed == null || !feed.HasData)
        {
            GUILayout.Label(string.IsNullOrEmpty(_err) ? "Waiting for data..." : "Feed error: " + _err, _warn);
        }
        else
        {
            CncData.MachineData d = feed.LastData;
            bool running = d.status == "running";
            GUILayout.Label($"Machine: {d.machine_id} ({d.model})", _label);
            GUILayout.Label($"Status: {d.status}   Time: {d.timestamp}", running ? _ok : _warn);
            GUILayout.Space(4);

            if (d.axes != null)
            {
                GUILayout.Label("Axes (current, range):", _label);
                AxisLine("X", d.axes.x);
                AxisLine("Y", d.axes.y);
                AxisLine("Z", d.axes.z);
                AxisLine("A", d.axes.a);
                AxisLine("C", d.axes.c);
            }

            GUILayout.Space(4);
            if (d.spindle != null)
                GUILayout.Label($"Spindle: {d.spindle.speed:0} rpm, position {d.spindle.position:0}", _label);
            if (d.tool_changer != null)
                GUILayout.Label($"Tool: #{d.tool_changer.current_tool} ({d.tool_changer.position})", _label);
            if (AnomalyCount > 0)
                GUILayout.Label($"! Out-of-range axes: {AnomalyCount}", _warn);
        }

        if (!string.IsNullOrEmpty(_err) && feed != null && feed.HasData)
            GUILayout.Label("Last error: " + _err, _warn);

        GUILayout.EndArea();
    }

    void AxisLine(string name, CncData.AxisData ax)
    {
        if (ax == null) return;
        string s = $"  {name}: {ax.current_position:0.0} {ax.units}  [{ax.min_position:0.##}; {ax.max_position:0.##}]";
        GUILayout.Label(s, OutOfRange(ax) ? _warn : _label);
    }
}