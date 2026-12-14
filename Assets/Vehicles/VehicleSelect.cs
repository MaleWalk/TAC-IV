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
    RenderTexture[] icons;

    void Awake()
    {
        Instance = this;
        foreach (var v in vehicles) v.gameObject.SetActive(false);
        // What the world needs to know about the player, and who gets hurt when a building falls
        WorldHooks.Player = () => Current ? Current.transform : null;
        WorldHooks.PlayerVelocity = () => Current ? Current.Velocity : Vector3.zero;
        WorldHooks.Crushed = (hurt, middle, by) =>
        {
            foreach (var s in Battle.Soldiers)
            {
                if (!s || s.Dead) continue;
                float h = hurt(s.Chest);
                if (h > 0f) s.Hurt(h, 0, by, (s.Chest - middle).normalized);
            }
            if (Current && !IsOpen) { float h = hurt(Current.AimAt); if (h > 0f) Current.Hurt(h, 0); }
        };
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
        if (Instance == this) { WorldHooks.Player = null; WorldHooks.PlayerVelocity = null; WorldHooks.Crushed = null; }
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
        if (!resumable && Current && !IsOpen && !why.StartsWith("Choose")) Stats.Lost(Current);      // crashed, sunk or killed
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

    // Called by VehicleHud.
    public void Draw()
    {
        float w = HudParts.W;
        HudParts.Fill(0, 0, w, HudParts.H, new Color(0, 0, 0, 0.6f));
        HudParts.Text(w / 2f, 78f, headline, 36, Color.white, TextAnchor.MiddleCenter, true);

        const float gap = 18f;
        int across = w > 1150f ? 4 : w > 820f ? 3 : 2, rows = (vehicles.Length + across - 1) / across;
        float cw = Mathf.Min(310f, (w - 60f - gap * (across - 1)) / across), ch = Mathf.Min(264f, (640f - gap * (rows - 1)) / rows);
        float top = 128f, pic = ch - 106f;
        Vector2 mouse = HudParts.Pointer;
        int picked = -1;
        for (int i = 0; i < vehicles.Length; i++)
        {
            Rect r = Card(i, across, w, cw, ch, gap, top);
            bool over = r.Contains(mouse), now = vehicles[i] == Current;
            HudParts.Fill(r, over ? new Color(0.20f, 0.29f, 0.38f, 0.96f) : new Color(0.10f, 0.13f, 0.16f, 0.92f));
            // Lighter band behind the picture, with a line under it
            HudParts.Fill(r.x, r.y, cw, pic + 16f, new Color(0.55f, 0.65f, 0.75f, over ? 0.30f : 0.20f));
            HudParts.Fill(r.x, r.y + pic + 16f, cw, over || now ? 3f : 1f, over ? new Color(1f, 0.8f, 0.3f) : now ? new Color(0.45f, 0.75f, 1f) : new Color(1, 1, 1, 0.18f));
            HudParts.Text(r.x + 14f, r.y + pic + 38f, Words.Say().Num(i + 1).Add("   ").Add(vehicles[i].title), 22, Color.white, TextAnchor.MiddleLeft, true);
            HudParts.Lines(r.x + 14f, r.y + pic + 56f, cw - 28f, vehicles[i].description, 15, HudParts.Ink, 19f);
            if (HudParts.Clicked(r)) picked = i;
        }
        for (int i = 0; icons != null && i < vehicles.Length; i++)
        {
            Rect r = Card(i, across, w, cw, ch, gap, top), box = new Rect(r.x + 12f, r.y + 8f, cw - 24f, pic);
            float wide = Mathf.Min(box.width, box.height * VehicleIcons.Width / VehicleIcons.Height), high = wide * VehicleIcons.Height / VehicleIcons.Width;
            HudParts.Picture(new Rect(box.center.x - wide / 2f, box.center.y - high / 2f, wide, high), icons[i], Color.white);
        }
        if (picked >= 0) { Pick(picked); return; }

        int buttons = (Current ? 1 : 0) + (canResume ? 1 : 0) + (GameFlow.Instance ? 1 : 0);
        if (buttons > 0)
        {
            const float startWide = 400f, wide = 210f;
            float total = buttons * wide + (Current ? startWide - wide : 0f) + (buttons - 1) * gap, x = (w - total) / 2f, y = Mathf.Min(top + rows * (ch + gap) + 14f, 800f);
            if (Current)
            {
                if (HudParts.Button(new Rect(x, y, startWide, 46), startHere ? "Start: near where I am now   (Tab)" : "Start: first start point   (Tab)", 20)) startHere = !startHere;
                x += startWide + gap;
            }
            if (canResume)
            {
                if (HudParts.Button(new Rect(x, y, wide, 46), "Keep going   (Esc)", 20)) { Close(); return; }
                x += wide + gap;
            }
            if (GameFlow.Instance && HudParts.Button(new Rect(x, y, wide, 46), "Main menu", 20)) GameFlow.Instance.ShowMenu();
        }
        HudParts.Text(w / 2f, 880f, "Click a picture, or press its number", 18, Color.white, TextAnchor.MiddleCenter);
    }

    Rect Card(int i, int across, float w, float cw, float ch, float gap, float top)
    {
        int row = i / across, inRow = Mathf.Min(across, vehicles.Length - row * across);
        float left = (w - inRow * cw - (inRow - 1) * gap) / 2f + (i % across) * (cw + gap);
        return new Rect(left, top + row * (ch + gap), cw, ch);
    }
}
