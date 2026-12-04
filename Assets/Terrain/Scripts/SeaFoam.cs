using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

// White water left on the sea and on rivers: the wake and the bow waves behind ships, and rings of foam where bombs and
// shells hit the water. Every frame the marks are drawn from above into a map around the camera, which the water shaders
// read (_FoamMarks: r = foam, g = stirred-up water, which stays longer than the foam).
[DefaultExecutionOrder(106)]
public class SeaFoam : MonoBehaviour
{
    public static SeaFoam Instance { get; private set; }

    const int MapSize = 1024, Most = 12288, MostRings = 300, MostPoints = 600;
    const float WakeLife = 150f, Kelvin = 0.354f;          // tan 19.5°: how far bow waves move out to the side, per metre sailed

    struct Piece { public Vector2 a, b; public float wa, wb, fa, fb, ra, rb, round, pad; }    // 48 bytes, as in SeaFoamMarks.shader
    struct Ring { public Vector3 at; public float born, from, to, life, foam; }
    struct Point { public Vector3 stern, bow, side; public float born, speed; }
    class Trail { public Ship ship; public float width; public readonly List<Point> points = new List<Point>(); }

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
        map = new RenderTexture(MapSize, MapSize, 0, GraphicsFormat.R8G8_UNorm) { name = "Sea foam marks", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        map.Create();
        material = new Material(Resources.Load<Shader>("SeaFoamMarks"));
        props = new MaterialPropertyBlock();
        props.SetBuffer("_Pieces", buffer);
        commands = new CommandBuffer { name = "Sea foam marks" };
        lace = SurfaceTextures.Foam(512);
        Shader.SetGlobalTexture("_FoamMarks", map);
        Shader.SetGlobalTexture("_FoamLace", lace);
        Shader.SetGlobalVector("_FoamWindow", Vector4.zero);
        FloatingOrigin.Shifted += Shift;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        FloatingOrigin.Shifted -= Shift;
        buffer?.Release();
        commands?.Release();
        if (map) map.Release();
        Destroy(material);
        Destroy(lace);
        Shader.SetGlobalVector("_FoamWindow", Vector4.zero);
    }

    void Shift(Vector3 d)
    {
        for (int i = 0; i < rings.Count; i++) { var r = rings[i]; r.at += d; rings[i] = r; }
        foreach (var t in trails)
            for (int i = 0; i < t.points.Count; i++) { var p = t.points[i]; p.stern += d; p.bow += d; t.points[i] = p; }
    }

    // Stirred-up water where something hit the water: it spreads from 'from' to 'to' metres across and fades over 'life' seconds.
    public void Splash(Vector3 at, float from, float to, float life, float foam = 1f)
    {
        if (rings.Count >= MostRings) rings.RemoveAt(0);
        rings.Add(new Ring { at = at, born = Time.time, from = from, to = to, life = life, foam = foam });
    }

    void LateUpdate()
    {
        float now = Time.time;
        count = 0;
        var sel = VehicleSelect.Instance;
        if (sel)
            foreach (var v in sel.vehicles)
                if (v is Ship s && s.isActiveAndEnabled) Follow(s, now);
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
            pieces[count++] = new Piece { a = new Vector2(r.at.x, r.at.z), wa = radius, fa = foam, ra = rough, round = 1f };
        }
        Render();
    }

    // A new point of the wake every few metres a ship sails.
    void Follow(Ship s, float now)
    {
        Trail t = null;
        foreach (var x in trails) if (x.ship == s) { t = x; break; }
        if (t == null) { t = new Trail { ship = s }; trails.Add(t); }
        t.width = s.width;
        float speed = Mathf.Abs(s.SpeedNow);
        if (speed < 0.8f || s.Aground) return;
        var p = Here(s, now, speed);
        int n = t.points.Count;
        if (n > 0)
        {
            var last = t.points[n - 1];
            float gap = Mathf.Clamp(s.width * 0.4f, 2f, 8f);
            if ((last.stern - p.stern).sqrMagnitude < gap * gap && now - last.born < 1.5f) return;
        }
        if (n >= MostPoints) t.points.RemoveAt(0);
        t.points.Add(p);
    }

    static Point Here(Ship s, float now, float speed)
    {
        var tr = s.transform;
        Vector3 ahead = tr.forward;
        ahead.y = 0f;
        ahead.Normalize();
        Vector3 at = tr.position;
        return new Point { stern = at - ahead * (s.length * 0.46f), bow = at + ahead * (s.length * 0.45f), side = new Vector3(ahead.z, 0f, -ahead.x), born = now, speed = speed };
    }

    // The pieces of one ship's wake. False when nothing is left of it.
    bool Draw(Trail t, float now)
    {
        var pts = t.points;
        int old = 0;
        while (old < pts.Count && now - pts[old].born > WakeLife) old++;
        if (old > 0) pts.RemoveRange(0, old);
        bool there = t.ship && t.ship.isActiveAndEnabled;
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
                ra = k0 * 0.35f * Mathf.Exp(-a0 / 10f), rb = k1 * 0.35f * Mathf.Exp(-a1 / 10f)
            };
        }
    }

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
            Shader.SetGlobalVector("_FoamWindow", Vector4.zero);
            return;
        }
        var cam = Ocean.Instance ? Ocean.Instance.cam : Camera.main;
        if (!cam) return;
        Vector3 c = cam.transform.position;
        float high = c.y - (CDLODTerrain.Instance ? CDLODTerrain.Instance.settings.seaLevel : 0f);
        float size = high < 600f ? 2048f : high < 2000f ? 4096f : 8192f, texel = size / MapSize;
        var window = new Vector4(Mathf.Floor((c.x - size * 0.5f) / texel) * texel, Mathf.Floor((c.z - size * 0.5f) / texel) * texel, size, 1f / size);
        Shader.SetGlobalVector("_FoamWindow", window);
        buffer.SetData(pieces, 0, 0, count);
        commands.Clear();
        commands.SetRenderTarget(map);
        commands.ClearRenderTarget(false, true, Color.clear);
        commands.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 6, count, props);
        Graphics.ExecuteCommandBuffer(commands);
        clean = false;
    }
}
