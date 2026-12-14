using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// Ship that rides the ocean waves, can sail up deep rivers, and runs aground in shallow water.
// W/S = throttle (stays where you leave it), A/D = rudder (arrows work too), X = stop engines.
public class Ship : Vehicle, IWakeMaker
{
    float IWakeMaker.Length => length;
    float IWakeMaker.Width => width;
    void OnEnable() { if (!SeaFoam.Boats.Contains(this)) SeaFoam.Boats.Add(this); }
    void OnDisable() => SeaFoam.Boats.Remove(this);

    [Header("Ship")]
    public float length = 110f, width = 14f;
    public float draught = 4.5f;            // how deep the hull sits, metres
    public float topSpeedKnots = 30f;
    public float speedUpTime = 22f;         // seconds to get most of the way to full speed
    public float turnCircle = 380f;         // smallest turn radius, metres
    public float leanInTurns = 5f;          // degrees

    float throttle, rudder, speed, turnRate, lift, liftSpeed, pitch, pitchSpeed, roll, rollSpeed, heading, blocked, water, spray;
    bool wasAground;
    bool testControl;

    public float Throttle => throttle;
    public float Rudder => rudder;                     // -1 left, 1 right
    public float SpeedNow => speed;
    public float TurnRate => turnRate;                 // radians per second
    public bool Aground { get; private set; }
    public float WaterDepth { get; private set; }

    public override string Controls => "W/S: throttle    A/D: rudder    X: stop engines";
    public override string MapLabel => "Map: 283 NM x 283 NM";
    public override string HudText =>
        $"Speed  {speed * MsToKnots:0.0} kt\n" +
        $"Engine  {throttle * 100:0}%{(throttle < 0 ? "  (reverse)" : "")}\n" +
        $"Rudder  {Mathf.Abs(rudder * 35):0}° {(rudder > 0.02f ? "right" : rudder < -0.02f ? "left" : "")}\n" +
        $"Heading  {HeadingText}\n" +
        $"Water depth  {WaterDepth:0} m\n" +
        $"Distance sailed  {DistanceTravelled * MetresToNm:0.0} NM";

    public override bool FindSpawn(double3 near, out double3 map, out float facing)
    {
        float sea = SeaLevel, deep = sea - draught * 3f - 5f, room = length * 4f + 100f;
        bool found = Search(near, 150f, 200000f, (x, z) =>
        {
            if (MapHeight(x, z, 16f) > deep) return false;
            for (int i = 0; i < 8; i++)
                if (MapHeight(x + Mathf.Sin(i * Mathf.PI / 4) * room, z + Mathf.Cos(i * Mathf.PI / 4) * room, 16f) > deep) return false;
            return true;
        }, out map);
        // Face the deepest water
        float best = float.MaxValue;
        facing = 0f;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f, h = 0f;
            for (int d = 1; d <= 4; d++) h += MapHeight(map.x + Mathf.Sin(a) * 1500 * d, map.z + Mathf.Cos(a) * 1500 * d, 64f);
            if (h < best) { best = h; facing = a * Mathf.Rad2Deg; }
        }
        return found;
    }

    public override void Place(Vector3 p, float face)
    {
        throttle = rudder = speed = turnRate = lift = liftSpeed = pitch = pitchSpeed = roll = rollSpeed = 0f;
        heading = face;
        blocked = spray = 0f;
        Velocity = Vector3.zero;
        Aground = wasAground = false;
        Notice = null;
        water = Terrain.WaterLevel(p);
        p.y = water;
        transform.SetPositionAndRotation(p, Quaternion.Euler(0, face, 0));
    }

    public void SetControls(float engine, float turn) { testControl = true; throttle = engine; rudder = turn; }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        if (!testControl)
        {
            float change = Mathf.Clamp(Axis(Key.W, Key.S) + Axis(Key.UpArrow, Key.DownArrow), -1f, 1f);
            throttle = Mathf.Clamp(throttle + change * 0.4f * dt, -0.3f, 1f);
            if (Held(Key.X)) throttle = Mathf.MoveTowards(throttle, 0f, dt);
            float want = Mathf.Clamp(Axis(Key.D, Key.A) + Axis(Key.RightArrow, Key.LeftArrow), -1f, 1f);
            rudder = Mathf.MoveTowards(rudder, want, dt * 0.7f);
        }

        // Engine and rudder
        float top = topSpeedKnots / MsToKnots, before = speed;
        float wantSpeed = throttle * top * (1f - 0.3f * Mathf.Abs(rudder) * Mathf.Clamp01(Mathf.Abs(speed) / top));
        speed = Mathf.Lerp(speed, wantSpeed, 1f - Mathf.Exp(-dt / (speedUpTime * 0.4f)));
        turnRate = Mathf.Lerp(turnRate, rudder * speed / turnCircle, 1f - Mathf.Exp(-dt / (speedUpTime * 0.12f)));

        Vector3 ahead = Quaternion.Euler(0, heading, 0) * Vector3.forward;
        Vector3 here = transform.position;
        Vector3 move = ahead * (speed * dt);

        // Shallow water: stuck in the direction that hit the bottom, free to go back the other way
        float now = Clearance(here, ahead), next = Clearance(here + move, ahead);
        if (now > 0f && next > 0f) blocked = 0f;
        else if (blocked == 0f && speed != 0f) blocked = Mathf.Sign(speed);
        Aground = blocked != 0f && speed * blocked > 0f;
        if (Aground) { speed = 0f; turnRate = 0f; move = Vector3.zero; }
        Notice = Aground || now <= 0f ? "Aground! Go the other way, or press R" : now < draught ? "Shallow water" : null;
        float level = Terrain.WaterLevel(here);
        WaterDepth = Mathf.Max(0f, level - Terrain.GroundHeight(here));
        water = Mathf.Lerp(water, level, 1f - Mathf.Exp(-dt * 1.5f));
        bool river = level > SeaLevel + 0.5f;

        heading += turnRate * Mathf.Rad2Deg * dt;
        ahead = Quaternion.Euler(0, heading, 0) * Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, ahead);
        here += move;

        // Ride the waves: average the sea under the hull
        float middle = 0f, bow = 0f, left = 0f;
        for (int i = -2; i <= 2; i++)
            for (int j = -1; j <= 1; j++)
            {
                float w = river ? 0f : Wave(here + ahead * (i * length * 0.22f) + right * (j * width * 0.45f), WaterDepth) - SeaLevel;
                middle += w / 15f;
                bow += w * i / 15f;
                left -= w * j / 15f;
            }
        float wantPitch = -Mathf.Atan(bow / (2f * length * 0.22f)) * Mathf.Rad2Deg;                // least-squares slope
        float wantRoll = -Mathf.Atan(left * 1.5f / (width * 0.45f)) * Mathf.Rad2Deg * 0.6f;
        wantRoll += leanInTurns * Mathf.Clamp(turnRate * turnCircle / top, -1f, 1f);               // leans outward
        wantPitch -= 1.5f * Mathf.Clamp01(speed / top) * Mathf.Clamp01(30f / length);              // small boats lift the bow
        float pace = Mathf.Sqrt(9.81f / Mathf.Max(length * 0.25f, 4f));
        Spring(ref lift, ref liftSpeed, middle, pace * 1.8f, dt);
        Spring(ref pitch, ref pitchSpeed, wantPitch, pace * 1.5f, dt);
        Spring(ref roll, ref rollSpeed, wantRoll, pace * 1.2f, dt);

        here.y = water + lift;
        Splashes(here, ahead, right, before, river, dt);
        transform.SetPositionAndRotation(here, Quaternion.Euler(0, heading, 0) * Quaternion.Euler(pitch, 0, roll));
        Velocity = move / dt;
        DistanceTravelled += move.magnitude;
    }

    // Spray at the bow: two sheets of water peel off the stem and fall back beside it, more and higher when fast, and a
    // burst when the bow comes down onto a wave. A big splash when it runs aground.
    void Splashes(Vector3 here, Vector3 ahead, Vector3 right, float before, bool river, float dt)
    {
        var guns = Guns.Instance;
        if (!guns) return;
        Vector3 bow = here + ahead * (length * 0.47f) + Vector3.up * 0.5f;
        float size = width / 14f;
        if (!Aground && speed > 2f)
        {
            float slam = river ? 0f : Mathf.Clamp01(pitchSpeed * 0.35f - 0.2f), knots = speed * MsToKnots;
            float strong = Mathf.Clamp01((knots - 4f) / 20f);                                     // little spray when slow
            float sc = Mathf.Sqrt(size);                                                          // small boats throw smaller sheets
            spray += dt * (strong * strong * 45f + slam * 40f) * sc * (river ? 0.5f : 1f);
            float sea = water + lift;
            while (spray >= 1f)
            {
                spray -= 1f;
                float side = UnityEngine.Random.value < 0.5f ? -1f : 1f, along = UnityEngine.Random.Range(0.36f, 0.49f);
                // Where the hull meets the water, on the first part of the bow
                float outward = width * 0.5f * Mathf.Sqrt(Mathf.Clamp01((0.5f - along) / 0.3f));
                Vector3 at = here + ahead * (length * along) + right * (side * outward);
                at.y = sea + 0.3f;
                float up = (1.5f + 5f * strong + 7f * slam) * sc * UnityEngine.Random.Range(0.7f, 1.2f);
                Vector3 v = right * (side * (2f + 5f * strong + 3f * slam) * sc) + Vector3.up * up;
                guns.BowSpray(at, v, ahead * (speed * 0.6f), Mathf.Lerp(1.2f, 3.2f, strong) * (1f + 0.5f * slam) * size, sea, 0.1f + 0.5f * slam);
            }
        }
        if (Aground && !wasAground && Mathf.Abs(before) > 1.5f)
        {
            for (int i = 0; i < 8; i++)
                guns.Spray(bow + right * (UnityEngine.Random.Range(-0.5f, 0.5f) * width), ahead * (Mathf.Abs(before) * 0.8f) + Vector3.up * UnityEngine.Random.Range(4f, 10f)
                    + right * UnityEngine.Random.Range(-5f, 5f), 3f * size);
            guns.Sound(6, bow, 0.7f);
            guns.Sound(5, bow, 0.8f);
            if (SeaFoam.Instance) SeaFoam.Instance.Splash(bow, width * 0.3f, width * 1.5f, 40f);
        }
        wasAground = Aground;
    }

    static void Spring(ref float x, ref float v, float target, float pace, float dt)
    {
        v += ((target - x) * pace * pace - v * 1.0f * pace) * dt;
        x += v * dt;
    }

    static float Wave(Vector3 p, float depth) => Ocean.Instance ? Ocean.Instance.WaveHeight(p, depth) : SeaLevel;

    // Water left under the hull, at its worst point.
    float Clearance(Vector3 p, Vector3 ahead)
    {
        float least = float.MaxValue;
        for (int i = -1; i <= 1; i++)
        {
            Vector3 q = p + ahead * (i * length * 0.48f);
            least = Mathf.Min(least, Terrain.WaterLevel(q) - Terrain.GroundHeight(q));
        }
        return least - draught;
    }
}
