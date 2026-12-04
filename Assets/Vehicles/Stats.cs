using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static HudParts;

// Counts what the player does, and shows it when Tab is pressed. Counting starts again when the game starts.
public class Stats : MonoBehaviour
{
    public class Count
    {
        public float time, distance, topSpeed, topHeight, topG, farthestKill, hurt;
        public int shots, hits, kills, bombs, lost;
        public float Accuracy => shots > 0 ? Mathf.Clamp01(hits / (float)shots) : 0f;
    }

    public static bool IsOpen { get; private set; }
    public static readonly Count Total = new Count();
    static readonly Dictionary<string, Count> each = new Dictionary<string, Count>();
    static Count total = Total;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Begin() { each.Clear(); IsOpen = false; Copy(new Count(), Total); }

    static void Copy(Count a, Count b)
    {
        b.time = a.time; b.distance = a.distance; b.topSpeed = a.topSpeed; b.topHeight = a.topHeight; b.topG = a.topG; b.farthestKill = a.farthestKill; b.hurt = a.hurt;
        b.shots = a.shots; b.hits = a.hits; b.kills = a.kills; b.bombs = a.bombs; b.lost = a.lost;
    }

    public static Count For(Vehicle v)
    {
        if (!each.TryGetValue(v.title, out var c)) each[v.title] = c = new Count();
        return c;
    }

    // ---- Called by the game. "who" can be anything; only the player's vehicle counts. ----

    static bool Mine(object who, out Count c)
    {
        c = who is Vehicle v && v ? For(v) : null;
        return c != null;
    }
    public static void Shot(object who, int n) { if (Mine(who, out var c)) { c.shots += n; total.shots += n; } }
    public static void Hit(object who) { if (Mine(who, out var c)) { c.hits++; total.hits++; } }
    public static void Bomb(object who) { if (Mine(who, out var c)) { c.bombs++; total.bombs++; } }
    public static void Lost(object who) { if (Mine(who, out var c)) { c.lost++; total.lost++; } }
    public static void Hurt(object who, float damage) { if (Mine(who, out var c)) { c.hurt += damage; total.hurt += damage; } }
    public static void Kill(object who, Vector3 where)
    {
        if (!Mine(who, out var c)) return;
        float far = Vector3.Distance(((Vehicle)who).transform.position, where);
        c.kills++; total.kills++;
        c.farthestKill = Mathf.Max(c.farthestKill, far); total.farthestKill = Mathf.Max(total.farthestKill, far);
    }

    // ---- Every frame ----

    static float fps = 60f, low = 60f, lowUntil, worst;

    void OnEnable() => IsOpen = false;

    void Update()
    {
        float real = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
        fps = Mathf.Lerp(fps, 1f / real, 1f - Mathf.Exp(-real * 4f));
        worst = Mathf.Max(worst, real);
        if (Time.unscaledTime > lowUntil) { low = 1f / Mathf.Max(worst, 1e-4f); worst = 0f; lowUntil = Time.unscaledTime + 5f; }

        var sel = VehicleSelect.Instance;
        if (GameFlow.Covering || !sel || sel.IsOpen || !sel.Current) { IsOpen = false; return; }
        var kb = Keyboard.current;
        if (kb != null && kb[Key.Tab].wasPressedThisFrame) IsOpen = !IsOpen;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        var v = sel.Current;
        Add(For(v), v, dt);
        Add(total, v, dt);
    }

    static void Add(Count c, Vehicle v, float dt)
    {
        c.time += dt;
        c.distance += v.Speed * dt;
        c.topSpeed = Mathf.Max(c.topSpeed, v.Speed);
        c.topHeight = Mathf.Max(c.topHeight, v.transform.position.y - CDLODTerrain.Instance.settings.seaLevel);
        if (v is SimpleAircraft j) c.topG = Mathf.Max(c.topG, j.GForce);
    }

    // ---- The page ----

    static string Clock(float s) => s >= 3600f ? $"{(int)s / 3600} h {(int)s / 60 % 60:00} min" : $"{(int)s / 60} min {(int)s % 60:00} s";
    static string Far(float m, bool sea) => sea ? $"{m * Vehicle.MetresToNm:0.0} NM" : m < 1000f ? $"{m:0} m" : $"{m / 1000f:0.0} km";
    static string Fast(float ms, bool sea) => sea ? $"{ms * Vehicle.MsToKnots:0} kt" : $"{ms * 3.6f:0} km/h";
    static string High(float m, bool air) => air ? $"{m * Vehicle.MetresToFeet:0} ft" : $"{m:0} m";

    public static void Draw()
    {
        if (!IsOpen) return;
        var v = VehicleSelect.Instance.Current;
        if (!v) return;
        float w = Mathf.Min(1120f, W - 40f), h = 752f, x = (W - w) / 2f, y = 88f;
        Panel(new Rect(x, y, w, h), new Color(0.03f, 0.05f, 0.08f, 0.93f));
        Fill(x + 24f, y + 62f, w - 48f, 1f, Faint);
        Text(x + 28f, y + 36f, "Statistics", 30, Ink, TextAnchor.MiddleLeft, true);
        Text(x + w - 28f, y + 36f, "Tab: close", 16, Dim, TextAnchor.MiddleRight);

        Count c = For(v);
        bool air = v is SimpleAircraft, sea = air || v is Ship;
        float left = x + 28f, half = w * 0.56f - 40f, t = y + 86f;
        Text(left + half * 0.70f, t, v.title, 16, Warn, TextAnchor.MiddleRight, true);
        Text(left + half, t, "All vehicles", 16, Blue, TextAnchor.MiddleRight, true);
        t += 12f;
        void Row(string name, string mine, string all)
        {
            t += 27f;
            Text(left, t, name, 16, Dim);
            Text(left + half * 0.70f, t, mine, 17, Ink, TextAnchor.MiddleRight, true);
            Text(left + half, t, all, 17, Ink, TextAnchor.MiddleRight);
        }
        void Head(string s) { t += 36f; Text(left, t, s, 14, Good, TextAnchor.MiddleLeft, true); Fill(left, t + 12f, half, 1f, Faint); }

        t -= 20f;
        Head("FIGHTING");
        Row("Enemies killed", c.kills.ToString(), Total.kills.ToString());
        Row("Shots fired", c.shots.ToString(), Total.shots.ToString());
        Row("Shots that hit an enemy", c.shots > 0 ? $"{c.hits}   ({c.Accuracy * 100f:0}%)" : "-", Total.shots > 0 ? $"{Total.hits}   ({Total.Accuracy * 100f:0}%)" : "-");
        Row("Longest kill", c.kills > 0 ? Far(c.farthestKill, false) : "-", Total.kills > 0 ? Far(Total.farthestKill, false) : "-");
        Row("Bombs dropped", air ? c.bombs.ToString() : "-", Total.bombs.ToString());
        Row("Damage taken", $"{c.hurt:0}", $"{Total.hurt:0}");
        Row(v is Soldier ? "Times killed" : "Times lost", c.lost.ToString(), Total.lost.ToString());
        Head("TRAVEL");
        Row("Time", Clock(c.time), Clock(Total.time));
        Row("Distance", Far(c.distance, sea), Far(Total.distance, false));
        Row("Top speed", Fast(c.topSpeed, sea), Fast(Total.topSpeed, false));
        Row("Average speed", Fast(c.distance / Mathf.Max(c.time, 1f), sea), Fast(Total.distance / Mathf.Max(Total.time, 1f), false));
        Row("Highest point above the sea", High(c.topHeight, air), High(Total.topHeight, false));
        if (air) Row("Most G", c.topG.ToString("0.0"), Total.topG.ToString("0.0"));

        // Right side
        left = x + w * 0.56f + 12f; half = w * 0.44f - 40f; t = y + 64f;
        void Line1(string name, string s, Color k) { t += 27f; Text(left, t, name, 16, Dim); Text(left + half, t, s, 17, k, TextAnchor.MiddleRight, true); }
        Head("THE FIGHT NOW");
        var battle = Battle.Instance;
        Line1("Enemies", battle && battle.on ? battle.Alive(2).ToString() : "-", Bad);
        Line1("Friends", battle && battle.on ? battle.Alive(1).ToString() : "-", Blue);
        var d = Destruction.Instance;
        Line1("Buildings damaged, by anyone", d ? d.Damaged.ToString() : "-", Ink);
        Line1("Buildings fallen, by anyone", d ? d.Fallen.ToString() : "-", Ink);
        Head("WORLD");
        var weather = WorldWeather.Instance;
        int minutes = Mathf.RoundToInt(WorldWeather.Hour * 60f) % 1440;
        Line1("Time of day", $"{minutes / 60:00}:{minutes % 60:00}", Ink);
        if (weather) Line1("Weather", weather.Title, Ink);
        Line1("You can see", sea ? $"{WorldWeather.FogDistance * Vehicle.MetresToNm:0.0} NM" : $"{WorldWeather.FogDistance / 1000f:0.0} km", Ink);
        Line1("Height above the sea", High(v.transform.position.y - CDLODTerrain.Instance.settings.seaLevel, air), Ink);
        Head("COMPUTER");
        Line1("Pictures per second (FPS)", $"{fps:0}", Ink);
        Line1("Slowest moment, last 5 s", $"{low:0} FPS", low < 30f ? Warn : Ink);
        Head("CONTROLS");
        t += 8f;
        var controls = VehicleHud.ControlsOf(v);
        float line = Mathf.Min(20f, (y + h - 16f - t) / controls.Count);
        foreach (string s in controls)
        {
            t += line;
            int cut = s.IndexOf(": ");
            Text(left, t, cut > 0 ? s.Substring(0, cut) : s, 14, Warn);
            if (cut > 0) Text(left + half, t, s.Substring(cut + 2), 14, Ink, TextAnchor.MiddleRight);
        }
    }
}
