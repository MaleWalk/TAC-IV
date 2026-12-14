using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace OceanKit
{
// White water left on the sea: the wake and the bow waves behind boats, and rings of foam where something hits the water.
// Every frame the marks are drawn from above into a map around the camera, which the ocean shader reads (r = foam,
// g = stirred-up water, which stays longer than the foam, b = how high the water is lifted by the bow waves and by the
// rings that run out from blasts). Ocean adds this by itself.
//
// Boats: anything with IWakeMaker in SeaFoam.Boats leaves a wake (see the Boat script).
// Splashes: call SeaFoam.Instance.Splash where something hits the water.
[DefaultExecutionOrder(106)]
public class SeaFoam : MonoBehaviour
{
    public static SeaFoam Instance { get; private set; }

    const int MapSize = 1024, Most = 12288, MostRings = 300, MostPoints = 600;
    const float WakeLife = 150f, Kelvin = 0.354f;          // tan 19.5°: how far bow waves move out to the side, per metre sailed
    public const float Lift = 3f;                          // metres for b = 1 in the map

    struct Piece { public Vector2 a, b; public float wa, wb, fa, fb, ra, rb, round, lift; }   // 48 bytes, as in SeaFoamMarks.shader
    struct Ring { public Vector3 at; public Vector2 drift; public float born, from, to, life, foam; }
    struct Point { public Vector3 stern, bow, side; public Vector2 drift; public float born, speed; }
    class Trail { public IWakeMaker ship; public float width; public readonly List<Point> points = new List<Point>(); }

    // Boats that leave a wake. Add yours when it is switched on, and remove it when it is switched off.
    public static readonly List<IWakeMaker> Boats = new List<IWakeMaker>();
    static bool Alive(IWakeMaker b) => b is Object o && o && b.isActiveAndEnabled;

    readonly List<Ring> rings = new List<Ring>();
    readonly List<Trail> trails = new List<Trail>();
    Piece[] pieces;
    int count;
    ComputeBuffer buffer;
    RenderTexture map;
    Material material;
    CommandBuffer commands;
    MaterialPropertyBlock props;
    Texture2D lace;
    bool clean;

    public int Marks => count;                             // pieces drawn this frame, for tests

    void Awake()
    {
        Instance = this;
        pieces = new Piece[Most];
        buffer = new ComputeBuffer(Most, 48);
        map = new RenderTexture(MapSize, MapSize, 0, GraphicsFormat.R8G8B8A8_UNorm) { name = "Ocean Kit foam marks", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        map.Create();
        material = new Material(Resources.Load<Shader>("OceanKitFoamMarks"));
        props = new MaterialPropertyBlock();
        props.SetBuffer("_Pieces", buffer);
        commands = new CommandBuffer { name = "Sea foam marks" };
        lace = Resources.Load<Texture2D>("OceanKitFoamLace");        // the lace sea foam is made of; every grey equally common
        Shader.SetGlobalTexture("_OKFoamMarks", map);
        Shader.SetGlobalTexture("_OKFoamLace", lace);
        Shader.SetGlobalVector("_OKFoamWindow", Vector4.zero);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        buffer?.Release();
        commands?.Release();
        if (map) map.Release();
        Destroy(material);
        Shader.SetGlobalVector("_OKFoamWindow", Vector4.zero);
    }

    // Moves all marks by d, for a floating origin. Ocean.Shift calls this.
    public void Shift(Vector3 d)
    {
        for (int i = 0; i < rings.Count; i++) { var r = rings[i]; r.at += d; rings[i] = r; }
        foreach (var t in trails)
            for (int i = 0; i < t.points.Count; i++) { var p = t.points[i]; p.stern += d; p.bow += d; t.points[i] = p; }
    }

    // Stirred-up water where something hit the water: it spreads from 'from' to 'to' metres across and fades over 'life' seconds.
    public void Splash(Vector3 at, float from, float to, float life, float foam = 1f)
    {
        if (rings.Count >= MostRings) rings.RemoveAt(0);
        rings.Add(new Ring { at = at, drift = Current(at), born = Time.time, from = from, to = to, life = life, foam = foam });
    }

    // How fast the water flows here (x, z). Still water in the kit; marks on a river would drift with its current.
    public static System.Func<Vector3, Vector2> Current = at => Vector2.zero;

    // Marks on a river float away downstream
    void Drift(float dt)
    {
        for (int i = 0; i < rings.Count; i++)
        {
            var r = rings[i];
            if (r.drift == Vector2.zero) continue;
            r.at += new Vector3(r.drift.x, 0f, r.drift.y) * dt;
            rings[i] = r;
        }
        foreach (var t in trails)
            for (int i = 0; i < t.points.Count; i++)
            {
                var p = t.points[i];
                if (p.drift == Vector2.zero) continue;
                var d = new Vector3(p.drift.x, 0f, p.drift.y) * dt;
                p.stern += d; p.bow += d;
                t.points[i] = p;
            }
    }

    void LateUpdate()
    {
        float now = Time.time;
        count = 0;
        Drift(Time.deltaTime);
        for (int i = Boats.Count - 1; i >= 0; i--)
            if (Alive(Boats[i])) Follow(Boats[i], now);
            else if (!(Boats[i] is Object o && o)) Boats.RemoveAt(i);
        for (int i = trails.Count - 1; i >= 0; i--)
            if (!Draw(trails[i], now)) trails.RemoveAt(i);
        for (int i = rings.Count - 1; i >= 0; i--)
        {
            var r = rings[i];
            float age = now - r.born;
            if (age > r.life) { rings.RemoveAt(i); continue; }
            if (count >= Most) continue;
            float radius = r.to - (r.to - r.from) * Mathf.Exp(-age / 3f);
            float foam = r.foam * Mathf.Exp(-age / (r.life * 0.3f)) * Mathf.Clamp01(age * 3f + 0.2f);
            float rough = Mathf.Clamp01(1.3f * Mathf.Exp(-age / (r.life * 0.5f))) * Mathf.Clamp01(r.foam * 1.5f);
            // A ring wave runs out from the blast, faster than the foam spreads, and flattens as it grows
            float reach = Mathf.Max(radius, r.from + age * Mathf.Sqrt(r.to) * 1.6f);
            float wave = Mathf.Min(r.to * 0.04f, 1.4f) * Mathf.Clamp01(r.foam) * Mathf.Sqrt(r.to / reach) * Mathf.Exp(-age / 20f) / Lift * Mathf.Clamp01(age * 4f);
            pieces[count++] = new Piece { a = new Vector2(r.at.x, r.at.z), wa = radius, fa = foam, ra = rough, round = 1f };
            wave = Mathf.Min(wave, 0.5f) * Mathf.Clamp01(r.to / 6f);
            if (wave > 0.004f && count < Most) pieces[count++] = new Piece { a = new Vector2(r.at.x, r.at.z), wa = reach, round = 2f, lift = wave };
        }
        Render();
    }

    // A new point of the wake every few metres a ship sails.
    void Follow(IWakeMaker s, float now)
    {
        Trail t = null;
        foreach (var x in trails) if (x.ship == s) { t = x; break; }
        if (t == null) { t = new Trail { ship = s }; trails.Add(t); }
        t.width = s.Width;
        float speed = Mathf.Abs(s.SpeedNow);
        if (speed < 0.8f || s.Aground) return;
        var p = Here(s, now, speed);
        int n = t.points.Count;
        if (n > 0)
        {
            var last = t.points[n - 1];
            float gap = Mathf.Clamp(s.Width * 0.4f, 2f, 8f);
            if ((last.stern - p.stern).sqrMagnitude < gap * gap && now - last.born < 1.5f) return;
        }
        if (n >= MostPoints) t.points.RemoveAt(0);
        t.points.Add(p);
    }

    static Point Here(IWakeMaker s, float now, float speed)
    {
        var tr = s.transform;
        Vector3 ahead = tr.forward;
        ahead.y = 0f;
        ahead.Normalize();
        Vector3 at = tr.position;
        return new Point { stern = at - ahead * (s.Length * 0.46f), bow = at + ahead * (s.Length * 0.45f), side = new Vector3(ahead.z, 0f, -ahead.x), drift = Current(at), born = now, speed = speed };
    }

    // The pieces of one ship's wake. False when nothing is left of it.
    bool Draw(Trail t, float now)
    {
        var pts = t.points;
        int old = 0;
        while (old < pts.Count && now - pts[old].born > WakeLife) old++;
        if (old > 0) pts.RemoveRange(0, old);
        bool there = Alive(t.ship);
        bool moving = there && Mathf.Abs(t.ship.SpeedNow) > 0.8f && !t.ship.Aground;
        if (pts.Count == 0) return there;
        var prev = pts[0];
        int n = pts.Count + (moving ? 1 : 0);                  // the newest end follows the ship, so the wake starts at the hull
        for (int i = 1; i < n; i++)
        {
            var p = i < pts.Count ? pts[i] : Here(t.ship, now, Mathf.Abs(t.ship.SpeedNow));
            if ((p.stern - prev.stern).sqrMagnitude < 3600f) Segment(t.width, prev, p, now);      // not across a jump
            prev = p;
        }
        return true;
    }

    void Segment(float width, in Point p, in Point q, float now)
    {
        if (count + 3 > Most) return;
        float a0 = now - p.born, a1 = now - q.born, k0 = Mathf.Clamp01(p.speed / 7f), k1 = Mathf.Clamp01(q.speed / 7f);
        // Churned water behind the stern: white at first, slowly spreading, the rough water stays for minutes
        pieces[count++] = new Piece
        {
            a = Flat(p.stern), b = Flat(q.stern), wa = Behind(width, a0), wb = Behind(width, a1),
            fa = k0 * 0.85f * Mathf.Exp(-a0 / 25f), fb = k1 * 0.85f * Mathf.Exp(-a1 / 25f),
            ra = k0 * 0.6f * Mathf.Exp(-a0 / 30f), rb = k1 * 0.6f * Mathf.Exp(-a1 / 30f)
        };
        // Bow waves on both sides, moving out at 19.5°
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 u = p.bow + p.side * (side * (width * 0.5f + Kelvin * p.speed * a0));
            Vector3 v = q.bow + q.side * (side * (width * 0.5f + Kelvin * q.speed * a1));
            pieces[count++] = new Piece
            {
                a = Flat(u), b = Flat(v), wa = 1.5f + width * 0.12f + a0 * 0.25f, wb = 1.5f + width * 0.12f + a1 * 0.25f,
                fa = k0 * 0.55f * Mathf.Exp(-a0 / 4f), fb = k1 * 0.55f * Mathf.Exp(-a1 / 4f),
                ra = k0 * 0.35f * Mathf.Exp(-a0 / 10f), rb = k1 * 0.35f * Mathf.Exp(-a1 / 10f),
                lift = BowWave(width, p.speed, a0)    // the same height along this piece; the newer end is close enough
            };
        }
    }

    // How high the bow wave is, as a share of Lift: bigger for wide, fast ships, lower as it spreads out
    static float BowWave(float width, float speed, float age) =>
        Mathf.Min(0.16f * width * Mathf.Clamp01(speed / 9f) * Mathf.Clamp01(speed / 9f), 2.2f) * Mathf.Exp(-age / 14f) / Lift;

    static float Behind(float width, float age) => width * Mathf.Min(0.4f + age * 0.03f, 2.2f);
    static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);

    // Draws the marks into the map. Bigger squares when the camera is high up.
    void Render()
    {
        if (count == 0)
        {
            if (!clean)
            {
                commands.Clear();
                commands.SetRenderTarget(map);
                commands.ClearRenderTarget(false, true, Color.clear);
                Graphics.ExecuteCommandBuffer(commands);
                clean = true;
            }
            Shader.SetGlobalVector("_OKFoamWindow", Vector4.zero);
            return;
        }
        var cam = Ocean.Instance ? Ocean.Instance.cam : Camera.main;
        if (!cam) return;
        Vector3 c = cam.transform.position;
        float high = c.y - (Ocean.Instance ? Ocean.Instance.seaLevel : 0f);
        float size = high < 600f ? 2048f : high < 2000f ? 4096f : 8192f, texel = size / MapSize;
        var window = new Vector4(Mathf.Floor((c.x - size * 0.5f) / texel) * texel, Mathf.Floor((c.z - size * 0.5f) / texel) * texel, size, 1f / size);
        Shader.SetGlobalVector("_OKFoamWindow", window);
        buffer.SetData(pieces, 0, 0, count);
        commands.Clear();
        commands.SetRenderTarget(map);
        commands.ClearRenderTarget(false, true, Color.clear);
        commands.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 6, count, props);
        Graphics.ExecuteCommandBuffer(commands);
        clean = false;
    }
}
}
