using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// Keeps a small fight going around the player: friendly squads close by, enemy squads further out.
[DefaultExecutionOrder(30)]
public class Battle : MonoBehaviour
{
    public static Battle Instance { get; private set; }
    public static readonly List<Infantry> Soldiers = new List<Infantry>();

    public bool on = true;
    public int friendlySquads = 2, enemySquads = 3, squadSize = 6;
    [Tooltip("Seconds before new enemies arrive.")]
    public float waveDelay = 25f;
    public Material friendCloth, enemyCloth, skin, gear;

    public int Kills { get; private set; }
    public int Alive(int team) { int n = 0; foreach (var s in Soldiers) if (!s.Dead && s.team == team) n++; return n; }

    readonly Dictionary<Infantry, float> dead = new Dictionary<Infantry, float>();
    readonly List<Infantry> done = new List<Infantry>();
    Vehicle current;
    double2 centre;
    bool placed;
    float nextWave, nextOrders, nextTry;

    void Awake() { Instance = this; Soldiers.Clear(); }
    void OnDestroy() => Soldiers.Clear();

    public void Died(Infantry s, object by)
    {
        dead[s] = Time.time;
        if (s.team == 2 && by is Vehicle) Kills++;
    }

    public void ClearAll()
    {
        foreach (var s in Soldiers) if (s) Destroy(s.gameObject);
        Soldiers.Clear();
        dead.Clear();
        placed = false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        var sel = VehicleSelect.Instance;
        if (!on || dt <= 0f || !sel || !sel.Current || sel.IsOpen) return;
        var v = sel.Current;
        double2 here = FloatingOrigin.Instance.ToMap(v.transform.position).xz;
        bool flying = v is SimpleAircraft;
        if (v != current) { current = v; Kills = 0; ClearAll(); nextTry = 0f; }
        if (placed && math.distance(here, centre) > (flying ? 6000 : 1100)) ClearAll();
        if (!placed && Time.time > nextTry) { nextTry = Time.time + 3f; Begin(v, here, flying); }
        if (placed && Alive(2) == 0)
        {
            if (nextWave == 0f) nextWave = Time.time + waveDelay;
            else if (Time.time > nextWave) { nextWave = 0f; Wave(v, here, flying); }
        }
        if (Time.time > nextOrders) { nextOrders = Time.time + 4f; Orders(v, flying); }

        // Dead soldiers stay for a while
        done.Clear();
        foreach (var d in dead) if (Time.time > d.Value + 40f) done.Add(d.Key);
        foreach (var s in done) { dead.Remove(s); Soldiers.Remove(s); if (s) Destroy(s.gameObject); }

        float carSpeed = v is Car ? v.Speed : 0f;
        foreach (var s in Soldiers)
        {
            s.Tick(dt);
            if (carSpeed > 5f && !s.Dead && s.team == 2 && Vector3.Distance(v.HitBoxPoint(s.Chest), s.Chest) < 0.4f) s.Hurt(500f, 1, v, v.Velocity.normalized);
        }
    }

    void Begin(Vehicle v, double2 here, bool flying)
    {
        centre = here;
        int made = 0;
        if (!flying && !(v is Ship))
            for (int i = 0; i < friendlySquads; i++) made += Squad(1, here, 15f, 45f, v.transform.eulerAngles.y + 180f);
        made += Wave(v, here, flying);
        placed = made > 0;
    }

    int Wave(Vehicle v, double2 here, bool flying)
    {
        int made = 0;
        for (int i = 0; i < enemySquads; i++)
            made += Squad(2, here, flying ? 2500f : 190f, flying ? 4000f : 380f, v.transform.eulerAngles.y);
        return made;
    }

    // Finds dry, gentle, empty ground and puts a squad there.
    int Squad(int team, double2 near, float min, float max, float direction)
    {
        var s = CDLODTerrain.Instance.settings;
        for (int k = 0; k < 30; k++)
        {
            float spread = team == 1 ? 80f : 30f + k * 6f;
            float a = math.radians(direction + UnityEngine.Random.Range(-spread, spread)), d = UnityEngine.Random.Range(min, max);
            double2 p = near + new double2(math.sin(a), math.cos(a)) * d;
            if (!Good(p, s)) continue;
            int made = 0;
            for (int i = 0; i < squadSize * 3 && made < squadSize; i++)
            {
                double2 q = p + (double2)(float2)(UnityEngine.Random.insideUnitCircle * 14f);
                if (!Good(q, s)) continue;
                Vector3 at = FloatingOrigin.Instance.ToLocal(new double3(q.x, TerrainGen.Height(q.x, q.y, s), q.y));
                var man = new GameObject(team == 1 ? "Friendly soldier" : "Enemy soldier").AddComponent<Infantry>();
                float face = math.degrees((float)math.atan2(near.x - q.x, near.y - q.y)) + (team == 1 ? 180f : 0f);
                man.transform.SetPositionAndRotation(at, Quaternion.Euler(0, face, 0));
                man.SetUp(team, made == 1 ? 1 : made == 2 && team == 2 ? 3 : made == 3 ? 2 : 0, this, face);
                Soldiers.Add(man);
                made++;
            }
            return made;
        }
        return 0;
    }

    static bool Good(double2 p, in TerrainGenSettings s)
    {
        if (math.any(p < 1000) || math.any(p > TerrainGen.MapSize - 1000)) return false;
        float h = TerrainGen.Height(p.x, p.y, s);
        if (h < s.seaLevel + 1.5f || Rivers.BankDistance(p.x, p.y, out _) < 2f || Towns.NearBuilding(p.x, p.y, 1.5f)) return false;
        return math.abs(TerrainGen.Height(p.x + 3, p.y, s) - h) < 1.8f && math.abs(TerrainGen.Height(p.x, p.y + 3, s) - h) < 1.8f;
    }

    // Friends stay near the player. Enemies close in.
    void Orders(Vehicle v, bool flying)
    {
        Vector3 me = v.transform.position;
        foreach (var s in Soldiers)
        {
            if (s.Dead) continue;
            Vector3 r = UnityEngine.Random.insideUnitSphere * 16f; r.y = 0f;
            float d = Vector3.Distance(s.transform.position, me);
            if (s.team == 1) { if (d > 35f) s.goal = me - v.transform.forward * 4f + r; }
            else if (!flying && d > 45f) s.goal = s.transform.position + (me - s.transform.position).normalized * Mathf.Min(60f, d - 30f) + r;
            else if (Vector3.Distance(s.goal, s.transform.position) < 4f) s.goal = s.transform.position + r * 1.5f;
        }
    }
}
