using System.Collections;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEngine;

// Numbers for the current vehicle and a small map of the whole world.
[DefaultExecutionOrder(200)]
public class VehicleHud : MonoBehaviour
{
    const int MapPixels = 512;
    Texture2D map;
    GUIStyle text, big;
    float fps = 60f;

    public bool Ready => map;

    IEnumerator Start()
    {
        var s = CDLODTerrain.Instance.settings;
        var px = new Color32[MapPixels * MapPixels];
        var work = Task.Run(() => Parallel.For(0, MapPixels, z =>
        {
            for (int x = 0; x < MapPixels; x++)
            {
                double mx = (x + 0.5) * TerrainGen.MapSize / MapPixels, mz = (z + 0.5) * TerrainGen.MapSize / MapPixels;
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
            int x = Mathf.Clamp((int)(r.a.x / TerrainGen.MapSize * MapPixels), 0, MapPixels - 1), z = Mathf.Clamp((int)(r.a.y / TerrainGen.MapSize * MapPixels), 0, MapPixels - 1);
            px[z * MapPixels + x] = new Color(0.15f, 0.4f, 0.65f);
        }
        for (int i = 0; i < Towns.SegCount; i++)
        {
            RoadSeg r = Towns.GetSeg(i);
            if (r.Kind == RoadSeg.Main) Dot(px, r.a, 0, new Color(0.35f, 0.33f, 0.30f));
        }
        for (int i = 0; i < Towns.TownCount; i++)
        {
            Town t = Towns.GetTown(i);
            Dot(px, t.pos, t.radius > 420f ? 1 : 0, new Color(0.95f, 0.85f, 0.3f));
        }
        map = new Texture2D(MapPixels, MapPixels, TextureFormat.RGBA32, false);
        map.SetPixels32(px);
        map.Apply();
    }

    static void Dot(Color32[] px, float2 p, int size, Color c)
    {
        int2 m = (int2)(p / TerrainGen.MapSize * MapPixels);
        for (int z = -size; z <= size; z++)
            for (int x = -size; x <= size; x++)
            {
                int2 q = math.clamp(m + new int2(x, z), 0, MapPixels - 1);
                px[q.y * MapPixels + q.x] = c;
            }
    }

    void OnDestroy() { if (map) Destroy(map); }

    void Update() => fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);

    void OnGUI()
    {
        var select = VehicleSelect.Instance;
        if (!map || !select || !select.Current || select.IsOpen || GameFlow.Covering) return;
        var v = select.Current;
        float scale = Screen.height / 900f;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        float w = Screen.width / scale, h = 900f;
        text ??= new GUIStyle(GUI.skin.label) { fontSize = 17 };
        big ??= new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter };

        var gun = v.GetComponent<VehicleGun>();
        string arms = gun ? $"\n{gun.Trigger.weapon.name}  {(gun.Trigger.Reloading ? "reloading..." : $"{gun.Trigger.rounds} / {gun.Trigger.weapon.magazine}")}" : "";
        var battle = Battle.Instance;
        string fight = battle && battle.on ? $"\nEnemies  {battle.Alive(2)}      Friends  {battle.Alive(1)}      Kills  {battle.Kills}" : "";
        Label(new Rect(20, 20, 560, 420), text, $"{v.HudText}{arms}\n{(v is Soldier ? "Health" : "Damage left")}  {Mathf.CeilToInt(v.Health / v.maxHealth * 100f)}%{fight}\n{Weather(v)}\nFPS  {fps:0}");
        Label(new Rect(20, h - 60, w - 40, 50), text, v is Soldier ? $"{v.Controls}    N: weather" : $"{v.Controls}    {(gun ? "Left mouse: fire    " : "")}{(gun && gun.HasTwo ? "1: cannon    2: machine gun    " : "")}R: change vehicle    C: driver view    N: weather    {(gun && !gun.straightAhead ? "Mouse: aim    Right mouse: zoom in" : "Right mouse: look")}    Scroll: distance");
        if (v is Soldier || gun) Crosshair(v, gun, w, h, scale);
        Friends(scale);
        if (v is Soldier me && me.SinceHurt < 0.6f)
        {
            GUI.color = new Color(0.7f, 0f, 0f, 0.35f * (1f - me.SinceHurt / 0.6f));
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        if (v.Notice != null) Label(new Rect(w / 2 - 350, 180, 700, 60), big, v.Notice);

        // Map, north up
        const float size = 240f;
        double3 p = FloatingOrigin.Instance.ToMap(v.transform.position);
        var r = new Rect(w - size - 20, 20, size, size);
        GUI.color = new Color(1, 1, 1, 0.85f);
        GUI.DrawTexture(r, map);
        var m = r.position + new Vector2((float)(p.x / TerrainGen.MapSize) * size, (float)(1 - p.z / TerrainGen.MapSize) * size);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = old * Matrix4x4.TRS(m, Quaternion.Euler(0, 0, v.transform.eulerAngles.y), Vector3.one);
        GUI.color = Color.red;
        GUI.DrawTexture(new Rect(-2, -9, 4, 14), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(-6, -2, 12, 3), Texture2D.whiteTexture);
        GUI.matrix = old;
        GUI.color = Color.white;
        Label(new Rect(w - size - 20, size + 24, size, 30), text, v.MapLabel);
    }

    static void Crosshair(Vehicle v, VehicleGun gun, float w, float h, float scale)
    {
        Vector2 at = new Vector2(w, h) * 0.5f;
        var cam = Guns.Instance.cam;
        if (gun && gun.straightAhead)
        {
            Vector3 p = cam.WorldToScreenPoint(v.transform.position + v.transform.forward * 900f);
            if (p.z < 0f) return;
            at = new Vector2(p.x, Screen.height - p.y) / scale;
        }
        bool blocked = gun && gun.turret && !gun.turret.CanReach;
        GUI.color = blocked ? new Color(1f, 0.3f, 0.2f) : new Color(1f, 1f, 1f, 0.8f);
        GUI.DrawTexture(new Rect(at.x - 14, at.y - 1, 9, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(at.x + 5, at.y - 1, 9, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(at.x - 1, at.y - 14, 2, 9), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(at.x - 1, at.y + 5, 2, 9), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // Circle: where the gun will hit now. Green = turned to your aim, red = it cannot turn that far.
        if (!gun || gun.straightAhead || !gun.turret) return;
        Vector3 hit = cam.WorldToScreenPoint(gun.HitPoint);
        if (hit.z <= 0f) return;
        if (!ring) ring = Ring();
        GUI.color = !gun.turret.CanReach ? new Color(1f, 0.3f, 0.2f) : gun.turret.OnTarget ? new Color(0.35f, 1f, 0.4f) : new Color(1f, 0.85f, 0.25f);
        GUI.DrawTexture(new Rect(hit.x / scale - 15, (Screen.height - hit.y) / scale - 15, 30, 30), ring);
        GUI.color = Color.white;
    }

    static Texture2D ring;
    static Texture2D Ring()
    {
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(3f - Mathf.Abs(new Vector2(x - 31.5f, y - 31.5f).magnitude - 27f))));
        t.Apply();
        return t;
    }

    // Blue dots over friends, so you know who not to shoot.
    static void Friends(float scale)
    {
        var cam = Guns.Instance.cam;
        GUI.color = new Color(0.3f, 0.65f, 1f, 0.9f);
        foreach (var s in Battle.Soldiers)
        {
            if (s.Dead || s.team != 1) continue;
            Vector3 p = cam.WorldToScreenPoint(s.transform.position + Vector3.up * 2.1f);
            if (p.z > 1f && p.z < 250f) GUI.DrawTexture(new Rect(p.x / scale - 3, (Screen.height - p.y) / scale - 3, 6, 6), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
    }

    // Aircraft and ships measure sight in nautical miles, cars in kilometres.
    static string Weather(Vehicle v)
    {
        var w = WorldWeather.Instance;
        if (!w) return "";
        float d = WorldWeather.FogDistance;
        return $"Weather  {w.Title}      Visibility  " + (v is Car || v is Soldier ? $"{d / 1000f:0.0} km" : $"{d * Vehicle.MetresToNm:0.0} NM");
    }

    static void Label(Rect r, GUIStyle style, string s)
    {
        GUI.color = new Color(0, 0, 0, 0.8f);
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, style);
        GUI.color = Color.white;
        GUI.Label(r, s, style);
    }
}
