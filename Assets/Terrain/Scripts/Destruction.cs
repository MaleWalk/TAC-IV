using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// Buildings that can be damaged and brought down. A building that has been hit leaves the normal list (the shaders skip
// everything in a small table) and is drawn here instead, with holes cut out of it. Lasts until the game is closed.
[DefaultExecutionOrder(98)]
public class Destruction : MonoBehaviour
{
    public static Destruction Instance { get; private set; }

    const int MaxBuildings = 1500, MaxMarks = 32, MaxItems = 8192, Slots = 8192, MaxPits = 512, MaxBits = 400;
    const float Storey = 3.2f, SeeFloors = 700f;

    struct Extra { public uint first, count; public float sink, cut; public float2 lean; public float hurt, up; }      // same layout as in Structures.shader

    // Buildings that stand in each other, like the steps of a tower, share one health and fall together.
    public class Group
    {
        public float health, most, fallAt = -1f, fallTime, height, ground;
        public Vector2 lean;
        public bool Falling => fallAt >= 0f && !down;
        public bool down;
        public readonly List<Wreck> parts = new List<Wreck>();
        public Wreck main;
        public float Hurt => 1f - Mathf.Clamp01(health / most);
    }

    public class Wreck
    {
        public int building, slot;
        public Building was;                          // before any damage
        public Group group;
        public readonly List<Vector4> marks = new List<Vector4>();      // holes: place inside the building, and size
        public float stump;                           // height of the broken walls that stay
        public bool gone;                             // nothing left: it stood on top of another part
    }

    struct Pit { public double2 at; public float y; public float2 axis; public uint seed; }
    struct Bit { public Vector3 p, v; public float size, roll, spin, until, yaw; public bool resting; }
    struct Smoke { public double3 at; public float until, next, size; }

    readonly Dictionary<int, Wreck> wrecks = new Dictionary<int, Wreck>();
    readonly List<Group> groups = new List<Group>();
    readonly List<Pit> pits = new List<Pit>();
    readonly List<Bit> bits = new List<Bit>();
    readonly List<Smoke> smokes = new List<Smoke>();
    readonly List<int> found = new List<int>();
    readonly uint[] keys = new uint[Slots];
    readonly Vector4[] marks = new Vector4[MaxBuildings * MaxMarks];
    int nextPit, shift = -1;
    bool dirty = true;
    double3 builtFrom;

    static readonly StructureMeshes.Shape[] Shapes = { StructureMeshes.Shape.Gable, StructureMeshes.Shape.Flat, StructureMeshes.Shape.Spire, StructureMeshes.Shape.Box, StructureMeshes.Shape.Rubble, StructureMeshes.Shape.Block };
    readonly List<CityItem>[] items = new List<CityItem>[6];
    readonly List<Extra>[] extras = new List<Extra>[6];
    readonly ComputeBuffer[] meshBuffers = new ComputeBuffer[6], itemBuffers = new ComputeBuffer[6], extraBuffers = new ComputeBuffer[6];
    readonly int[] vertices = new int[6];
    readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[6];
    ComputeBuffer keyBuffer, markBuffer;
    Material material;

    public ComputeBuffer Keys => keyBuffer;
    public int Damaged => wrecks.Count;
    public int Fallen { get; private set; }
    public int ItemsDrawn { get; private set; }

    public void SetUp(Material structures)
    {
        Instance = this;
        material = new Material(structures);
        material.EnableKeyword("_DAMAGED");
        keyBuffer = new ComputeBuffer(Slots, 4);
        keyBuffer.SetData(keys);
        markBuffer = new ComputeBuffer(marks.Length, 16);
        Shader.SetGlobalBuffer("_BrokenKeys", keyBuffer);
        for (int i = 0; i < Shapes.Length; i++)
        {
            var mesh = StructureMeshes.Build(Shapes[i]);
            vertices[i] = mesh.Length;
            meshBuffers[i] = new ComputeBuffer(mesh.Length, 48);
            meshBuffers[i].SetData(mesh);
            int room = i == 5 ? MaxItems : MaxBuildings;
            itemBuffers[i] = new ComputeBuffer(room, 48);
            extraBuffers[i] = new ComputeBuffer(room, 32);
            items[i] = new List<CityItem>();
            extras[i] = new List<Extra>();
            props[i] = new MaterialPropertyBlock();
            props[i].SetBuffer("_Parts", meshBuffers[i]);
            props[i].SetBuffer("_Items", itemBuffers[i]);
            props[i].SetBuffer("_Extra", extraBuffers[i]);
            props[i].SetBuffer("_Marks", markBuffer);
        }
        FloatingOrigin.Shifted += Shift;
    }

    void OnDestroy()
    {
        FloatingOrigin.Shifted -= Shift;
        keyBuffer?.Release(); markBuffer?.Release();
        for (int i = 0; i < Shapes.Length; i++) { meshBuffers[i]?.Release(); itemBuffers[i]?.Release(); extraBuffers[i]?.Release(); }
        if (material) Destroy(material);
        if (Instance == this) Instance = null;
    }

    void Shift(Vector3 d)
    {
        for (int i = 0; i < bits.Count; i++) { var b = bits[i]; b.p += d; bits[i] = b; }
        dirty = true;
    }

    // --- Being hit ---

    public Wreck Find(int building) => wrecks.TryGetValue(building, out var w) ? w : null;

    static float3 Inside(in Building b, double3 map)
    {
        float2 o = (float2)(map.xz - (double2)b.pos);
        return new float3(o.x * b.axis.y - o.y * b.axis.x, (float)map.y - b.ground, math.dot(o, b.axis));
    }

    static bool CanBreak(in Building b) => b.style < (int)BuildingStyle.Pylon;

    static float Strength(float volume) => 2200f * Mathf.Pow(Mathf.Max(volume, 60f) / 700f, 0.376f);

    // How much a blast does to a building. Cannon rounds only chip away at it.
    static float Power(float damage, float radius) => radius >= 10f ? Mathf.Max(damage, 900f) : radius >= 8f ? Mathf.Max(damage, 720f) : damage * 0.35f;

    // An explosion near buildings.
    public void Blast(Vector3 p, float radius, float damage)
    {
        if (damage <= 0f) return;
        double3 map = FloatingOrigin.Instance.ToMap(p);
        Towns.BuildingsNear(map.xz, radius, found);
        float power = Power(damage, radius), hole = Mathf.Min(radius * 0.25f, 5f);
        Group hurt = null;
        foreach (int i in found)
        {
            Building b = Towns.GetBuilding(i);
            var known = Find(i);
            if (known != null) { if (known.group.fallAt >= 0f) continue; b = known.was; }
            if (!CanBreak(b)) continue;
            float3 l = Inside(b, map), past = math.max(math.abs(l) - new float3(b.half.x, 0, b.half.y), 0f);
            past.y = math.max(math.max(l.y - b.height, -6f - l.y), 0f);
            float away = math.length(past), share = away < 1f ? 1f : Mathf.Clamp01(1f - (away - 1f) / (radius * 0.6f));
            if (share <= 0.02f) continue;
            var w = known ?? Add(i, b);
            if (w == null) return;                                     // too many already
            if (away < hole) Mark(w, new Vector4(l.x, l.y, l.z, hole));
            if (w.group == hurt) continue;                             // parts of one building count once
            hurt = w.group;
            w.group.health -= power * share;
            dirty = true;
            if (w.group.health <= 0f) Fall(w.group, p);
        }
        if (radius >= 4f && hurt != null && !hurt.Falling && smokes.Count < 12)
            smokes.Add(new Smoke { at = map + new double3(0, hole * 0.9, 0), until = Time.time + UnityEngine.Random.Range(12f, 25f), size = hole });
    }

    void Mark(Wreck w, Vector4 m)
    {
        dirty = true;
        int near = -1; float best = float.MaxValue;
        for (int i = 0; i < w.marks.Count; i++)
        {
            float d = Vector3.Distance(w.marks[i], m) - w.marks[i].w;
            if (d < best) { best = d; near = i; }
        }
        // Hits in the same place make one bigger hole
        if (near >= 0 && (best < 0f || w.marks.Count >= MaxMarks))
        {
            var old = w.marks[near];
            old.w = Mathf.Min(Mathf.Pow(old.w * old.w * old.w + m.w * m.w * m.w, 1f / 3f), 7f);
            w.marks[near] = old;
        }
        else { w.marks.Add(m); near = w.marks.Count - 1; }
        marks[w.slot * MaxMarks + near] = w.marks[near];
        markBuffer.SetData(marks, w.slot * MaxMarks, w.slot * MaxMarks, MaxMarks);
    }

    // Is this place inside a hole?
    static bool InHole(Wreck w, float3 l, float share)
    {
        foreach (var m in w.marks)
            if (math.lengthsq(l - new float3(m.x, m.y, m.z)) < m.w * m.w * share * share) return true;
        return false;
    }

    Wreck Add(int i, Building b)
    {
        if (wrecks.Count >= MaxBuildings - 8) return null;
        var g = new Group();
        groups.Add(g);
        Join(g, i, b);
        // Everything that stands inside it, or that it stands inside
        var near = new List<int>();
        for (int k = 0; k < g.parts.Count && g.parts.Count < 8; k++)
        {
            Building a = g.parts[k].was;
            Towns.BuildingsNear(a.pos, math.cmax(a.half), near);
            foreach (int j in near)
            {
                if (wrecks.ContainsKey(j) || g.parts.Count >= 8) continue;
                Building c = Towns.GetBuilding(j);
                if (!CanBreak(c)) continue;
                float3 x = Inside(a, new double3(c.pos.x, 0, c.pos.y)), y = Inside(c, new double3(a.pos.x, 0, a.pos.y));
                if (math.all(math.abs(x.xz) < a.half * 0.6f) || math.all(math.abs(y.xz) < c.half * 0.6f)) Join(g, j, c);
            }
        }
        float volume = 0f, low = float.MaxValue, high = float.MinValue;
        foreach (var w in g.parts)
        {
            volume += 4f * w.was.half.x * w.was.half.y * w.was.height;
            low = Mathf.Min(low, w.was.ground); high = Mathf.Max(high, w.was.ground + w.was.height);
            if (g.main == null || w.was.ground < g.main.was.ground - 2f || w.was.ground < g.main.was.ground + 2f && math.csum(w.was.half) > math.csum(g.main.was.half)) g.main = w;
        }
        g.ground = low; g.height = high - low;
        g.health = g.most = Strength(volume);
        keyBuffer.SetData(keys);
        return g.parts[0];
    }

    void Join(Group g, int i, in Building b)
    {
        var w = new Wreck { building = i, was = b, group = g, slot = wrecks.Count };
        w.stump = Mathf.Min(Mathf.Clamp(b.height * 0.2f, 1f, 3.2f), b.height * 0.5f);
        wrecks[i] = w;
        g.parts.Add(w);
        uint key = Key(b), at = key * 2654435761u >> 19;
        while (keys[at] != 0 && keys[at] != key) at = (at + 1) % Slots;
        keys[at] = key;
    }

    // Same sum as in Broken.hlsl.
    static uint Key(in Building b) => math.max(1u, b.seed ^ math.asuint(b.half.x) * 2654435761u ^ math.asuint(b.axis.x) * 1597334677u);

    // A bullet hole on a wall.
    public void AddPit(Vector3 p, Vector3 n, int building)
    {
        Building b = Find(building)?.was ?? Towns.GetBuilding(building);
        if (!CanBreak(b) || Mathf.Abs(n.y) > 0.5f) return;
        uint h = b.seed * 2654435761u;                                  // walls are drawn slightly bigger, see Structures.shader
        bool onX = Mathf.Abs(n.x * b.axis.y - n.z * b.axis.x) > 0.7f;
        p += n * (0.02f + 0.10f * (onX ? h >> 8 & 255u : h >> 16 & 255u) / 255f);
        double3 m = FloatingOrigin.Instance.ToMap(p);
        var pit = new Pit { at = m.xz, y = p.y, axis = new float2(n.x, n.z), seed = (uint)UnityEngine.Random.Range(1, 1 << 20) };
        if (pits.Count < MaxPits) pits.Add(pit); else pits[nextPit] = pit;
        nextPit = (nextPit + 1) % MaxPits;
        dirty = true;
    }

    // Where a path first meets a building. Walls of damaged buildings are thin and have holes.
    public static bool Hit(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal, out int building) => Hit(from, to, out point, out normal, out building, out _);

    // t = how far along the path, 0..1.
    public static unsafe bool Hit(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal, out int building, out float t)
    {
        point = normal = Vector3.zero;
        building = -1;
        t = 2f;
        var o = FloatingOrigin.Instance;
        double3 a = o.ToMap(from), c = o.ToMap(to);
        bool damage = Instance && Instance.wrecks.Count > 0;
        Ground.Way* ways = stackalloc Ground.Way[16];
        int count = Ground.Buildings(a, c, ways, damage ? 16 : 1);
        float3 n = 0f;
        for (int i = 0; i < count && ways[i].a < t; i++)
        {
            Building b = Towns.GetBuilding(ways[i].building);
            var w = damage ? Instance.Find(ways[i].building) : null;
            float best = 2f; float3 side = 0f;
            float3 p = Inside(b, a);
            if (w == null || w.group.down)
            {
                // Solid: the way in
                if (ways[i].a <= 0f && ways[i].b < 1f) continue;        // starts inside and goes out
                best = ways[i].a;
                int k = ways[i].side;
                if (k != 0) side[Mathf.Abs(k) - 1] = Mathf.Sign(k);
                else
                {
                    float2 room = b.half - math.abs(p.xz);
                    if (room.x < room.y) side.x = p.x < 0f ? -1f : 1f; else side.z = p.z < 0f ? -1f : 1f;
                }
            }
            else
            {
                float3 q = Inside(b, c), d = q - p;
                for (int k = 0; k < 3; k += 2)
                    for (int e = -1; e <= 1; e += 2) Plane(b, w, p, d, k, e * (k == 0 ? b.half.x : b.half.y), ref best, ref side);
                Plane(b, w, p, d, 1, b.height, ref best, ref side);
                int f0 = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(p.y, q.y) / Storey)), f1 = Mathf.Min(Mathf.CeilToInt(Mathf.Max(p.y, q.y) / Storey), Mathf.FloorToInt((b.height - 1f) / Storey));
                for (int f = f0; f <= f1; f++) Plane(b, w, p, d, 1, f * Storey, ref best, ref side);
                if (b.half.x > 4f) Plane(b, w, p, d, 0, 0f, ref best, ref side);
                if (b.half.y > 4f) Plane(b, w, p, d, 2, 0f, ref best, ref side);
            }
            if (best > 1f || best >= t) continue;
            t = best; n = side;
            building = ways[i].building;
            normal = new Vector3(b.axis.y * n.x + b.axis.x * n.z, n.y, -b.axis.x * n.x + b.axis.y * n.z);
        }
        if (building < 0) return false;
        point = from + (to - from) * t;
        return true;
    }

    // One wall or floor of a damaged building.
    static void Plane(in Building b, Wreck w, float3 p, float3 d, int k, float at, ref float best, ref float3 n)
    {
        if (Mathf.Abs(d[k]) < 1e-6f) return;
        float u = (at - p[k]) / d[k];
        if (u < 0f || u > 1f || u >= best) return;
        float3 x = p + d * u;
        if (Mathf.Abs(x.x) > b.half.x + 0.01f || Mathf.Abs(x.z) > b.half.y + 0.01f || x.y < -6f || x.y > b.height + 0.01f) return;
        if (InHole(w, x, k == 1 && at < b.height - 0.01f ? 0.75f : 0.95f)) return;
        best = u; n = 0f; n[k] = d[k] > 0f ? -1f : 1f;
    }

    // --- Coming down ---

    void Fall(Group g, Vector3 from)
    {
        g.fallAt = Time.time;
        g.fallTime = Mathf.Clamp(Mathf.Sqrt(2f * g.height / 7f), 0.9f, 9f);
        Fallen++;
        Vector3 mid = Middle(g), to = from - mid; to.y = 0f;
        Vector3 way = to.normalized * UnityEngine.Random.Range(0.02f, 0.09f);                        // tips a little towards the hit
        g.lean = new Vector2(way.x, way.z);
        if (Guns.Instance)
        {
            Guns.Instance.Sound(6, mid, 1f);
            if (g.height > 40f) Guns.Instance.Sound(6, mid + Vector3.up * 10f, 0.8f);
        }
        dirty = true;
    }

    Vector3 Middle(Group g) => FloatingOrigin.Instance.ToLocal(new double3(g.main.was.pos.x, g.ground, g.main.was.pos.y));

    static float Drop(Group g) { float t = Mathf.Clamp01((Time.time - g.fallAt) / g.fallTime); return t * t * g.height; }

    void Dust(Group g, float dt)
    {
        if (!Guns.Instance) return;
        Building b = g.main.was;
        Vector3 mid = Middle(g);
        Vector3 ax = new Vector3(b.axis.x, 0, b.axis.y), side = new Vector3(b.axis.y, 0, -b.axis.x);
        float wide = math.cmax(b.half), rate = Mathf.Clamp(wide * 4f + g.height * 0.6f, 30f, 170f);
        int n = Mathf.FloorToInt(rate * dt + UnityEngine.Random.value);
        for (int i = 0; i < n; i++)
        {
            float a = UnityEngine.Random.Range(-1f, 1f), s = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            bool x = UnityEngine.Random.value < 0.5f;
            Vector3 way = x ? side * s : ax * s, at = mid + (x ? side * (s * b.half.x) + ax * (a * b.half.y) : ax * (s * b.half.y) + side * (a * b.half.x));
            at.y += UnityEngine.Random.value < 0.3f ? UnityEngine.Random.Range(0f, Mathf.Max(g.height - Drop(g), 1f)) : UnityEngine.Random.Range(0f, 2f);
            float size = Mathf.Clamp(wide * 0.35f + g.height * 0.05f, 2f, 28f);
            Guns.Instance.Cloud(at, way * (UnityEngine.Random.Range(1f, 3f) * Mathf.Sqrt(size)) + Vector3.up * UnityEngine.Random.Range(0.3f, 2.5f), UnityEngine.Random.Range(3f, 8f), size * 0.4f, size * UnityEngine.Random.Range(1f, 1.7f), new Color(0.50f, 0.47f, 0.43f, 0.5f));
            if (bits.Count < MaxBits && UnityEngine.Random.value < 0.35f)
                bits.Add(new Bit { p = at, v = way * UnityEngine.Random.Range(1f, 9f) + UnityEngine.Random.insideUnitSphere * 2f + Vector3.up * UnityEngine.Random.Range(0f, 5f), size = UnityEngine.Random.Range(0.12f, 0.6f), yaw = UnityEngine.Random.value * 6.28f, spin = UnityEngine.Random.Range(-7f, 7f), until = Time.time + UnityEngine.Random.Range(25f, 45f) });
        }
    }

    void Land(Group g)
    {
        g.down = true;
        dirty = true;
        float reach = 5f + Mathf.Min(g.height * 0.12f, 12f);
        var main = g.main;
        foreach (var w in g.parts)
        {
            float3 x = Inside(main.was, new double3(w.was.pos.x, 0, w.was.pos.y));
            w.gone = w != main && (w.was.ground > main.was.ground + 3f || math.all(math.abs(x.xz) < main.was.half));
            var b = w.was;
            b.height = w.gone ? -100f : Heap(w);
            b.roof = 0f;
            Towns.SetBuilding(w.building, b);
            w.marks.Clear();
        }
        // Anyone too close
        foreach (var s in Battle.Soldiers)
        {
            if (!s || s.Dead) continue;
            float h = Crush(main.was, s.Chest, reach);
            if (h > 0f) s.Hurt(h, 0, this, (s.Chest - Middle(g)).normalized);
        }
        var sel = VehicleSelect.Instance;
        if (sel && sel.Current && !sel.IsOpen) { float h = Crush(main.was, sel.Current.AimAt, reach); if (h > 0f) sel.Current.Hurt(h, 0); }
        if (Guns.Instance) Guns.Instance.Sound(3, Middle(g), 1f);
    }

    static float Crush(in Building b, Vector3 p, float reach)
    {
        float3 l = Inside(b, FloatingOrigin.Instance.ToMap(p));
        if (l.y > b.height * 0.5f + 6f) return 0f;
        float away = math.length(math.max(math.abs(l.xz) - b.half, 0f));
        return away >= reach ? 0f : 350f * (1f - away / reach);
    }

    // Height of the pile that is left.
    static float Heap(Wreck w) => Mathf.Clamp(w.was.height * 0.11f, 0.9f, 7f);

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        foreach (var g in groups)
        {
            if (!g.Falling) { if (g.down && Time.time < g.fallAt + g.fallTime + 1.2f) Dust(g, dt * 0.5f); continue; }
            Dust(g, dt);
            dirty = true;
            if (Time.time > g.fallAt + g.fallTime) Land(g);
        }
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            var b = bits[i];
            if (Time.time > b.until) { bits.RemoveAt(i); dirty = true; continue; }
            if (b.resting) continue;
            dirty = true;
            b.v += Vector3.down * (9.81f * dt);
            b.p += b.v * dt;
            b.roll += b.spin * dt;
            float ground = CDLODTerrain.Instance.GroundHeight(b.p) + b.size * 0.3f;
            if (b.p.y < ground)
            {
                b.p.y = ground;
                if (b.v.y > -2f) b.resting = true;
                b.v = new Vector3(b.v.x * 0.5f, -b.v.y * 0.3f, b.v.z * 0.5f);
                b.spin *= 0.5f;
            }
            bits[i] = b;
        }
        for (int i = smokes.Count - 1; i >= 0; i--)
        {
            var s = smokes[i];
            if (Time.time > s.until) { smokes.RemoveAt(i); continue; }
            if (Time.time < s.next || !Guns.Instance) continue;
            s.next = Time.time + 0.25f;
            smokes[i] = s;
            Guns.Instance.Cloud(FloatingOrigin.Instance.ToLocal(s.at), Vector3.up * 1.6f + UnityEngine.Random.insideUnitSphere * 0.5f, 4f, s.size * 0.25f, s.size * 1.8f, new Color(0.08f, 0.08f, 0.08f, 0.3f));
        }
    }

    // --- Drawing ---

    static float3 Local(double2 p, float y, double2 o) { float2 q = (float2)(p - o); return new float3(q.x, y, q.y); }

    void Put(int kind, in CityItem i, in Extra e)
    {
        if (items[kind].Count >= (kind == 5 ? MaxItems : MaxBuildings)) return;
        items[kind].Add(i);
        extras[kind].Add(e);
    }

    void Rebuild(Vector3 cam)
    {
        dirty = false;
        var origin = FloatingOrigin.Instance;
        var o = new double2(origin.X, origin.Z);
        shift = origin.ShiftCount;
        builtFrom = origin.ToMap(cam);
        for (int i = 0; i < Shapes.Length; i++) { items[i].Clear(); extras[i].Clear(); }
        // Loose pieces and bullet holes first, so that floors never take their room
        foreach (var p in pits)
            Put(5, new CityItem { pos = Local(p.at, p.y, o), axis = p.axis, half = new float2(0.07f, 0.004f), height = 0.14f, style = 13, seed = p.seed }, default);
        foreach (var b in bits)
            Put(5, new CityItem { pos = b.p, axis = new float2(math.sin(b.yaw), math.cos(b.yaw)), half = new float2(b.size * 0.5f, b.size * 0.35f), height = b.size * 0.6f, roof = b.roll, style = 14, seed = (uint)(b.size * 9999f) }, default);
        foreach (var w in wrecks.Values)
        {
            if (w.gone) continue;
            var g = w.group;
            Building b = w.was;
            float away = (float)math.distance((double2)b.pos, builtFrom.xz);
            if (away > 22000f) continue;
            int kind = b.style == 0 || b.style == 4 || b.style == 5 ? 0 : b.style == 6 ? 2 : b.height > 300f ? 3 : 1;
            var e = new Extra { first = (uint)(w.slot * MaxMarks), count = (uint)w.marks.Count, cut = 1e6f, hurt = g.fallAt >= 0f ? 1f : g.Hurt };
            var item = new CityItem { pos = Local(b.pos, b.ground, o), axis = b.axis, half = b.half, height = b.height, roof = b.roof, style = (uint)b.style, seed = b.seed };
            var heap = item;
            heap.height = Heap(w); heap.roof = 0f; heap.half = b.half + 1.2f; heap.style = 15; heap.seed = b.seed & ~15u | (uint)b.style;
            var plain = new Extra { cut = 1e6f, hurt = 1f };
            if (g.down)
            {
                e.cut = w.stump; e.count = 0;
                Put(kind, item, e);
                Put(4, heap, plain);
                continue;
            }
            if (g.Falling)
            {
                float t = Mathf.Clamp01((Time.time - g.fallAt) / g.fallTime);
                e.sink = Drop(g);
                e.lean = new float2(g.lean.x * b.axis.y - g.lean.y * b.axis.x, g.lean.x * b.axis.x + g.lean.y * b.axis.y) * t;
                heap.height *= t;
                if (w == g.main) Put(4, heap, plain);
            }
            Put(kind, item, e);
            if (away > SeeFloors || w.marks.Count == 0) continue;
            // Floors and inner walls, only where a hole lets you see them
            float low = float.MaxValue, high = float.MinValue;
            foreach (var m in w.marks) { low = Mathf.Min(low, m.y - m.w - 4f); high = Mathf.Max(high, m.y + m.w + 4f); }
            low = Mathf.Max(low, 0f); high = Mathf.Min(high, b.height - 0.05f);
            if (high < low + 0.5f) continue;
            int f0 = Mathf.Max(1, Mathf.FloorToInt(low / Storey)), f1 = Mathf.Min(Mathf.CeilToInt(high / Storey), Mathf.FloorToInt((b.height - 1f) / Storey));
            for (int f = f0; f <= f1; f++) Part(b, e, item.pos, f * Storey - 0.22f, 0.22f, b.half - 0.03f);
            if (b.half.x > 4f) Part(b, e, item.pos, low, high - low, new float2(0.08f, b.half.y - 0.03f));
            if (b.half.y > 4f) Part(b, e, item.pos, low, high - low, new float2(b.half.x - 0.03f, 0.08f));
        }
        ItemsDrawn = 0;
        for (int i = 0; i < Shapes.Length; i++)
        {
            int n = items[i].Count;
            ItemsDrawn += n;
            if (n == 0) continue;
            itemBuffers[i].SetData(items[i], 0, 0, n);
            extraBuffers[i].SetData(extras[i], 0, 0, n);
        }
    }

    void Part(in Building b, Extra e, float3 pos, float y, float height, float2 half)
    {
        e.up = y;
        Put(5, new CityItem { pos = pos + new float3(0, y, 0), axis = b.axis, half = half, height = height, style = 12, seed = b.seed }, e);
    }

    public void Draw(Camera cam)
    {
        if (wrecks.Count == 0 && pits.Count == 0 && bits.Count == 0 && ItemsDrawn == 0) return;
        Vector3 c = cam.transform.position;
        if (shift != FloatingOrigin.Instance.ShiftCount || math.distance(FloatingOrigin.Instance.ToMap(c), builtFrom) > 100.0) dirty = true;
        if (dirty) Rebuild(c);
        for (int i = 0; i < Shapes.Length; i++)
        {
            if (items[i].Count == 0) continue;
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(c, Vector3.one * 60000f), matProps = props[i], shadowCastingMode = ShadowCastingMode.On, receiveShadows = false
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, vertices[i], items[i].Count);
        }
    }
}
