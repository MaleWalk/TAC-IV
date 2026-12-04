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

    // Soldiers on their way: one arrives per frame, and one leaves.
    struct Recruit { public int team, kind; public double2 at, player; }
    readonly Queue<Recruit> coming = new Queue<Recruit>();
    readonly Queue<Infantry> leaving = new Queue<Infantry>();
    readonly Dictionary<Infantry, float> dead = new Dictionary<Infantry, float>();
    readonly List<Infantry> done = new List<Infantry>();
    Vehicle current;
    double2 centre;
    bool placed;
    float nextWave, nextOrders, nextTry;

    void Awake() { Instance = this; Soldiers.Clear(); }

    // Builds the models one by one while the player chooses a vehicle.
    System.Collections.IEnumerator Start()
    {
        for (int i = 0; i < Mathf.Max(friendlySquads, enemySquads) * squadSize; i++)
            for (int team = 1; team <= 2; team++)
            {
                if (i >= (team == 1 ? friendlySquads : enemySquads) * squadSize) continue;
                var cloth = team == 1 ? friendCloth : enemyCloth;
                if (SoldierModel.Spare(cloth) > i) continue;
                new SoldierModel(null, cloth, skin, gear, Kind(team, i % squadSize) % 3).GiveBack();
                yield return null;
            }
    }

    // Weapon of the nth soldier in a squad: 0 rifle, 1 machine gun, 2 sniper, 3 rocket launcher.
    static int Kind(int team, int n) => n == 1 ? 1 : n == 2 && team == 2 ? 3 : n == 3 ? 2 : 0;
    void OnDestroy() => Soldiers.Clear();

    public void Died(Infantry s, object by)
    {
        dead[s] = Time.time;
        if (s.team == 2 && by is Vehicle) { Kills++; Stats.Kill(by, s.transform.position); }
    }

    public void ClearAll()
    {
        foreach (var s in Soldiers) if (s) { s.gameObject.SetActive(false); leaving.Enqueue(s); }
        Soldiers.Clear();
        coming.Clear();
        dead.Clear();
        placed = false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (leaving.Count > 0) { var gone = leaving.Dequeue(); if (gone) gone.Leave(); }
        var sel = VehicleSelect.Instance;
        if (!on || dt <= 0f || !sel || !sel.Current || sel.IsOpen) return;
        var v = sel.Current;
        double2 here = FloatingOrigin.Instance.ToMap(v.transform.position).xz;
        bool flying = v is SimpleAircraft;
        if (v != current) { current = v; Kills = 0; ClearAll(); nextTry = 0f; }
        if (placed && math.distance(here, centre) > (flying ? 6000 : 1100)) ClearAll();
        if (!placed && Time.time > nextTry) { nextTry = Time.time + 3f; Begin(v, here, flying); }
        Arrive();
        if (placed && coming.Count == 0 && Alive(2) == 0)
        {
            if (nextWave == 0f) nextWave = Time.time + waveDelay;
            else if (Time.time > nextWave) { nextWave = 0f; Wave(v, here, flying); }
        }
        if (Time.time > nextOrders) { nextOrders = Time.time + 4f; Orders(v, flying); }

        // Dead soldiers stay for a while
        done.Clear();
        foreach (var d in dead) if (Time.time > d.Value + 40f) done.Add(d.Key);
        foreach (var s in done) { dead.Remove(s); Soldiers.Remove(s); if (s) { s.gameObject.SetActive(false); leaving.Enqueue(s); } }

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
            for (int i = 0; i < squadSize; i++) coming.Enqueue(new Recruit { team = team, kind = Kind(team, i), at = p, player = near });
            return squadSize;
        }
        return 0;
    }

    // Puts the next soldier on the field.
    void Arrive()
    {
        if (coming.Count == 0) return;
        var r = coming.Dequeue();
        var s = CDLODTerrain.Instance.settings;
        for (int k = 0; k < 8; k++)
        {
            double2 q = r.at + (double2)(float2)(UnityEngine.Random.insideUnitCircle * 14f);
            if (!Good(q, s)) continue;
            Vector3 at = FloatingOrigin.Instance.ToLocal(new double3(q.x, Ground.Land(q.x, q.y, s, 2f), q.y));
            var man = new GameObject(r.team == 1 ? "Friendly soldier" : "Enemy soldier") { hideFlags = HideFlags.HideInHierarchy }.AddComponent<Infantry>();
            float face = math.degrees((float)math.atan2(r.player.x - q.x, r.player.y - q.y)) + (r.team == 1 ? 180f : 0f);
            man.transform.SetPositionAndRotation(at, Quaternion.Euler(0, face, 0));
            man.SetUp(r.team, r.kind, this, face);
            Soldiers.Add(man);
            return;
        }
    }

    static bool Good(double2 p, in TerrainGenSettings s)
    {
        if (math.any(p < 1000) || math.any(p > TerrainGen.MapSize - 1000)) return false;
        return Ground.Free(p.x, p.y, 1.5f, 2f, 1.5f, 3f, 1.8f, s) != 0;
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
            else if (!flying && d > 45f)
            {
                // Enemies patrol towards the area, but do not know exactly where you are
                Vector3 area = me + r * 4f - s.transform.position;
                s.goal = s.transform.position + area.normalized * Mathf.Min(60f, Mathf.Max(area.magnitude - 30f, 0f)) + r;
            }
            else if (Vector3.Distance(s.goal, s.transform.position) < 4f) s.goal = s.transform.position + r * 1.5f;
        }
    }
}
