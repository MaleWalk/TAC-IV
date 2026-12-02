using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// Menu for choosing a vehicle. Opens on start, when you press R, and after a crash.
[DefaultExecutionOrder(-50)]
public class VehicleSelect : MonoBehaviour
{
    public Vehicle[] vehicles;
    public ChaseCamera chase;
    public Material iconMaterial;

    public static VehicleSelect Instance { get; private set; }
    public Vehicle Current { get; private set; }
    public bool IsOpen { get; private set; }

    bool startHere;                 // false = first start point
    bool canResume;
    string headline;
    double3 firstPoint;
    GUIStyle titleStyle, button, label, cardTitle, cardText;
    RenderTexture[] icons;

    void Awake()
    {
        Instance = this;
        foreach (var v in vehicles) v.gameObject.SetActive(false);
    }

    void Start()
    {
        MakeIcons();
        var t = CDLODTerrain.Instance;
        firstPoint = new double3(t.startPosition.x, 0, t.startPosition.y);
        if (!GameFlow.Instance) Open("Choose your vehicle");
    }

    // Another first start point, for the next vehicle.
    public void StartAt(float x, float z) { firstPoint = new double3(x, 0, z); startHere = false; }

    void OnDestroy()
    {
        Time.timeScale = 1f;
        if (icons != null) foreach (var t in icons) if (t) { t.Release(); Destroy(t); }
    }

    // A side view of each vehicle. Made again if the graphics card lost them.
    void MakeIcons()
    {
        if (!iconMaterial) return;
        icons ??= new RenderTexture[vehicles.Length];
        for (int i = 0; i < icons.Length; i++)
        {
            if (icons[i] && icons[i].IsCreated()) continue;
            if (icons[i]) Destroy(icons[i]);
            icons[i] = VehicleIcons.Make(vehicles[i], iconMaterial);
        }
    }

    public void Open(string why, bool resumable = false)
    {
        headline = why;
        if (icons != null) MakeIcons();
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
        button ??= new GUIStyle(GUI.skin.button) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
        label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter };

        GUI.color = new Color(0, 0, 0, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, w, 900), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(0, 48, w, 60), headline, titleStyle);

        cardTitle ??= new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
        cardText ??= new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
        const float gap = 18f;
        int across = w > 1150f ? 4 : w > 820f ? 3 : 2, rows = (vehicles.Length + across - 1) / across;
        float cw = Mathf.Min(310f, (w - 60f - gap * (across - 1)) / across), ch = Mathf.Min(264f, (640f - gap * (rows - 1)) / rows);
        float top = 128f;
        for (int i = 0; i < vehicles.Length; i++)
        {
            int row = i / across, inRow = Mathf.Min(across, vehicles.Length - row * across);
            float left = (w - inRow * cw - (inRow - 1) * gap) / 2f + (i % across) * (cw + gap);
            var r = new Rect(left, top + row * (ch + gap), cw, ch);
            bool over = r.Contains(Event.current.mousePosition), now = vehicles[i] == Current;
            GUI.color = over ? new Color(0.20f, 0.29f, 0.38f, 0.96f) : new Color(0.10f, 0.13f, 0.16f, 0.92f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            // Lighter band behind the picture, with a line under it
            GUI.color = new Color(0.55f, 0.65f, 0.75f, over ? 0.30f : 0.20f);
            float pic = ch - 106f;
            GUI.DrawTexture(new Rect(r.x, r.y, cw, pic + 16f), Texture2D.whiteTexture);
            GUI.color = over ? new Color(1f, 0.8f, 0.3f) : now ? new Color(0.45f, 0.75f, 1f) : new Color(1, 1, 1, 0.18f);
            GUI.DrawTexture(new Rect(r.x, r.y + pic + 16f, cw, over || now ? 3f : 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (icons != null && icons[i]) GUI.DrawTexture(new Rect(r.x + 12f, r.y + 8f, cw - 24f, pic), icons[i], ScaleMode.ScaleToFit, true);
            GUI.Label(new Rect(r.x + 14f, r.y + pic + 22f, cw - 28f, 32f), $"{i + 1}   {vehicles[i].title}", cardTitle);
            GUI.Label(new Rect(r.x + 14f, r.y + pic + 54f, cw - 28f, 48f), vehicles[i].description, cardText);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { Pick(i); return; }
        }

        int buttons = (Current ? 1 : 0) + (canResume ? 1 : 0) + (GameFlow.Instance ? 1 : 0);
        if (buttons > 0)
        {
            const float startWide = 400f, wide = 210f;
            float total = buttons * wide + (Current ? startWide - wide : 0f) + (buttons - 1) * gap, x = (w - total) / 2f, y = Mathf.Min(top + rows * (ch + gap) + 14f, 800f);
            if (Current)
            {
                if (GUI.Button(new Rect(x, y, startWide, 46), startHere ? "Start: near where I am now   (Tab)" : "Start: first start point   (Tab)", button)) startHere = !startHere;
                x += startWide + gap;
            }
            if (canResume)
            {
                if (GUI.Button(new Rect(x, y, wide, 46), "Keep going   (Esc)", button)) { Close(); return; }
                x += wide + gap;
            }
            if (GameFlow.Instance && GUI.Button(new Rect(x, y, wide, 46), "Main menu", button)) GameFlow.Instance.ShowMenu();
        }
        GUI.Label(new Rect(0, 865, w, 30), "Click a picture, or press its number", label);
    }
}
