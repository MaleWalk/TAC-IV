using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEngine;

// The screen display: instruments of the current vehicle (VehicleGauges), the fight, warnings and a small map of the whole world.
// The big map, the statistics and the menus are drawn from here too, so everything goes to the screen together (see HudDraw).
[DefaultExecutionOrder(200)]
public class VehicleHud : MonoBehaviour
{
    const int MapPixels = 512;
    Texture2D map;
    static float2 corner;                        // part of the world on the map
    static float span = TerrainGen.MapSize;
    Texture2D edge;
    float fps = 60f, shownAt;
    Vehicle shown;

    bool letters;
    public bool Ready => map && letters;

    IEnumerator Start()
    {
        var s = CDLODTerrain.Instance.settings;
        corner = s.map == 1 ? new float2(38000f, 58000f) : 0f;
        span = s.map == 1 ? 408000f : TerrainGen.MapSize;
        var px = new Color32[MapPixels * MapPixels];
        var work = Task.Run(() => Parallel.For(0, MapPixels, z =>
        {
            for (int x = 0; x < MapPixels; x++)
            {
                double mx = corner.x + (x + 0.5) * span / MapPixels, mz = corner.y + (z + 0.5) * span / MapPixels;
                float h = TerrainGen.Height(mx, mz, s, 500f);
                float3 c = TerrainGen.Climate(mx, mz, s);
                float t = TerrainGen.Temperature(c.x, h, s.seaLevel);
                Color land = t < 0.06f ? Color.white
                    : t < 0.22f ? new Color(0.5f, 0.5f, 0.45f)
                    : c.y < 0.3f ? (t > 0.56f ? new Color(0.85f, 0.75f, 0.5f) : new Color(0.6f, 0.58f, 0.36f))
                    : Color.Lerp(new Color(0.5f, 0.56f, 0.3f), new Color(0.2f, 0.4f, 0.2f), c.y);
                px[z * MapPixels + x] = h <= s.seaLevel ? new Color(0.1f, 0.25f, 0.4f) : land;
            }
        }));
        while (!work.IsCompleted) yield return null;
        if (work.IsFaulted) { Debug.LogException(work.Exception); yield break; }
        for (int i = 0; i < Rivers.Count; i++)
        {
            RiverSeg r = Rivers.Get(i);
            if (r.halfA < 8f) continue;          // only the bigger rivers
            int x = Mathf.Clamp((int)((r.a.x - corner.x) / span * MapPixels), 0, MapPixels - 1), z = Mathf.Clamp((int)((r.a.y - corner.y) / span * MapPixels), 0, MapPixels - 1);
            px[z * MapPixels + x] = new Color(0.15f, 0.4f, 0.65f);
        }
        for (int i = 0; i < Towns.SegCount; i++)
        {
            RoadSeg r = Towns.GetSeg(i);
            if (r.IsReal) { if (r.Class == 0) Dot(px, r.a, 0, new Color(0.95f, 0.45f, 0.2f)); else if (r.Class == 2) Dot(px, r.a, 0, new Color(0.75f, 0.68f, 0.4f)); }
            else if (r.Kind == RoadSeg.Main) Dot(px, r.a, 0, new Color(0.35f, 0.33f, 0.30f));
        }
        for (int i = 0; i < Towns.TownCount; i++)
        {
            Town t = Towns.GetTown(i);
            Dot(px, t.pos, t.radius > 420f ? 1 : 0, new Color(0.95f, 0.85f, 0.3f));
        }
        if (TaiwanMap.Places != null)
            foreach (var t in TaiwanMap.Places)
                if (t.kind == "city") Dot(px, t.pos, 1, new Color(0.95f, 0.85f, 0.3f));
        map = new Texture2D(MapPixels, MapPixels, TextureFormat.RGBA32, false);
        map.SetPixels32(px);
        map.Apply();
        Edge();

        // All sizes of letters in use, so that none has to be made in the middle of the game
        float scale = Screen.height / HudParts.H;
        foreach (int size in new[] { 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 22, 36 }) HudDraw.Want(null, size * scale, false);
        foreach (int size in new[] { 11, 12, 13, 14, 15, 16, 17, 19, 22, 24, 25, 26, 30, 32, 36 }) HudDraw.Want(null, size * scale, true);
        for (float until = Time.realtimeSinceStartup + 10f; MapView.Instance && !MapView.Instance.Ready && Time.realtimeSinceStartup < until;) yield return null;
        yield return null;
        HudDraw.MakeLetters();
        letters = true;
    }

    static void Dot(Color32[] px, float2 p, int size, Color c)
    {
        int2 m = (int2)((p - corner) / span * MapPixels);
        for (int z = -size; z <= size; z++)
            for (int x = -size; x <= size; x++)
            {
                int2 q = math.clamp(m + new int2(x, z), 0, MapPixels - 1);
                px[q.y * MapPixels + q.x] = c;
            }
    }

    void OnDestroy() { if (map) Destroy(map); if (edge) Destroy(edge); }

    void Awake()
    {
        useGUILayout = false;
        if (!GetComponent<Stats>()) gameObject.AddComponent<Stats>();
    }

    void Update()
    {
        fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
        var now = VehicleSelect.Instance ? VehicleSelect.Instance.Current : null;
        if (now != shown) { shown = now; shownAt = Time.time; }
    }

    // "Key: what it does", one by one.
    static Vehicle listOf;
    static List<string> list;
    public static List<string> ControlsOf(Vehicle v)
    {
        if (v == listOf) return list;
        listOf = v;
        var gun = v.GetComponent<VehicleGun>();
        string s = v.Controls;
        if (!(v is Soldier))
        {
            if (gun) s += gun.straightAhead ? "    Left mouse: fire    G: reload" : "    Mouse: aim    Left mouse: fire    Right mouse: zoom in    G: reload";
            if (gun && gun.HasTwo) s += "    1: cannon    2: machine gun";
            if (!gun || gun.straightAhead) s += "    Right mouse: look";
            s += "    C: driver view    Scroll: distance    R: change vehicle";
        }
        s += "    M: map    N: weather";
        list = new List<string>();
        var known = new HashSet<string>();
        foreach (string part in s.Split(new[] { "    " }, StringSplitOptions.RemoveEmptyEntries))
        {
            string p = part.Trim(), key = p.Split(':')[0];
            if (known.Add(key)) list.Add(p);                 // the sports car says C and G itself
        }
        return list;
    }

    void OnGUI()
    {
        var select = VehicleSelect.Instance;
        if (Event.current.type != EventType.Repaint || !select || GameFlow.Covering) return;
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        HudParts.Begin();
        if (select.IsOpen) select.Draw();
        else if (map && select.Current)
        {
            Draw(select.Current);
            if (WeatherMenu.Instance) WeatherMenu.Instance.Draw();
            Stats.Draw();
            if (MapView.Instance) MapView.Instance.Draw();
        }
        HudDraw.Flush();
        DrawMs = Mathf.Lerp(DrawMs, (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000f / System.Diagnostics.Stopwatch.Frequency, 0.05f);
    }

    public static float DrawMs { get; private set; }       // time to draw all of this

    void Draw(Vehicle v)
    {
        float w = HudParts.W;
        const float h = HudParts.H;

        v.TryGetComponent(out VehicleGun gun);       // unlike GetComponent, this leaves no garbage if there is none
        Friends();
        if (!Stats.IsOpen && (v is Soldier || gun)) Sights.Draw(v, gun);
        if (v is Soldier me && me.SinceHurt < 0.8f) HudParts.Picture(new Rect(0, 0, w, h), Edge(), new Color(0.75f, 0f, 0f, 0.75f * (1f - me.SinceHurt / 0.8f)));
        VehicleGauges.Draw(v, gun);

        // Top left: the fight
        var battle = Battle.Instance;
        float x = 20f;
        if (battle && battle.on)
        {
            Chip(ref x, "Enemies", battle.Alive(2), HudParts.Bad);
            if (battle.Alive(1) > 0) Chip(ref x, "Friends", battle.Alive(1), HudParts.Blue);
            Chip(ref x, "Kills", battle.Kills, HudParts.Warn);
        }
        HudParts.Text(22f, battle && battle.on ? 68f : 32f, Words.Say().Num(fps).Add(" FPS"), 14, new Color(1f, 1f, 1f, 0.55f));

        // How to drive, for a moment after getting in
        float age = Time.time - shownAt;
        bool scoped = v is Soldier soldier && soldier.Scoped;
        if (age < 14f && !Stats.IsOpen && !scoped)
        {
            float a = Mathf.Clamp01((14f - age) / 2f), y = 118f;
            var list = ControlsOf(v);
            HudParts.Panel(new Rect(20f, 92f, 330f, list.Count * 21f + 22f), new Color(HudParts.Back.r, HudParts.Back.g, HudParts.Back.b, HudParts.Back.a * a));
            foreach (string s in list)
            {
                int cut = s.IndexOf(": ");
                HudParts.Text(34f, y - 4f, s.AsSpan(0, Mathf.Max(cut, 0)), 14, new Color(HudParts.Warn.r, HudParts.Warn.g, HudParts.Warn.b, a));
                HudParts.Text(336f, y - 4f, s.AsSpan(cut + 2), 14, new Color(1f, 1f, 1f, a), TextAnchor.MiddleRight);
                y += 21f;
            }
        }
        HudParts.Text(w / 2f, h - 14f, "Tab: statistics and controls", 13, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter);

        if (v.Notice != null)
        {
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.4f;
            float wide = v.Notice.Length * 15f + 60f;
            HudParts.Panel(new Rect(w / 2f - wide / 2f, 172f, wide, 50f), new Color(0.35f, 0.04f, 0.02f, 0.75f));
            HudParts.Text(w / 2f, 197f, v.Notice, 26, blink ? HudParts.Warn : HudParts.Ink, TextAnchor.MiddleCenter, true);
        }

        if (MapView.IsOpen || scoped) return;              // the bigger map takes its place
        // Map, north up
        const float size = 210f;
        double3 p = FloatingOrigin.Instance.ToMap(v.transform.position);
        var r = new Rect(w - size - 24f, 24f, size, size);
        HudParts.Panel(r.x - 5f, r.y - 5f, size + 10f, size + 34f);
        HudParts.Picture(r, map, new Color(1, 1, 1, 0.9f));
        var m = r.position + new Vector2(Mathf.Clamp01((float)((p.x - corner.x) / span)) * size, (1 - Mathf.Clamp01((float)((p.z - corner.y) / span))) * size);
        float turn = v.transform.eulerAngles.y;
        Vector2 tip = HudParts.Around(m, 9f, turn), back1 = HudParts.Around(m, 7f, turn + 145f), back2 = HudParts.Around(m, 7f, turn - 145f);
        HudParts.Disc(m, 11f, new Color(0f, 0f, 0f, 0.45f));
        HudParts.Line(tip, back1, 2f, HudParts.Bad); HudParts.Line(tip, back2, 2f, HudParts.Bad); HudParts.Line(back1, back2, 2f, HudParts.Bad);
        HudParts.Text(r.x + 4f, r.yMax + 14f, Words.Say().Clock(WorldWeather.Hour), 14, HudParts.Ink, TextAnchor.MiddleLeft, true);
        if (WorldWeather.Instance) HudParts.Text(r.xMax - 4f, r.yMax + 14f, WorldWeather.Instance.Title, 14, HudParts.Dim, TextAnchor.MiddleRight);
    }

    static void Chip(ref float x, string name, int value, Color c)
    {
        const float w = 122f;
        HudParts.Panel(x, 18f, w, 34f);
        HudParts.Fill(x, 25f, 3f, 20f, c);
        HudParts.Text(x + 12f, 35f, name, 14, HudParts.Dim);
        HudParts.Text(x + w - 12f, 35f, Words.Say().Num(value), 19, HudParts.Ink, TextAnchor.MiddleRight, true);
        x += w + 8f;
    }

    // Clear in the middle, full at the edge of the screen.
    Texture2D Edge()
    {
        if (edge) return edge;
        edge = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                edge.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(new Vector2(x - 31.5f, y - 31.5f).magnitude / 44f), 2.5f)));
        edge.Apply();
        return edge;
    }

    // Blue dots over friends, so you know who not to shoot.
    static void Friends()
    {
        var cam = Guns.Instance.cam;
        foreach (var s in Battle.Soldiers)
        {
            if (s.Dead || s.team != 1) continue;
            Vector3 p = cam.WorldToScreenPoint(s.transform.position + Vector3.up * 2.1f);
            if (p.z > 1f && p.z < 250f) HudParts.Fill(p.x / HudParts.Scale - 3, (Screen.height - p.y) / HudParts.Scale - 3, 6, 6, new Color(0.3f, 0.65f, 1f, 0.9f));
        }
    }
}
