using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// The map in the top right corner. M opens and closes it; you keep driving while it is open, and it follows you.
// + and - zoom. With a free mouse: scroll to zoom, drag to look around, and "Follow me" to come back.
[DefaultExecutionOrder(-20)]
public class MapView : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public static MapView Instance { get; private set; }

    public const float Wide = 400f;              // size on a screen 900 high
    const double Closest = 0.5, Widest = 1400;
    MapTiles tiles;
    double2 centre;                              // map metres in the middle of the panel
    double mpp = 5, goal = 5;                    // metres per screen pixel, now and wanted
    bool dragging, following = true;
    Vehicle last;
    Texture2D arrow;

    struct Label { public string top, bottom; public double2 pos; public int rank; public double until; public float wide; }
    readonly List<Label> labels = new List<Label>();
    readonly List<Rect> taken = new List<Rect>();

    static bool Playing => !GameFlow.Covering && VehicleSelect.Instance && !VehicleSelect.Instance.IsOpen && VehicleSelect.Instance.Current;
    static float Ui => Screen.height / 900f;

    // Where the panel and the map in it are, in screen pixels from the top left
    static Rect Panel => new Rect(Screen.width - (Wide + 20f) * Ui, 20f * Ui, Wide * Ui, (Wide + 56f) * Ui);
    static Rect Area { get { Rect p = Panel; return new Rect(p.x, p.y + 28f * Ui, p.width, Wide * Ui); } }
    static Rect FollowButton { get { Rect a = Area; return new Rect(a.x + 8f * Ui, a.y + 8f * Ui, 104f * Ui, 30f * Ui); } }

    static Vector2 Pointer { get { Vector2 p = Mouse.current.position.ReadValue(); return new Vector2(p.x, Screen.height - p.y); } }
    // True if the mouse is free and on the map, so clicks and scrolling belong to it.
    public static bool HasMouse => IsOpen && Mouse.current != null && Cursor.lockState != CursorLockMode.Locked && (Instance.dragging || Panel.Contains(Pointer));

    void Awake() { Instance = this; IsOpen = false; }
    public bool Ready { get; private set; }

    // Everything that takes a moment, so that opening the map does not.
    System.Collections.IEnumerator Start()
    {
        arrow = MakeArrow();
        MakeLabels();
        yield return null;
        tiles = new MapTiles();
        tiles.Get(0, true);
        var seen = new HashSet<char>();
        var letters = new System.Text.StringBuilder();
        foreach (var l in labels) foreach (char c in l.top + l.bottom) if (c > 126 && seen.Add(c)) letters.Append(c);
        string all = letters.ToString();
        yield return null;
        if (all.Length > 0)
        {
            foreach (int size in new[] { 12, 14 }) HudDraw.Want(all, size * Ui, false);
            foreach (int size in new[] { 13, 16 }) HudDraw.Want(all, size * Ui, true);
        }
        Ready = true;
        while (!IsOpen && tiles.Waiting > 0) { tiles.Tick(0); yield return null; }
    }
    void OnDisable() => IsOpen = false;
    void OnDestroy() { tiles?.Dispose(); tiles = null; if (arrow) Destroy(arrow); }

    // For tests and buttons.
    public void Show(double2 at, double metresPerPixel) { centre = at; mpp = goal = metresPerPixel; following = false; }
    public bool Drawn => tiles != null && tiles.Waiting == 0;
    public bool Following => following;
    public double Scale => mpp;
    public double2 Centre => centre;

    static double3 Me => FloatingOrigin.Instance.ToMap(VehicleSelect.Instance.Current.transform.position);

    public void Open()
    {
        if (IsOpen || !Playing) return;
        IsOpen = true;
        if (tiles == null) { IsOpen = false; return; }
        dragging = false;
        following = true;
        centre = Me.xz;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        dragging = false;
        tiles?.Trim(20);
    }

    void MakeLabels()
    {
        if (CDLODTerrain.Instance.settings.map != 1 || TaiwanMap.Places == null) return;
        foreach (var p in TaiwanMap.Places)
        {
            bool town = p.kind == "town";
            string en = string.IsNullOrEmpty(p.english) ? p.name : p.english;
            labels.Add(new Label { top = en, bottom = en == p.name ? "" : p.name, pos = p.pos, rank = (p.english == "Taipei" ? 30000000 : p.kind == "city" ? 20000000 : town ? 0 : 10000000) + p.people, until = town ? 110 : 1e9 });
        }
        foreach (var c in GameFlow.Cities)
            if (c.name == "Sun Moon Lake" || c.name == "Hehuan Mountain" || c.name == "Kenting")
                labels.Add(new Label { top = c.name, bottom = "", pos = new double2(c.x, c.z), rank = 1000000, until = 400 });
        labels.Sort((a, b) => b.rank.CompareTo(a.rank));
    }

    static Texture2D MakeArrow()
    {
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Distance inside a dart that points up
                float px = Mathf.Abs(x - 31.5f), py = y - 4f;
                float side = (56f - py - px * 2.6f) / 2.79f, back = py - 14f + px * 0.55f, d = Mathf.Min(side, back);
                Color c = d > 5f ? new Color(0.90f, 0.10f, 0.12f) : Color.white;
                c.a = Mathf.Clamp01(d);
                t.SetPixel(x, y, c);
            }
        t.Apply();
        return t;
    }

    // --- Moving ---

    static Vector2 ToScreen(double2 p, double2 centre, double mpp, Vector2 mid) => new Vector2((float)((p.x - centre.x) / mpp + mid.x), (float)(mid.y - (p.y - centre.y) / mpp));
    Vector2 ToPanel(double2 p) => ToScreen(p, centre, mpp, new Vector2(Area.width, Area.height) * 0.5f);      // pixels from the map's own corner
    double2 ToMap(Vector2 panel) => centre + new double2(panel.x - Area.width * 0.5, Area.height * 0.5 - panel.y) * mpp;

    void Update()
    {
        if (!Playing) { dragging = false; return; }
        var v = VehicleSelect.Instance.Current;
        if (v != last)
        {
            // A fitting scale for each kind of vehicle
            last = v;
            mpp = goal = (v is SimpleAircraft ? 60 : v is Ship ? 15 : v is Soldier ? 1.5 : 4) / Ui;
            following = true;
        }
        var kb = Keyboard.current;
        if (kb != null && kb[Key.M].wasPressedThisFrame) { if (IsOpen) Close(); else Open(); }
        if (!IsOpen) return;

        var mouse = Mouse.current;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        double2 anchor = centre;                 // this spot stays still while zooming
        if (HasMouse)
        {
            Vector2 on = Pointer - Area.position;
            if (!following) anchor = ToMap(on);
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f) goal *= scroll > 0f ? 1 / 1.35 : 1.35;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (!following && FollowButton.Contains(Pointer)) following = true;
                else if (Area.Contains(Pointer)) dragging = true;
            }
        }
        if (dragging)
        {
            if (!mouse.leftButton.isPressed) dragging = false;
            Vector2 d = mouse.delta.ReadValue();
            if (d != Vector2.zero) { following = false; centre -= new double2(d.x, d.y) * mpp; }
        }
        if (kb != null)
        {
            if (kb[Key.Equals].wasPressedThisFrame || kb[Key.NumpadPlus].wasPressedThisFrame) goal /= 1.6;
            if (kb[Key.Minus].wasPressedThisFrame || kb[Key.NumpadMinus].wasPressedThisFrame) goal *= 1.6;
        }
        goal = math.clamp(goal, Closest / Ui, Widest / Ui);
        double before = mpp;
        mpp = math.exp(math.lerp(math.log(mpp), math.log(goal), 1.0 - math.exp(-dt * 14.0)));
        if (math.abs(mpp / goal - 1) < 0.002) mpp = goal;
        if (following) centre = Me.xz;
        else centre = math.clamp(anchor + (centre - anchor) * (mpp / before), 0, TerrainGen.MapSize);
        tiles.Tick(centre);
    }

    // --- Drawing ---

    public void Draw()
    {
        if (!IsOpen || !Playing) return;
        float ui = Ui;
        Rect panel = Panel, area = Area;
        if (following) centre = Me.xz;           // where you are now, not a frame ago
        Fill(new Rect(panel.x - 2, panel.y - 2, panel.width + 4, panel.height + 4), new Color(0, 0, 0, 0.75f));
        Fill(area, new Color(0.12f, 0.20f, 0.28f));
        HudDraw.Flush();
        GUI.matrix = Matrix4x4.identity;
        GUI.BeginGroup(area);
        DrawTiles();
        GUI.EndGroup();
        HudDraw.Clip(area);
        DrawLabels(ui, area.position);
        DrawFriends(ui, area.position);
        HudDraw.Unclip();
        DrawMe(ui, area);
        DrawText(ui, panel, area);
    }

    void DrawTiles()
    {
        Rect area = Area;
        int level = math.clamp((int)math.round(math.log2(TerrainGen.MapSize / MapTiles.Pixels / mpp)), 0, MapTiles.Deepest), n = 1 << level;
        double size = MapTiles.Size(level);
        double2 a = ToMap(new Vector2(0, area.height)), b = ToMap(new Vector2(area.width, 0));
        int2 lo = math.max((int2)math.floor(a / size), 0), hi = math.min((int2)math.floor(b / size), n - 1);
        tiles.Get(0, true);                      // always there to fall back on
        for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                Vector2 p = ToPanel(new double2(x, z + 1) * size), q = ToPanel(new double2(x + 1, z) * size);
                var r = Rect.MinMaxRect(Mathf.Round(p.x), Mathf.Round(p.y), Mathf.Round(q.x), Mathf.Round(q.y));
                // Not ready: show part of a bigger picture until it is
                for (int up = 0; up <= level; up++)
                {
                    var t = tiles.Get(new int3(level - up, x >> up, z >> up), up == 0);
                    if (!t) continue;
                    float s = 1f / (1 << up);
                    GUI.DrawTextureWithTexCoords(r, t, new Rect((x & ((1 << up) - 1)) * s, (z & ((1 << up) - 1)) * s, s, s), false);
                    break;
                }
            }
    }

    void DrawLabels(float ui, Vector2 corner)
    {
        Rect area = Area;
        taken.Clear();
        for (int i = 0; i < labels.Count; i++)
        {
            var l = labels[i];
            if (mpp * ui > l.until) continue;
            Vector2 s = ToPanel(l.pos);
            if (s.x < -80 * ui || s.y < -50 * ui || s.x > area.width + 80 * ui || s.y > area.height + 10 * ui) continue;
            bool big = l.rank >= 20000000;
            float size1 = (big ? 16 : 13) * ui, size2 = (big ? 14 : 12) * ui, high1 = size1 * 1.2f, high2 = l.bottom.Length > 0 ? size2 * 1.2f : 0f;
            if (l.wide == 0f)
            {
                l.wide = Mathf.Max(HudDraw.Width(l.top, size1, true), HudDraw.Width(l.bottom, size2, false)) / ui;
                labels[i] = l;
            }
            float w = l.wide * ui + 8 * ui, h = high1 + high2;
            var r = new Rect(s.x - w / 2, s.y - 5 * ui, w, h + 12 * ui);
            bool free = true;
            foreach (var t in taken) if (t.Overlaps(r)) { free = false; break; }
            if (!free) continue;
            taken.Add(r);
            s += corner;
            float dot = (big ? 8 : 6) * ui, y = s.y + 5 * ui;
            Fill(new Rect(s.x - dot / 2 - 1, s.y - dot / 2 - 1, dot + 2, dot + 2), Color.white);
            Fill(new Rect(s.x - dot / 2, s.y - dot / 2, dot, dot), new Color(0.15f, 0.15f, 0.18f));
            float edge = Mathf.Max(1f, 1.3f * ui);
            var ink = new Color(0.10f, 0.10f, 0.14f);
            HudDraw.Text(s.x, y + high1 * 0.5f, l.top, size1, ink, 1, 1, true, 0f, edge);
            if (high2 > 0) HudDraw.Text(s.x, y + high1 + high2 * 0.5f - 2 * ui, l.bottom, size2, ink, 1, 1, false, 0f, edge);
        }
    }

    void DrawFriends(float ui, Vector2 corner)
    {
        if (mpp * ui >= 8) return;               // too close together to see
        foreach (var s in Battle.Soldiers)
        {
            if (!s || s.Dead || s.team != 1) continue;
            Vector2 q = ToPanel(FloatingOrigin.Instance.ToMap(s.transform.position).xz) + corner;
            float d = 6 * ui;
            Fill(new Rect(q.x - d / 2 - 1, q.y - d / 2 - 1, d + 2, d + 2), Color.white);
            Fill(new Rect(q.x - d / 2, q.y - d / 2, d, d), new Color(0.15f, 0.45f, 0.95f));
        }
    }

    void DrawMe(float ui, Rect area)
    {
        Vector2 m = ToPanel(Me.xz) + area.position, at = m;
        float keep = 18 * ui;
        at.x = Mathf.Clamp(at.x, area.x + keep, area.xMax - keep);
        at.y = Mathf.Clamp(at.y, area.y + keep, area.yMax - keep);
        // Off the map: points the way to you
        float turn = at == m ? VehicleSelect.Instance.Current.transform.eulerAngles.y : Mathf.Atan2(m.x - at.x, at.y - m.y) * Mathf.Rad2Deg, size = 34 * ui;
        HudDraw.Flush();
        GUI.matrix = Matrix4x4.TRS(at, Quaternion.Euler(0, 0, turn), Vector3.one);
        GUI.color = at == m ? Color.white : new Color(1, 1, 1, 0.65f);
        GUI.DrawTexture(new Rect(-size / 2, -size / 2, size, size), arrow);
        GUI.color = Color.white;
        GUI.matrix = Matrix4x4.identity;
    }

    void DrawText(float ui, Rect panel, Rect area)
    {
        var v = VehicleSelect.Instance.Current;
        bool sea = v is SimpleAircraft || v is Ship;                             // nautical miles
        HudDraw.Text(panel.x + 10 * ui, panel.y + 14 * ui, "Map        M: close     +  -: zoom", 15 * ui, Color.white, 0, 1, false, 0f);
        if (CDLODTerrain.Instance.settings.map == 1)
            HudDraw.Text(panel.x + 10 * ui, area.yMax + 14 * ui, "© OpenStreetMap contributors, Copernicus DEM, ESA WorldCover", 11 * ui, new Color(0.8f, 0.8f, 0.8f), 0, 1, false, 0f);
        if (!following)
        {
            Rect b = FollowButton;
            bool over = HasMouse && b.Contains(Pointer);
            Fill(b, over ? new Color(0.25f, 0.45f, 0.7f, 0.95f) : new Color(0, 0, 0, 0.75f));
            HudDraw.Text(b.center.x, b.center.y, "Follow me", 15 * ui, Color.white, 1, 1, false, 0f);
        }

        // A round length, up to 100 px long
        double unit = sea ? 1852.0 : 1000.0, want = 100 * ui * mpp / unit, ten = math.pow(10, math.floor(math.log10(want))), nice = ten * (want / ten >= 5 ? 5 : want / ten >= 2 ? 2 : 1);
        float wide = (float)(nice * unit / mpp), x = area.xMax - wide - 16 * ui, y = area.yMax - 34 * ui;
        Fill(new Rect(x - 8 * ui, y, wide + 16 * ui, 28 * ui), new Color(0, 0, 0, 0.6f));
        HudDraw.Text(x, y + 9 * ui, sea ? Words.Say().Num(nice, 3, 1, false, true).Add(" NM") : nice < 1 ? Words.Say().Num(nice * 1000).Add(" m") : Words.Say().Num(nice).Add(" km"), 11 * ui, Color.white, 0, 1, false, 0f);
        Fill(new Rect(x, y + 20 * ui, wide, 2 * ui), Color.white);
    }

    static void Fill(Rect r, Color c) => HudDraw.Box(r.xMin, r.yMin, r.xMax, r.yMax, c);
}
