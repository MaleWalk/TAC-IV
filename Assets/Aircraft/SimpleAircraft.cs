using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// Simple jet with a computer-assisted stick, like a modern fighter: let go and it holds its flight path.
// Up/Down = pitch, Left/Right = roll, A/D = yaw, W/S = throttle. Screen numbers use aviation units: knots, feet, nautical miles.
public class SimpleAircraft : Vehicle
{
    [Header("Controls")]
    [Tooltip("Off: Down arrow raises the nose, like pulling a real stick. On: Up arrow raises the nose.")]
    public bool upArrowRaisesNose = false;

    [Header("Aircraft")]
    public float mass = 12000f;          // kg
    public float maxThrust = 130000f;    // newtons at sea level
    public float wingArea = 30f;         // m2
    public float maxG = 8f;
    public float minG = -3f;
    public float rollRate = 3.2f;        // radians per second

    [Header("Start")]
    public float startHeightFt = 4000f;  // above ground, feet
    public float startSpeedKt = 430f;    // knots

    public float Throttle { get; private set; } = 0.7f;
    public float GForce { get; private set; } = 1f;
    public float HeightAboveGround { get; private set; }

    public override bool CameraRolls => true;
    public override string Controls => "Arrows: pitch and roll    A/D: yaw    W/S: throttle    Space: drop bomb (hold for more)";
    public override string MapLabel => "Map: 283 NM x 283 NM";

    float Altitude => Mathf.Max(0f, transform.position.y - SeaLevel);
    float AirDensity => 1.225f * Mathf.Exp(-Altitude / 8500f);
    float SoundSpeed => 340.3f * Mathf.Sqrt(Mathf.Max(216.65f, 288.15f - 0.0065f * Altitude) / 288.15f);

    public float Mach => Speed / SoundSpeed;
    public float Ias => Speed * Mathf.Sqrt(AirDensity / 1.225f);              // what the instruments feel, m/s
    public float SeaHeight => SeaLevel;

    public override string HudText =>
        $"IAS  {Speed * Mathf.Sqrt(AirDensity / 1.225f) * MsToKnots:0} kt      TAS  {Speed * MsToKnots:0} kt      Mach  {Speed / SoundSpeed:0.00}\n" +
        $"ALT  {(transform.position.y - SeaLevel) * MetresToFeet:0} ft\n" +
        $"Radar ALT  {HeightAboveGround * MetresToFeet:0} ft\n" +
        $"VS  {Velocity.y * MetresToFeet * 60f:+0;-0;0} ft/min\n" +
        $"HDG  {HeadingText}      G  {GForce:0.0}\n" +
        $"Throttle  {Throttle * 100:0}%\n" +
        (Bombs ? Bombs.Left > 0 ? $"Mk 82 bombs  {Bombs.Left} / {BombRack.Most}\n" : $"Mk 82 bombs  loading {Bombs.Rearm * 100:0}%\n" : "") +
        $"Distance flown  {DistanceTravelled * MetresToNm:0.0} NM\n" +
        $"Time to cross the map  {TerrainGen.MapSize / Mathf.Max(Speed, 1f) / 60f:0} min";

    const float MaxAngle = 0.35f, LiftSlope = 4.5f, SideSlope = 2f, BodyRadius = 2f;
    float stickPitch, stickRoll, stickYaw, rollSpeed;

    public BombRack Bombs { get; private set; }
    void Awake() => Bombs = gameObject.AddComponent<BombRack>();

    public override bool FindSpawn(double3 near, out double3 map, out float heading)
    {
        const double edge = 5000;
        map = new double3(math.clamp(near.x, edge, TerrainGen.MapSize - edge), 0, math.clamp(near.z, edge, TerrainGen.MapSize - edge));
        // Face the tallest land nearby
        heading = 0f;
        float best = float.MinValue;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f, h = MapHeight(map.x + Mathf.Sin(a) * 15000, map.z + Mathf.Cos(a) * 15000, 64f);
            if (h > best) { best = h; heading = a * Mathf.Rad2Deg; }
        }
        // A town close by is nicer to look at
        double nearest = 30000;
        for (int i = 0; i < Towns.TownCount; i++)
        {
            double2 d = (double2)Towns.GetTown(i).pos - map.xz;
            double far = math.length(d);
            if (far > nearest || far < 2500) continue;
            nearest = far;
            heading = (float)math.degrees(math.atan2(d.x, d.y));
        }
        return true;
    }

    bool crashed;

    public override void Place(Vector3 p, float heading)
    {
        p.y = Terrain.SurfaceHeight(p) + startHeightFt / MetresToFeet;
        transform.SetPositionAndRotation(p, Quaternion.Euler(0, heading, 0));
        Velocity = transform.forward * (startSpeedKt / MsToKnots);
        rollSpeed = stickPitch = stickRoll = stickYaw = 0f;
        Throttle = 0.7f;
        if (Bombs) Bombs.Fill();
        Notice = null;
        crashed = false;
        HeightAboveGround = startHeightFt / MetresToFeet;
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        if (dt <= 0f) return;
        ReadInput(dt);
        int steps = Mathf.CeilToInt(dt / 0.01f);      // small steps keep it stable at low frame rates
        for (int i = 0; i < steps; i++) Step(dt / steps);
        CheckGround();
    }

    void ReadInput(float dt)
    {
        if (Keyboard.current == null) return;
        float nose = Axis(Key.DownArrow, Key.UpArrow) * (upArrowRaisesNose ? -1f : 1f);
        float ease = 1f - Mathf.Exp(-dt * 6f);        // keys are on/off, so smooth them
        stickPitch = Mathf.Lerp(stickPitch, nose, ease);
        stickRoll = Mathf.Lerp(stickRoll, Axis(Key.RightArrow, Key.LeftArrow), ease);
        stickYaw = Mathf.Lerp(stickYaw, Axis(Key.D, Key.A), ease);
        Throttle = Mathf.Clamp01(Throttle + Axis(Key.W, Key.S) * 0.5f * dt);
    }

    // For tests, or an AI pilot later.
    public void SetStick(float pitch, float roll, float yaw, float throttle)
    {
        stickPitch = pitch; stickRoll = roll; stickYaw = yaw; Throttle = throttle;
    }

    void Step(float dt)
    {
        Vector3 v = Velocity;
        float speed = Mathf.Max(v.magnitude, 1f);
        float air = AirDensity;
        float push = 0.5f * air * speed * speed * wingArea;                   // air force on the wing
        float control = Mathf.Clamp01(0.5f * air * speed * speed / 4000f);    // weak controls when slow

        Vector3 local = Quaternion.Inverse(transform.rotation) * v;
        float attack = Mathf.Atan2(-local.y, local.z);                        // nose above the flight path
        float slip = Mathf.Atan2(local.x, local.z);                           // sideways slide

        // Forces
        float cl = Mathf.Clamp(attack, -MaxAngle, MaxAngle) * LiftSlope;
        if (Mathf.Abs(attack) > MaxAngle) cl *= Mathf.Max(0.2f, 1f - (Mathf.Abs(attack) - MaxAngle) * 2.5f);   // stall
        float cd = 0.021f + 0.075f * cl * cl + 0.6f * slip * slip + 1.2f * Mathf.Max(0f, Mathf.Abs(attack) - MaxAngle);
        float mach = speed / SoundSpeed;
        if (mach > 0.95f) cd += 0.008f * Mathf.Clamp01((mach - 0.95f) / 0.2f);                                  // extra drag near the speed of sound
        Vector3 dir = v / speed;
        Vector3 liftDir = Vector3.Cross(dir, transform.right).normalized;
        Vector3 lift = liftDir * (cl * push);
        Vector3 drag = -dir * (cd * push);
        Vector3 side = -transform.right * (slip * SideSlope * push);
        Vector3 thrust = transform.forward * (maxThrust * Throttle * Mathf.Pow(air / 1.225f, 0.6f));
        Vector3 accel = (lift + drag + side + thrust) / mass + Physics.gravity;
        GForce = Vector3.Dot(lift + side, transform.up) / (mass * 9.81f);

        // The stick asks for G. Hands off asks for just enough to hold the flight path.
        Vector3 pathTurn = Vector3.Cross(v, accel) / Mathf.Max(v.sqrMagnitude, 900f);
        Vector3 turn = Quaternion.Inverse(transform.rotation) * pathTurn;
        float holdG = Vector3.Dot(Vector3.up, liftDir);
        float wantG = stickPitch >= 0f ? Mathf.Lerp(holdG, maxG, stickPitch) : Mathf.Lerp(holdG, minG, -stickPitch);
        float wantAttack = Mathf.Clamp(wantG * mass * 9.81f / Mathf.Max(push * LiftSlope, 1f), -MaxAngle * 0.6f, MaxAngle * 0.95f);
        float wantSlip = -stickYaw * 0.14f;

        float pitchRate = turn.x - (wantAttack - attack) * 4f * control;
        float yawRate = turn.y + (slip - wantSlip) * 3f * control;
        rollSpeed = Mathf.Lerp(rollSpeed, -stickRoll * rollRate * control, 1f - Mathf.Exp(-dt * 8f));

        Vector3 spin = new Vector3(Mathf.Clamp(pitchRate, -2f, 2f), Mathf.Clamp(yawRate, -2f, 2f), rollSpeed);
        float angle = spin.magnitude;
        if (angle > 1e-5f) transform.rotation = (transform.rotation * Quaternion.AngleAxis(angle * dt * Mathf.Rad2Deg, spin / angle)).normalized;

        Velocity = v + accel * dt;
        transform.position += Velocity * dt;
        DistanceTravelled += Velocity.magnitude * dt;
    }

    void CheckGround()
    {
        float ground = CDLODTerrain.Instance.SurfaceHeight(transform.position);
        HeightAboveGround = transform.position.y - ground;
        Notice = HeightAboveGround < 150f && Velocity.y < -HeightAboveGround / 5f ? "PULL UP" : null;
        bool hitBuilding = Solids.Inside(transform.position, BodyRadius);
        if (hitBuilding && Guns.Instance) Guns.Instance.Explode(transform.position, 14f, 4000f, 0, this, this);
        if (HeightAboveGround < BodyRadius || hitBuilding)
        {
            if (!hitBuilding && !crashed && Guns.Instance) Guns.Instance.Explode(transform.position, 14f, 4000f, 0, this, this);     // a splash in water
            crashed = true;
            VehicleSelect.Instance.Open("You crashed. Choose your vehicle");
        }
    }
}
