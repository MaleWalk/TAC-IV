using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace OceanKit
{
// White water left on the sea: the wake, the bow waves and the foam along the hull of boats, and rings of foam where
// something hits the water. Every frame the marks are drawn from above into two maps, which the ocean shader reads
// (r = foam, g = stirred-up water, which stays longer than the foam, b = how high the water is lifted by the bow waves
// and by the rings that run out from blasts). Ocean adds this by itself.
//   _OKFoamMarks      2 to 8 km around the camera, 2 to 8 m a texel
//   _OKFoamMarksNear  512 m where the camera looks, 25 cm a texel: sharp wakes with small eddies close by
//
// Boats: anything with IWakeMaker in SeaFoam.Boats leaves a wake (see the Boat script).
// Splashes: call SeaFoam.Instance.Splash where something hits the water.
[DefaultExecutionOrder(106)]
public class SeaFoam : MonoBehaviour
{
    public static SeaFoam Instance { get; private set; }

    const int MapSize = 1024, NearSize = 2048, Most = 12288, MostRings = 300, MostPoints = 600;
    const float NearMetres = 512f, NearUntil = 1500f;      // the near map is used while the camera is lower than this
    const float WakeLife = 150f, Kelvin = 0.354f;          // tan 19.5°: how far bow waves move out to the side, per metre sailed
    public const float Lift = 3f;                          // metres for b = 1 in the map

    // 64 bytes, as in OceanKitFoamMarks.shader. da, db: metres along the ship's path, so streaks stay in place on the water.
    // churn: how broken up the white water is (0 smooth, 1 churned)
    struct Piece { public Vector2 a, b; public float wa, wb, fa, fb, ra, rb, round, lift, da, db, churn, pad; }
    struct Ring { public Vector3 at; public Vector2 drift; public float born, from, to, life, foam; }
    struct Point { public Vector3 stern, bow, side; public Vector2 drift; public float born, speed, dist; }
    class Trail { public IWakeMaker ship; public float width, length; public readonly List<Point> points = new List<Point>(); }

    // Boats that leave a wake. Add yours when it is switched on, and remove it when it is switched off.
    public static readonly List<IWakeMaker> Boats = new List<IWakeMaker>();
    static bool Alive(IWakeMaker b) => b is Object o && o && b.isActiveAndEnabled;

    static readonly int MarkTarget = Shader.PropertyToID("_OKMarkTarget"), MarkTexel = Shader.PropertyToID("_OKMarkTexel");

    readonly List<Ring> rings = new List<Ring>();
    readonly List<Trail> trails = new List<Trail>();
    Piece[] pieces;
    int count;
    ComputeBuffer buffer;
    RenderTexture map, near;
    Material material;
    CommandBuffer commands;
    MaterialPropertyBlock props;
    Texture2D lace;
    bool clean, nearClean;

    public int Marks => count;                             // pieces drawn this frame, for tests

    void Awake()
    {
        Instance = this;
        pieces = new Piece[Most];
        buffer = new ComputeBuffer(Most, 64);
        map = Target("Ocean Kit foam marks", MapSize);
        near = Target("Ocean Kit foam marks, near", NearSize);
        material = new Material(Resources.Load<Shader>("OceanKitFoamMarks"));
        props = new MaterialPropertyBlock();
        props.SetBuffer("_Pieces", buffer);
        commands = new CommandBuffer { name = "Sea foam marks" };
        lace = Resources.Load<Texture2D>("OceanKitFoamLace");        // the lace sea foam is made of; every grey equally common
        Shader.SetGlobalTexture("_OKFoamMarks", map);
        Shader.SetGlobalTexture("_OKFoamMarksNear", near);
        Shader.SetGlobalTexture("_OKFoamLace", lace);
        Shader.SetGlobalVector("_OKFoamWindow", Vector4.zero);
        Shader.SetGlobalVector("_OKFoamWindowNear", Vector4.zero);
    }

    static RenderTexture Target(string name, int size)
    {
        var t = new RenderTexture(size, size, 0, GraphicsFormat.R8G8B8A8_UNorm) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        t.Create();
        return t;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        buffer?.Release();
        commands?.Release();
        if (map) map.Release();
        if (near) near.Release();
        Destroy(material);
        Shader.SetGlobalVector("_OKFoamWindow", Vector4.zero);
        Shader.SetGlobalVector("_OKFoamWindowNear", Vector4.zero);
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
        t.length = s.Length;
        float speed = Mathf.Abs(s.SpeedNow);
        if (speed < 0.8f || s.Aground) return;
        var p = Here(s, now, speed);
        int n = t.points.Count;
        if (n > 0)
        {
            var last = t.points[n - 1];
            float gap = Mathf.Clamp(s.Width * 0.4f, 2f, 8f), moved = (last.stern - p.stern).magnitude;
            if (moved < gap && now - last.born < 1.5f) return;
            p.dist = last.dist + Mathf.Min(moved, 60f);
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

    // The pieces of one ship's wake, and the foam along its hull. False when nothing is left of it.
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
            Point p;
            if (i < pts.Count) p = pts[i];
            else
            {
                p = Here(t.ship, now, Mathf.Abs(t.ship.SpeedNow));
                p.dist = prev.dist + Mathf.Min((p.stern - prev.stern).magnitude, 60f);
            }
            if ((p.stern - prev.stern).sqrMagnitude < 3600f) Segment(t.width, prev, p, now);      // not across a jump
            prev = p;
        }
        if (moving && n > pts.Count) Hull(t, prev);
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
            fa = k0 * Mathf.Exp(-a0 / 25f), fb = k1 * Mathf.Exp(-a1 / 25f),
            ra = k0 * 0.6f * Mathf.Exp(-a0 / 30f), rb = k1 * 0.6f * Mathf.Exp(-a1 / 30f),
            da = p.dist, db = q.dist, churn = 1f
        };
        // Bow waves on both sides, moving out at 19.5°. Their tops break into white water at first.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 u = p.bow + p.side * (side * (width * 0.5f + Kelvin * p.speed * a0));
            Vector3 v = q.bow + q.side * (side * (width * 0.5f + Kelvin * q.speed * a1));
            pieces[count++] = new Piece
            {
                a = Flat(u), b = Flat(v), wa = 1.5f + width * 0.12f + a0 * 0.25f, wb = 1.5f + width * 0.12f + a1 * 0.25f,
                fa = k0 * 0.8f * Mathf.Exp(-a0 / 6f), fb = k1 * 0.8f * Mathf.Exp(-a1 / 6f),
                ra = k0 * 0.4f * Mathf.Exp(-a0 / 12f), rb = k1 * 0.4f * Mathf.Exp(-a1 / 12f),
                lift = BowWave(width, p.speed, a0),   // the same height along this piece; the newer end is close enough
                da = p.dist, db = q.dist, churn = 0.6f
            };
        }
    }

    // Stations along the hull, from the bow (0.5) to the stern (-0.5); how white the water is beside them, and how stirred
    // (the last one is just behind the stern, where the band runs into the wake)
    static readonly float[] Station = { 0.48f, 0.40f, 0.30f, 0.15f, 0f, -0.15f, -0.32f, -0.47f, -0.56f };
    static readonly float[] HullFoam = { 1f, 0.95f, 0.8f, 0.55f, 0.42f, 0.45f, 0.62f, 0.8f, 0.5f };
    static readonly float[] HullStir = { 0.6f, 0.55f, 0.5f, 0.42f, 0.4f, 0.4f, 0.45f, 0.55f, 0.5f };

    // White water pushed aside by the hull: a band along each side, thickest at the bow and the stern, and a cushion
    // of foam at the stem. Drawn where the ship is now; the streaks in it stay in place on the water as the hull passes.
    void Hull(Trail t, in Point here)
    {
        if (count + 2 * (Station.Length - 1) + 1 > Most) return;
        float w = t.width, len = t.length, k = Mathf.Clamp01(here.speed / 7f);
        if (k <= 0.05f) return;
        Vector3 ahead = Vector3.Cross(here.side, Vector3.up), middle = (here.stern + here.bow) * 0.5f;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 last = default;
            float lastWidth = 0f, lastFoam = 0f, lastStir = 0f, lastDist = 0f;
            for (int i = 0; i < Station.Length; i++)
            {
                float s = Station[i], band = w * Mathf.Lerp(0.10f, 0.28f, 0.5f - s) * (0.55f + 0.45f * k) + 0.4f;
                float offset = (s < -0.5f ? 0.3f * w : HullHalf(s) * w) + band * 0.55f;    // the inner edge of the band is just under the hull
                Vector2 c = Flat(middle + ahead * (s * len) + here.side * (side * offset));
                float foam = HullFoam[i] * k, stir = HullStir[i] * k, dist = here.dist + (s + 0.46f) * len;     // here.dist is at the stern
                if (i > 0)
                    pieces[count++] = new Piece { a = last, b = c, wa = lastWidth, wb = band, fa = lastFoam, fb = foam, ra = lastStir, rb = stir, da = lastDist, db = dist, churn = 1f };
                last = c; lastWidth = band; lastFoam = foam; lastStir = stir; lastDist = dist;
            }
        }
        Vector3 stem = middle + ahead * (Station[0] * len);
        pieces[count++] = new Piece { a = Flat(stem), wa = w * 0.16f + 0.6f, fa = k, ra = 0.6f * k, round = 3f };
    }

    // Half the width of the hull at s (-0.5 stern, 0.5 bow), as a share of the width: a fine bow, a slightly narrower stern
    static float HullHalf(float s) => s > 0.2f ? 0.5f * Mathf.Sqrt(Mathf.Clamp01((0.5f - s) / 0.3f)) : s < -0.3f ? 0.5f - (-0.3f - s) * 0.4f : 0.5f;

    // How high the bow wave is, as a share of Lift: bigger for wide, fast ships, lower as it spreads out
    static float BowWave(float width, float speed, float age) =>
        Mathf.Min(0.16f * width * Mathf.Clamp01(speed / 9f) * Mathf.Clamp01(speed / 9f), 2.2f) * Mathf.Exp(-age / 14f) / Lift;

    static float Behind(float width, float age) => width * Mathf.Min(0.7f + age * 0.03f, 2.2f);
    static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);

    // Draws the marks into the maps. Bigger squares for the far map when the camera is high up.
    void Render()
    {
        if (count == 0)
        {
            if (!clean)
            {
                commands.Clear();
                commands.SetRenderTarget(map);
                commands.ClearRenderTarget(false, true, Color.clear);
                commands.SetRenderTarget(near);
                commands.ClearRenderTarget(false, true, Color.clear);
                Graphics.ExecuteCommandBuffer(commands);
                clean = nearClean = true;
            }
            Shader.SetGlobalVector("_OKFoamWindow", Vector4.zero);
            Shader.SetGlobalVector("_OKFoamWindowNear", Vector4.zero);
            return;
        }
        var cam = Ocean.Instance ? Ocean.Instance.cam : Camera.main;
        if (!cam) return;
        Vector3 c = cam.transform.position;
        float high = c.y - (Ocean.Instance ? Ocean.Instance.seaLevel : 0f);
        float size = high < 600f ? 2048f : high < 2000f ? 4096f : 8192f, texel = size / MapSize;
        var window = new Vector4(Mathf.Floor((c.x - size * 0.5f) / texel) * texel, Mathf.Floor((c.z - size * 0.5f) / texel) * texel, size, 1f / size);
        buffer.SetData(pieces, 0, 0, count);
        commands.Clear();
        DrawInto(map, window, texel);
        // The near map lies mostly in front of the camera, where the water is seen close up. Its corner moves in whole
        // texels, so the marks do not shimmer when the camera moves.
        Vector4 nearWindow = Vector4.zero;
        if (high < NearUntil)
        {
            float nt = NearMetres / NearSize;
            Vector3 f = cam.transform.forward;
            Vector2 middle = new Vector2(c.x + f.x * NearMetres * 0.3f, c.z + f.z * NearMetres * 0.3f);
            nearWindow = new Vector4(Mathf.Floor((middle.x - NearMetres * 0.5f) / nt) * nt, Mathf.Floor((middle.y - NearMetres * 0.5f) / nt) * nt, NearMetres, 1f / NearMetres);
            DrawInto(near, nearWindow, nt);
            nearClean = false;
        }
        else if (!nearClean)
        {
            commands.SetRenderTarget(near);
            commands.ClearRenderTarget(false, true, Color.clear);
            nearClean = true;
        }
        Graphics.ExecuteCommandBuffer(commands);
        Shader.SetGlobalVector("_OKFoamWindow", window);
        Shader.SetGlobalVector("_OKFoamWindowNear", nearWindow);
        clean = false;
    }

    void DrawInto(RenderTexture target, Vector4 window, float texel)
    {
        commands.SetGlobalVector(MarkTarget, window);
        commands.SetGlobalFloat(MarkTexel, texel);
        commands.SetRenderTarget(target);
        commands.ClearRenderTarget(false, true, Color.clear);
        commands.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 6, count, props);
    }
}
}
