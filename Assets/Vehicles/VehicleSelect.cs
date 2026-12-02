using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// Menu for choosing a vehicle. Opens on start, when you press R, and after a crash.
[DefaultExecutionOrder(-50)]
public class VehicleSelect : MonoBehaviour
{
    public Vehicle[] vehicles;
    public ChaseCamera chase;

    public static VehicleSelect Instance { get; private set; }
    public Vehicle Current { get; private set; }
    public bool IsOpen { get; private set; }

    bool startHere;                 // false = first start point
    bool canResume;
    string headline;
    double3 firstPoint;
    GUIStyle titleStyle, button, label;

    void Awake()
    {
        Instance = this;
        foreach (var v in vehicles) v.gameObject.SetActive(false);
    }

    void Start()
    {
        var t = CDLODTerrain.Instance;
        firstPoint = new double3(t.startPosition.x, 0, t.startPosition.y);
        if (!GameFlow.Instance) Open("Choose your vehicle");
    }

    void OnDestroy() => Time.timeScale = 1f;

    public void Open(string why, bool resumable = false)
    {
        headline = why;
        canResume = resumable && Current;
        startHere = Current;        // after the first choice, default to staying nearby
        IsOpen = true;
        Time.timeScale = 0f;
    }

    public bool CanResume => canResume;
    public void Resume() { if (canResume) Close(); }

    // From the menu: with a loading screen if there is one.
    void Pick(int i) { if (GameFlow.Instance) GameFlow.Instance.Travel(i); else Choose(i); }

    void Close()
    {
        IsOpen = false;
        Time.timeScale = 1f;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || GameFlow.Covering) return;
        if (!IsOpen)
        {
            if (WeatherMenu.IsOpen && kb[Key.Escape].wasPressedThisFrame) { WeatherMenu.IsOpen = false; return; }
            if (kb[Key.R].wasPressedThisFrame && !(Current is Soldier) || kb[Key.Escape].wasPressedThisFrame) Open("Choose your vehicle", true);
            return;
        }
        if (canResume && kb[Key.Escape].wasPressedThisFrame) { Close(); return; }
        if (kb[Key.Tab].wasPressedThisFrame && Current) startHere = !startHere;
        for (int i = 0; i < vehicles.Length && i < 9; i++)
            if (kb[Key.Digit1 + i].wasPressedThisFrame || kb[Key.Numpad1 + i].wasPressedThisFrame) { Pick(i); return; }
    }

    public void Choose(int index, bool? here = null)
    {
        var v = vehicles[index];
        var origin = FloatingOrigin.Instance;
        double3 near = (here ?? startHere) && Current ? origin.ToMap(Current.transform.position) : firstPoint;
        if (!v.FindSpawn(near, out double3 map, out float heading))
        {
            // Nothing suitable close by, so use the first start point.
            if (!v.FindSpawn(firstPoint, out map, out heading)) { headline = $"No place found for {v.title}"; return; }
        }

        if (Current) Current.gameObject.SetActive(false);
        Current = v;
        origin.focus = v.transform;
        v.transform.position = origin.ToLocal(map);
        origin.CheckShift();
        v.Place(origin.ToLocal(map), heading);
        v.Repair();
        v.gameObject.SetActive(true);
        chase.SetTarget(v);
        Close();
    }

    void OnGUI()
    {
        if (!IsOpen || GameFlow.Covering) return;
        float scale = Screen.height / 900f;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        float w = Screen.width / scale;
        titleStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 36, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        button ??= new GUIStyle(GUI.skin.button) { fontSize = 22, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(24, 12, 8, 8), richText = true };
        label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter };

        GUI.color = new Color(0, 0, 0, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, w, 900), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(0, 60, w, 60), headline, titleStyle);

        const float bw = 620f;
        float x = (w - bw) / 2f, y = 125f;
        for (int i = 0; i < vehicles.Length; i++, y += 80f)
            if (GUI.Button(new Rect(x, y, bw, 70), $"<b>{i + 1}   {vehicles[i].title}</b>\n<size=16>      {vehicles[i].description}</size>", button)) { Pick(i); return; }

        y += 10f;
        if (Current)
        {
            if (GUI.Button(new Rect(x, y, bw, 48), startHere ? "Start: near where I am now   (click or Tab to change)" : "Start: first start point   (click or Tab to change)", button)) startHere = !startHere;
            y += 58f;
        }
        if (canResume && GUI.Button(new Rect(x, y, bw, 48), "Keep going   (Esc)", button)) Close();
        if (GameFlow.Instance && GUI.Button(new Rect(x, canResume ? y + 58f : y, bw, 48), "Main menu", button)) GameFlow.Instance.ShowMenu();
        GUI.Label(new Rect(0, 865, w, 30), "Click, or press a number", label);
    }
}
