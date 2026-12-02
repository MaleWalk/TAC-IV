using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable]
public class Weapon
{
    public string name;
    public float roundsPerMinute, speed, damage, spread, reload, zoom = 1f, kick;
    public int magazine;
    public bool automatic;
    public float blast;                    // explosion radius, 0 = none
    public float gravity = 9.81f, size = 0.03f;
    public int tracerEvery = 3;
    public int sound;                      // 0 light, 1 heavy, 2 rocket

    public static Weapon Rifle => new Weapon { name = "Assault rifle", roundsPerMinute = 700, speed = 880, damage = 34, spread = 0.25f, reload = 2.2f, magazine = 30, automatic = true, zoom = 1.6f, kick = 0.45f };
    public static Weapon MachineGun => new Weapon { name = "Machine gun", roundsPerMinute = 850, speed = 850, damage = 34, spread = 0.5f, reload = 5f, magazine = 150, automatic = true, zoom = 1.4f, kick = 0.5f, tracerEvery = 2 };
    public static Weapon Sniper => new Weapon { name = "Sniper rifle", roundsPerMinute = 50, speed = 930, damage = 110, spread = 0.03f, reload = 3f, magazine = 10, zoom = 8f, kick = 2.5f, tracerEvery = 1, sound = 1 };
    public static Weapon Rocket => new Weapon { name = "Rocket launcher", roundsPerMinute = 60, speed = 180, damage = 450, spread = 0.15f, reload = 4f, magazine = 1, blast = 8f, zoom = 2.7f, kick = 2f, gravity = 3f, size = 0.12f, tracerEvery = 1, sound = 2 };
    public static Weapon HeavyMachineGun => new Weapon { name = "Heavy machine gun", roundsPerMinute = 550, speed = 890, damage = 70, spread = 0.2f, reload = 6f, magazine = 200, automatic = true, tracerEvery = 2, size = 0.04f, sound = 1 };
    public static Weapon JetCannon => new Weapon { name = "20 mm cannon", roundsPerMinute = 3000, speed = 1030, damage = 100, spread = 0.25f, reload = 12f, magazine = 480, automatic = true, blast = 2f, tracerEvery = 2, size = 0.06f, sound = 1 };
    public static Weapon AutoCannon => new Weapon { name = "30 mm gun", roundsPerMinute = 200, speed = 1000, damage = 120, spread = 0.1f, reload = 8f, magazine = 120, automatic = true, blast = 2.5f, tracerEvery = 1, size = 0.06f, sound = 1 };
    public static Weapon TankGun => new Weapon { name = "120 mm cannon", roundsPerMinute = 60, speed = 1150, damage = 900, spread = 0.04f, reload = 5f, magazine = 1, blast = 8f, tracerEvery = 1, size = 0.13f, sound = 2 };
    public static Weapon TankMachineGun => new Weapon { name = "7.62 mm machine gun", roundsPerMinute = 750, speed = 850, damage = 34, spread = 0.2f, reload = 8f, magazine = 250, automatic = true, tracerEvery = 3 };
    public static Weapon NavalGun => new Weapon { name = "76 mm gun", roundsPerMinute = 85, speed = 910, damage = 600, spread = 0.06f, reload = 10f, magazine = 40, automatic = true, blast = 10f, tracerEvery = 1, size = 0.15f, sound = 2 };
}

// Something that counts shots, reloads, and fires a weapon.
public class Trigger
{
    public readonly Weapon weapon;
    int left;
    float reloadUntil, next, shotAt = -99f;
    int shots;
    bool loading;

    public Trigger(Weapon w) { weapon = w; left = w.magazine; }

    public int Rounds { get { Finish(); return left; } }
    public bool Reloading { get { Finish(); return loading; } }
    // 0 to 1 while reloading, otherwise -1.
    public float Progress => Reloading ? Mathf.Clamp01(1f - (reloadUntil - Time.time) / weapon.reload) : -1f;
    public float SinceShot => Time.time - shotAt;

    void Finish()
    {
        if (!loading || Time.time < reloadUntil) return;
        loading = false;
        left = weapon.magazine;
    }

    public void Reload()
    {
        if (Reloading || left == weapon.magazine) return;
        loading = true;
        reloadUntil = Time.time + weapon.reload;
    }

    public void Cancel() { Finish(); loading = false; }

    // Full magazine, nothing going on.
    public void Reset() { loading = false; left = weapon.magazine; shotAt = -99f; next = 0f; }

    // Returns how many rounds were fired this frame.
    public int Pull(Vector3 from, Vector3 direction, Vector3 carrier, int team, object owner, Vector3 muzzle, float extraSpread = 0f, float flash = 1f)
    {
        if (Reloading) return 0;
        if (left <= 0) { Reload(); return 0; }
        int fired = 0;
        float gap = 60f / weapon.roundsPerMinute;
        if (next < Time.time - 0.05f) next = Time.time;
        while (next <= Time.time && left > 0 && fired < 4)
        {
            next += gap;
            left--; shots++; fired++;
            Guns.Instance.Fire(weapon, from, direction, carrier, team, owner, muzzle, shots % weapon.tracerEvery == 0, weapon.spread + extraSpread, flash);
        }
        if (fired > 0) shotAt = Time.time;
        if (left <= 0) Reload();
        return fired;
    }
}

// Every bullet in the air, what it hits, and all the flashes, smoke and noise.
[DefaultExecutionOrder(40)]
public class Guns : MonoBehaviour
{
    public static Guns Instance { get; private set; }
    public Material effectMaterial;
    public Camera cam;

    struct Bullet { public Vector3 p, v, shown; public float life, age; public Weapon weapon; public int team; public object owner; public bool tracer; }
    struct Puff { public Vector3 p, v; public float born, life, size0, size1, glow, seed, fall, length; public Color color; }
    struct Fx { public Vector3 a, b; public float size, glow; public Vector4 color; public float seed; public Vector3 pad; }

    const int MostFx = 4096;
    readonly List<Bullet> bullets = new List<Bullet>();
    readonly List<Puff> puffs = new List<Puff>();
    readonly List<Fx> fx = new List<Fx>();
    readonly List<AudioSource> voices = new List<AudioSource>();
    AudioClip[] clips;
    ComputeBuffer buffer;
    MaterialPropertyBlock props;
    float lastLight;

    public int BulletCount => bullets.Count;
    public int Hits { get; private set; }
    // The player's own last hit on somebody, for the mark on screen.
    public float LastHit { get; private set; } = -99f;
    public bool LastKilled { get; private set; }
    void Mark(object owner, Infantry who) { if (owner is Vehicle && who.team == 2) { LastHit = Time.time; LastKilled = who.Dead; } }

    void Awake()
    {
        Instance = this;
        buffer = new ComputeBuffer(MostFx, 64);
        props = new MaterialPropertyBlock();
        props.SetBuffer("_Effects", buffer);
        clips = new[] { Noise(0.22f, 5200f, 26f, 0.5f), Noise(0.4f, 2600f, 13f, 0.8f), Noise(0.9f, 1200f, 6f, 0.9f), Noise(2.4f, 420f, 2.6f, 1f), Click(0.05f, 2100f), Click(0.09f, 900f) };
        for (int i = 0; i < 20; i++)
        {
            var a = new GameObject("Sound").AddComponent<AudioSource>();
            a.transform.SetParent(transform, false);
            a.spatialBlend = 1f; a.minDistance = 12f; a.maxDistance = 3000f; a.dopplerLevel = 0f; a.playOnAwake = false;
            voices.Add(a);
        }
        FloatingOrigin.Shifted += Shift;
    }

    void OnDestroy()
    {
        FloatingOrigin.Shifted -= Shift;
        buffer?.Release();
        foreach (var c in clips) Destroy(c);
    }

    void Shift(Vector3 d)
    {
        for (int i = 0; i < bullets.Count; i++) { var b = bullets[i]; b.p += d; b.shown += d; bullets[i] = b; }
        for (int i = 0; i < puffs.Count; i++) { var p = puffs[i]; p.p += d; puffs[i] = p; }
    }

    // A bang: noise that gets quieter and duller.
    static AudioClip Noise(float seconds, float tone, float fade, float loud)
    {
        const int rate = 44100;
        var data = new float[(int)(seconds * rate)];
        var r = new System.Random(7);
        float low = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate;
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * tone * Mathf.Exp(-t * fade * 0.4f) / rate);
            low += ((float)r.NextDouble() * 2f - 1f - low) * a;
            float thump = Mathf.Sin(2f * Mathf.PI * 70f * t) * Mathf.Exp(-t * fade * 1.5f) * 0.5f;
            float crack = ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 160f) * 0.7f;
            data[i] = Mathf.Clamp((low * 2.2f * Mathf.Exp(-t * fade) + thump + crack) * loud, -1f, 1f) * Mathf.Clamp01((data.Length - i) / 400f);
        }
        var c = AudioClip.Create("Bang", data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    // Metal on metal: two short rings close together.
    static AudioClip Click(float seconds, float tone)
    {
        const int rate = 44100;
        var data = new float[(int)(seconds * 2f * rate)];
        var r = new System.Random(3);
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate, u = t - seconds * 0.6f;
            float Ring(float x) => x < 0f ? 0f : (Mathf.Sin(6.283f * tone * x) * 0.4f + Mathf.Sin(6.283f * tone * 2.63f * x) * 0.3f + ((float)r.NextDouble() - 0.5f) * 0.7f) * Mathf.Exp(-x * 9f / seconds);
            data[i] = Mathf.Clamp(Ring(t) * 0.6f + Ring(u), -1f, 1f) * Mathf.Clamp01((data.Length - i) / 200f);
        }
        var c = AudioClip.Create("Click", data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    // clip: 0 light shot, 1 heavy shot, 2 cannon, 3 explosion, 4 small click, 5 big click
    public void Sound(int clip, Vector3 p, float volume)
    {
        float d = Vector3.Distance(p, cam.transform.position);
        if (d > 2500f) return;
        AudioSource best = null;
        foreach (var v in voices) if (!v.isPlaying) { best = v; break; }
        if (!best) best = voices[UnityEngine.Random.Range(0, voices.Count)];
        best.transform.position = p;
        best.clip = clips[clip];
        best.volume = volume;
        best.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
        best.PlayDelayed(d < 30f ? 0f : d / 340f);              // sound takes time to travel
    }

    public void Fire(Weapon w, Vector3 from, Vector3 dir, Vector3 carrier, int team, object owner, Vector3 muzzle, bool tracer, float spread, float flash = 1f)
    {
        Vector3 d = (Quaternion.AngleAxis(UnityEngine.Random.Range(0f, spread) * 0.7f, UnityEngine.Random.onUnitSphere) * dir).normalized;
        bullets.Add(new Bullet { p = from, shown = muzzle, v = d * w.speed + carrier, life = w.blast >= 8f ? 12f : 4f, weapon = w, team = team, owner = owner, tracer = tracer });
        if (flash > 0f)
        {
            Add(muzzle + dir * 0.15f, carrier, 0.05f, (0.12f + w.size * 2f) * flash, (0.25f + w.size * 4f) * flash, 1f, new Color(6f, 4f, 1.6f, 0.9f));
            Streak(muzzle, carrier + dir * 4f, 0.04f, (0.04f + w.size * 0.6f) * flash, (0.22f + w.size * 5f) * flash, 1f, 0f, new Color(7f, 4.5f, 1.8f, 0.8f), dir);
            if (w.sound > 0)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 side = Vector3.ProjectOnPlane(UnityEngine.Random.onUnitSphere, dir).normalized;
                    Streak(muzzle, carrier, 0.04f, (0.02f + w.size * 0.4f) * flash, (0.15f + w.size * 3f) * flash, 1f, 0f, new Color(6f, 3.4f, 1.2f, 0.6f), (side + dir * 0.5f).normalized);
                }
            if (w.sound > 0) Add(muzzle, carrier * 0.5f + Vector3.up * 0.5f, 0.5f, 0.15f, 0.5f + w.size * 4f, 0f, new Color(0.6f, 0.6f, 0.6f, 0.12f));
        }
        Sound(w.sound, muzzle, w.sound == 0 ? 0.55f : 0.8f);
    }

    void Add(Vector3 p, Vector3 v, float life, float s0, float s1, float glow, Color c)
    {
        if (puffs.Count > 3000) return;
        puffs.Add(new Puff { p = p, v = v, born = Time.time, life = life, size0 = s0, size1 = s1, glow = glow, color = c, seed = UnityEngine.Random.value + 0.001f });
    }

    void Streak(Vector3 p, Vector3 v, float life, float size, float length, float glow, float fall, Color c, Vector3 along)
    {
        if (puffs.Count > 3000) return;
        puffs.Add(new Puff { p = p, v = v.sqrMagnitude > 1e-4f ? v : along * 0.01f, born = Time.time, life = life, size0 = size, size1 = size, glow = glow, fall = fall, length = length, color = c, seed = 0.5f });
    }

    // An empty case thrown out of a gun.
    public void Casing(Vector3 p, Vector3 v, float size)
    {
        if ((p - cam.transform.position).sqrMagnitude > 3600f) return;
        Streak(p, v + UnityEngine.Random.insideUnitSphere * 0.5f, 0.8f, 0.008f * size, 0.03f * size, 0f, 9.81f, new Color(0.95f, 0.65f, 0.25f, 1f), v.normalized);
    }

    void Sparks(Vector3 p, Vector3 n, int count)
    {
        for (int i = 0; i < count; i++) Streak(p + n * 0.05f, (n + UnityEngine.Random.insideUnitSphere * 0.9f) * UnityEngine.Random.Range(2f, 7f), UnityEngine.Random.Range(0.12f, 0.35f), 0.006f, 0.10f, 1f, 9.81f, new Color(6f, 3.2f, 1f, 0.9f), n);
    }

    public void Dust(Vector3 p, Vector3 n, float size, Color c)
    {
        for (int i = 0; i < 3; i++) Add(p + n * 0.1f, n * UnityEngine.Random.Range(0.6f, 2.2f) * size + UnityEngine.Random.insideUnitSphere * size, UnityEngine.Random.Range(0.5f, 1.1f), 0.1f * size, 0.6f * size, 0f, c);
    }

    public void Explode(Vector3 p, float radius, float damage, int team, object owner, object direct = null)
    {
        if (radius >= 4f)
        {
            Sound(3, p, 1f);
            for (int i = 0; i < 8; i++) Add(p + UnityEngine.Random.insideUnitSphere * radius * 0.12f, UnityEngine.Random.insideUnitSphere * radius * 0.6f + Vector3.up * 2f, UnityEngine.Random.Range(0.25f, 0.5f), radius * 0.1f, radius * 0.4f, 1f, new Color(5f, 2.2f, 0.6f, 0.9f));
            for (int i = 0; i < 14; i++) Add(p + UnityEngine.Random.insideUnitSphere * radius * 0.25f, UnityEngine.Random.insideUnitSphere * radius * 0.35f + Vector3.up * UnityEngine.Random.Range(0.5f, 4f), UnityEngine.Random.Range(2f, 4.5f), radius * 0.15f, radius * 0.55f, 0f, new Color(0.16f, 0.15f, 0.14f, 0.6f));
        }
        else
        {
            Add(p, Vector3.zero, 0.12f, radius * 0.2f, radius * 0.5f, 1f, new Color(5f, 3f, 1f, 0.9f));
            Dust(p, Vector3.up, radius * 0.6f, new Color(0.35f, 0.32f, 0.28f, 0.5f));
        }
        foreach (var s in Battle.Soldiers)
        {
            if (s == null || s.Dead || ReferenceEquals(s, direct)) continue;
            float d = Vector3.Distance(p, s.Chest);
            if (d < radius) { s.Hurt(damage * (1f - d / radius), team, owner, (s.Chest - p).normalized); Mark(owner, s); }
        }
        var v = VehicleSelect.Instance ? VehicleSelect.Instance.Current : null;
        if (!v || ReferenceEquals(v, direct) || VehicleSelect.Instance.IsOpen) return;
        float dv = Mathf.Max(0f, Vector3.Distance(p, v.HitBoxPoint(p)));
        if (dv < radius) v.Hurt(damage * (1f - dv / radius) * 0.6f, team == 0 ? 0 : team);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        for (int i = bullets.Count - 1; i >= 0; i--)
        {
            var b = bullets[i];
            b.age += dt;
            bool gone = b.age > b.life;
            float far = b.v.magnitude * dt;
            int steps = Mathf.Clamp(Mathf.CeilToInt(far / 7f), 1, 12);
            float h = dt / steps;
            for (int k = 0; k < steps && !gone; k++)
            {
                Vector3 next = b.p + b.v * h;
                b.v += Vector3.down * (b.weapon.gravity * h);
                gone = Step(ref b, next);
                b.p = next;
            }
            b.shown = Vector3.Lerp(b.shown + b.v * dt, b.p, 1f - Mathf.Exp(-dt * 12f));       // leaves the barrel, then joins the true path
            if (b.weapon.blast >= 8f && b.weapon.speed < 300f && !gone) Add(b.p, Vector3.up * 0.3f, 1.4f, 0.15f, 0.7f, 0f, new Color(0.75f, 0.75f, 0.75f, 0.4f));
            if (gone) bullets.RemoveAt(i); else bullets[i] = b;
        }
        puffs.RemoveAll(p => Time.time > p.born + p.life);
        for (int i = 0; i < puffs.Count; i++)
        {
            var p = puffs[i];
            p.p += p.v * dt;
            if (p.length > 0f) p.v += Vector3.down * (p.fall * dt);
            else p.v *= Mathf.Exp(-dt * 2f);
            puffs[i] = p;
        }
    }

    // True when the bullet stops.
    bool Step(ref Bullet b, Vector3 to)
    {
        Vector3 from = b.p, d = to - from;
        float len = Mathf.Max(d.magnitude, 1e-4f);

        // People
        Infantry hit = null; float at = 2f;
        foreach (var s in Battle.Soldiers)
        {
            if (s.Dead || ReferenceEquals(s, b.owner)) continue;
            if (Body(from, d, s.transform.position, s.Height, 0.34f, out float t) && t < at) { at = t; hit = s; }
        }
        // The player
        var sel = VehicleSelect.Instance;
        var me = sel && !sel.IsOpen ? sel.Current : null;
        if (me && !ReferenceEquals(me, b.owner) && me.HitBy(from, d, out float tm) && tm < at)
        {
            Vector3 p = from + d * tm;
            if (b.weapon.blast > 0f) Explode(p, b.weapon.blast, b.weapon.damage, b.team, b.owner, me);
            else { Dust(p, -d / len, 0.5f, new Color(0.9f, 0.7f, 0.4f, 0.6f)); if (!(me is Soldier)) Sparks(p, -d / len, 5); }
            me.Hurt(b.weapon.damage, b.team);
            return true;
        }
        if (hit != null)
        {
            Vector3 p = from + d * at;
            if (b.weapon.blast > 0f) Explode(p, b.weapon.blast, b.weapon.damage, b.team, b.owner, hit);
            bool head = p.y > hit.transform.position.y + hit.Height - 0.28f;
            hit.Hurt(b.weapon.damage * (head ? 3f : 1f), b.team, b.owner, d / len);
            Dust(p, -d / len, 0.3f, new Color(0.35f, 0.08f, 0.06f, 0.6f));
            Hits++;
            Mark(b.owner, hit);
            return true;
        }

        // Buildings and ground
        if (Solids.Wall(to, out _, out Vector3 n)) { Land(b, from + d * 0.5f, n, false); return true; }
        float ground = CDLODTerrain.Instance.GroundHeight(to);
        float water = CDLODTerrain.Instance.settings.seaLevel;
        if (to.y < Mathf.Max(ground, water))
        {
            Vector3 lo = from, hi = to;
            for (int i = 0; i < 4; i++)
            {
                Vector3 m = (lo + hi) * 0.5f;
                if (m.y < Mathf.Max(CDLODTerrain.Instance.GroundHeight(m), water)) hi = m; else lo = m;
            }
            Land(b, lo, Vector3.up, ground < water);
            return true;
        }
        return false;
    }

    void Land(in Bullet b, Vector3 p, Vector3 n, bool water)
    {
        if (b.weapon.blast > 0f) Explode(p, b.weapon.blast, b.weapon.damage, b.team, b.owner);
        else
        {
            if (!water && Mathf.Abs(n.y) < 0.5f) Sparks(p, n, 4);          // walls
            Dust(p, n, water ? 0.9f : 0.6f, water ? new Color(0.8f, 0.85f, 0.9f, 0.6f) : new Color(0.42f, 0.36f, 0.28f, 0.55f));
        }
    }

    // Does a short path pass through a standing person?
    public static bool Body(Vector3 from, Vector3 d, Vector3 feet, float height, float radius, out float t)
    {
        var a = new Vector2(from.x - feet.x, from.z - feet.z);
        var v = new Vector2(d.x, d.z);
        t = Mathf.Clamp01(-Vector2.Dot(a, v) / Mathf.Max(Vector2.Dot(v, v), 1e-6f));
        if ((a + v * t).sqrMagnitude > radius * radius) return false;
        float y = from.y + d.y * t - feet.y;
        return y > 0f && y < height;
    }

    // Where a straight look from here lands.
    public static Vector3 LookPoint(Vector3 from, Vector3 dir, float most = 2500f)
    {
        float t = 1f, last = 0f;
        var terrain = CDLODTerrain.Instance;
        while (t < most)
        {
            Vector3 p = from + dir * t;
            foreach (var s in Battle.Soldiers)
                if (!s.Dead && Body(from + dir * last, dir * (t - last), s.transform.position, s.Height, 0.4f, out float k)) return from + dir * (last + (t - last) * k);
            if (p.y < terrain.SurfaceHeight(p) || Solids.Wall(p, out _, out _))
            {
                float lo = last, hi = t;
                for (int i = 0; i < 6; i++)
                {
                    float m = (lo + hi) * 0.5f;
                    Vector3 q = from + dir * m;
                    if (q.y < terrain.SurfaceHeight(q) || Solids.Wall(q, out _, out _)) hi = m; else lo = m;
                }
                return from + dir * hi;
            }
            last = t;
            t += Mathf.Max(1.5f, t * 0.03f);
        }
        return from + dir * most;
    }

    // Nothing solid between two points.
    public static bool Clear(Vector3 a, Vector3 b)
    {
        float len = Vector3.Distance(a, b);
        int n = Mathf.Clamp((int)(len / 9f), 2, 40);
        for (int i = 1; i < n; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / (float)n);
            if (Solids.Wall(p, out _, out _) || p.y < CDLODTerrain.Instance.GroundHeight(p) - 0.2f) return false;
        }
        return true;
    }

    void LateUpdate()
    {
        fx.Clear();
        foreach (var p in puffs)
        {
            float t = (Time.time - p.born) / p.life;
            Color c = p.color;
            if (p.length > 0f)
            {
                if (p.glow > 0f) c.a *= 1f - t;
                fx.Add(new Fx { a = p.p, b = p.p + p.v.normalized * p.length, size = p.size0, glow = p.glow, color = c });
                continue;
            }
            c.a *= (1f - t) * Mathf.Clamp01(t * 12f + (p.glow > 0f ? 1f : 0f));
            fx.Add(new Fx { a = p.p, b = p.p, size = Mathf.Lerp(p.size0, p.size1, Mathf.Sqrt(t)), glow = p.glow, color = c, seed = p.seed });
        }
        foreach (var b in bullets)
        {
            if (!b.tracer || b.age < 0.012f) continue;
            float len = Mathf.Min(b.v.magnitude * 0.018f, 18f);
            fx.Add(new Fx { a = b.shown - b.v.normalized * len, b = b.shown, size = b.weapon.size, glow = 1f, color = b.team == 2 ? new Vector4(2f, 5f, 1.5f, 0.9f) : new Vector4(6f, 2.6f, 0.8f, 0.9f) });
        }
        int count = Mathf.Min(fx.Count, MostFx);
        if (count == 0) return;
        buffer.SetData(fx, 0, 0, count);
        var rp = new RenderParams(effectMaterial)
        {
            worldBounds = new Bounds(cam.transform.position, Vector3.one * 20000f), matProps = props,
            shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, count);
    }
}
