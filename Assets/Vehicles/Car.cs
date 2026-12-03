using SportsCars;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// Four-wheel-drive car with springs on every wheel. It works on any ground without needing colliders.
// W/S = go and brake/reverse, A/D = steer (arrows work too), Space = handbrake, F = flip upright.
// With gears: 1-6 choose a gear, 7 = reverse, 0 = neutral, E/Q = one up/down, G = automatic on or off.
public class Car : Vehicle
{
    [Header("Car")]
    public bool tracked;                    // a tank: turns by running its tracks at different speeds
    public float pivotSpeed = 35f;          // tracked: degrees per second when standing still
    public float mass = 1900f;              // kg
    public float power = 200000f;           // watts
    public float maxDrive = 15000f;         // newtons
    public float topSpeedKmh = 170f;
    public float grip = 1.0f;
    public Vector3 size = new Vector3(1.9f, 1.3f, 4.3f);     // body box, centred on the car
    public float axleFront = 1.4f, axleRear = -1.35f, trackHalf = 0.82f;
    public float wheelRadius = 0.42f, springTravel = 0.4f, hubHeight = -0.15f;
    public Transform[] wheels = new Transform[4];            // front left, front right, rear left, rear right
    [Header("Gears (sports car)")]
    public SportsCarParts parts;                             // moving parts inside; a car that has them also has gears
    public SportsCarGearbox gearbox = new SportsCarGearbox();
    public float rolling = 12f;                              // slows every wheel a little

    Vector3 spin;                           // world turn speed, radians per second
    float gas, steer, wet, engine, gasPedal, brakePedal;
    bool handbrake;
    bool testControl;
    readonly Vector3[] groundPoint = new Vector3[4], groundNormal = new Vector3[4];
    readonly float[] squash = new float[4], wheelTurn = new float[4];
    readonly Vector3[] corners = new Vector3[8];
    readonly Vector3[] cornerGround = new Vector3[8], cornerNormal = new Vector3[8];
    const int Feelers = 10;                                  // points that feel for buildings
    readonly Vector3[] feeler = new Vector3[Feelers], wallPoint = new Vector3[Feelers], wallNormal = new Vector3[Feelers];
    readonly bool[] atWall = new bool[Feelers];

    public int WheelsOnGround { get; private set; }
    public float ForwardSpeed => Vector3.Dot(Velocity, transform.forward);

    public override string Controls => parts ? "W/S: gas and brake    A/D: steer    1-6: gear    7: reverse    0: neutral    E/Q: gear up/down    G: automatic    Space: handbrake    F: flip    C: inside"
        : "W/S: go and brake/reverse    A/D: steer    Space: handbrake    F: flip upright";
    public override string MapLabel => "Map: 524 km x 524 km";
    public override string HudText =>
        $"Speed  {Mathf.Abs(ForwardSpeed) * 3.6f:0} km/h{(ForwardSpeed < -0.5f ? "  (reverse)" : "")}\n" +
        (parts ? $"Gear  {gearbox.GearName}  ({(gearbox.automatic ? "automatic" : "manual")})    {gearbox.Rpm:0} rpm\n" : "") +
        $"Height above sea  {transform.position.y - SeaLevel:0} m\n" +
        $"Heading  {HeadingText}\n" +
        $"Distance driven  {DistanceTravelled / 1000:0.0} km";

    public override bool FindSpawn(double3 near, out double3 map, out float heading)
    {
        heading = 0f;
        var s = Terrain.settings;
        if (Solids.NearestRoad(near, 15000f, out map, out heading)) return true;      // start on a road if one is close
        bool found = Search(near, 60f, 120000f, (x, z) =>
        {
            float h = MapHeight(x, z);
            if (h < s.seaLevel + 4f) return false;
            float sx = MapHeight(x + 6, z) - MapHeight(x - 6, z), sz = MapHeight(x, z + 6) - MapHeight(x, z - 6);
            if (sx * sx + sz * sz > 2.0f * 2.0f) return false;                       // steeper than about 9 degrees
            if (ForestAt(x, z) > 0.1f) return false;
            for (int i = 0; i < 8; i++)
                if (ForestAt(x + Mathf.Sin(i * Mathf.PI / 4) * 150, z + Mathf.Cos(i * Mathf.PI / 4) * 150) > 0.3f) return false;
            return true;
        }, out map);
        // Face the most open land
        float best = float.MaxValue;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f, score = 0f;
            for (int d = 150; d <= 1200; d += 150)
            {
                double x = map.x + Mathf.Sin(a) * d, z = map.z + Mathf.Cos(a) * d;
                score += ForestAt(x, z) + (MapHeight(x, z, 16f) < s.seaLevel + 2f ? 3f : 0f);
            }
            if (score < best) { best = score; heading = a * Mathf.Rad2Deg; }
        }
        return found;
    }

    static float ForestAt(double x, double z)
    {
        var s = Terrain.settings;
        float h = MapHeight(x, z, 16f);
        float3 c = TerrainGen.Climate(x, z, s);
        return TerrainGen.Forest(new double2(x, z), TerrainGen.Temperature(c.x, h, s.seaLevel), c.y, c.z, h, s.seaLevel);
    }

    public override void Place(Vector3 p, float heading)
    {
        float ground = GroundSampler.Sample(p, out Vector3 n);
        p.y = ground + wheelRadius + springTravel * 0.6f - hubHeight + 0.2f;
        Vector3 f = Vector3.ProjectOnPlane(Quaternion.Euler(0, heading, 0) * Vector3.forward, n);
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(f, n));
        Velocity = spin = Vector3.zero;
        gas = steer = wet = engine = 0f;
        gearbox.Reset();
        Notice = null;
    }

    // Out of deep water, to the nearest road or dry ground.
    void BackToLand()
    {
        var origin = FloatingOrigin.Instance;
        if (!FindSpawn(origin.ToMap(transform.position), out double3 map, out float heading)) return;
        transform.position = origin.ToLocal(map);
        origin.CheckShift();
        Place(origin.ToLocal(map), heading);
    }

    // For tests, or an AI driver later.
    public void SetControls(float go, float turn, bool brake) { testControl = true; gas = go; steer = turn; handbrake = brake; }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        if (!testControl)
        {
            gas = Mathf.Clamp(Axis(Key.W, Key.S) + Axis(Key.UpArrow, Key.DownArrow), -1f, 1f);
            float want = Mathf.Clamp(Axis(Key.D, Key.A) + Axis(Key.RightArrow, Key.LeftArrow), -1f, 1f);
            steer = Mathf.MoveTowards(steer, want, dt * 4f);
            handbrake = Held(Key.Space);
            if (Keyboard.current != null && Keyboard.current[Key.F].wasPressedThisFrame) Place(transform.position, transform.eulerAngles.y);
            if (parts && !VehicleSelect.Instance.IsOpen && !WeatherMenu.IsOpen && !GameFlow.Covering) GearKeys();
        }

        SampleGround();
        float water = Terrain.WaterLevel(transform.position);
        wet = Mathf.Clamp01((water + 0.3f - transform.position.y) / 1.2f);
        Notice = transform.up.y < 0.3f && Speed < 3f ? "Press F to flip upright" : wet > 0.6f ? "Too deep! Reverse out, or press R" : parts ? gearbox.Notice : null;
        if (invincible && transform.position.y < water - 1.5f) { BackToLand(); return; }
        if (transform.position.y < water - 3f) { VehicleSelect.Instance.Open(tracked ? "Your tank sank." : "Your car sank."); return; }

        if (parts)
        {
            gearbox.Pedals(gas, ForwardSpeed, wheelRadius, out gasPedal, out brakePedal);
            engine = Mathf.Clamp(gearbox.Drive(dt, gasPedal, ForwardSpeed, wheelRadius), -maxDrive, maxDrive);
        }
        int steps = Mathf.CeilToInt(dt / 0.004f);
        for (int i = 0; i < steps; i++) Step(dt / steps);
        DistanceTravelled += Speed * dt;
        MoveWheels(dt);
    }

    public bool Shift(int gear) => gearbox.Shift(gear, ForwardSpeed, wheelRadius);

    void GearKeys()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb[Key.Digit0].wasPressedThisFrame) Shift(0);
        for (int i = 0; i < 7; i++) if (kb[Key.Digit1 + i].wasPressedThisFrame) Shift(i == 6 ? -1 : i + 1);
        if (kb[Key.E].wasPressedThisFrame) Shift(gearbox.Gear + 1);
        if (kb[Key.Q].wasPressedThisFrame) Shift(gearbox.Gear - 1);
        if (kb[Key.G].wasPressedThisFrame) gearbox.automatic = !gearbox.automatic;
    }

    // For drawing tracks: how far a wheel hangs down, and how fast a track runs.
    public override void BuildForPicture()
    {
        for (int i = 0; i < 4; i++)
        {
            squash[i] = springTravel * 0.4f;
            if (wheels[i]) wheels[i].localPosition = Hub(i) + Vector3.down * (springTravel * 0.6f);
            if (parts && parts.brakes[i]) parts.brakes[i].localPosition = wheels[i].localPosition;
        }
        var t = GetComponent<TankTracks>();
        if (t) t.Pose(0f);
    }

    public float Hang(int i) => springTravel - Mathf.Min(squash[i], springTravel);
    public float TrackSpeed(float x) => Vector3.Dot(Velocity + Vector3.Cross(spin, transform.right * x), transform.forward);

    Vector3 Hub(int i) => new Vector3(i % 2 == 0 ? -trackHalf : trackHalf, hubHeight, i < 2 ? axleFront : axleRear);

    // Once per frame is enough; each spot is treated as a small flat surface.
    void SampleGround()
    {
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = transform.TransformPoint(Hub(i));
            p.y = GroundSampler.Sample(p, out groundNormal[i]);
            groundPoint[i] = p;
        }
        for (int i = 0; i < 8; i++)
        {
            corners[i] = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.35f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
            corners[i].Scale(size);
            Vector3 p = transform.TransformPoint(corners[i]);
            p.y = GroundSampler.Sample(p, out cornerNormal[i]);
            cornerGround[i] = p;
        }
        for (int i = 0; i < Feelers; i++)
        {
            // Around the body: both ends, then halfway along each side
            feeler[i] = i < 6 ? new Vector3((i % 3 - 1) * 0.5f * size.x, 0f, (i < 3 ? 0.5f : -0.5f) * size.z)
                              : new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * size.x, 0f, (i < 8 ? 0.2f : -0.2f) * size.z);
            atWall[i] = Solids.Wall(transform.TransformPoint(feeler[i]), out wallPoint[i], out wallNormal[i]);
        }
    }

    void Step(float dt)
    {
        Quaternion rot = transform.rotation;
        Vector3 pos = transform.position, up = rot * Vector3.up;
        Vector3 force = Physics.gravity * mass, torque = Vector3.zero;
        float forward = Vector3.Dot(Velocity, rot * Vector3.forward);
        Vector3 trackTurn = tracked ? up * (steer * pivotSpeed * Mathf.Deg2Rad * Mathf.Lerp(1f, 0.55f, Mathf.Abs(forward) / 15f)) : Vector3.zero;
        float limit = Mathf.Lerp(33f, 4f, Mathf.Clamp01(Mathf.Abs(forward) / 45f));      // less steering at speed

        // Engine or brakes
        float grip = this.grip * (WorldWeather.Instance ? WorldWeather.Instance.Grip : 1f);
        bool braking = gas != 0f && forward * gas < -1f;
        float top = (gas > 0 ? topSpeedKmh : 40f) / 3.6f;
        float drive = braking ? 0f : gas * Mathf.Min(maxDrive, power / Mathf.Max(Mathf.Abs(forward), 4f));
        drive *= Mathf.Clamp01((top - Mathf.Abs(forward)) / 3f);
        if (parts) { braking = brakePedal > 0f; drive = engine; }
        drive *= 1f - wet;

        WheelsOnGround = 0;
        for (int i = 0; i < 4; i++)
        {
            squash[i] = 0f;
            Vector3 hub = pos + rot * Hub(i);
            float facing = Vector3.Dot(up, groundNormal[i]);
            if (facing < 0.25f) continue;
            float gap = Vector3.Dot(hub - groundPoint[i], groundNormal[i]) / facing;
            float press = springTravel + wheelRadius - gap;
            if (press <= 0f) continue;
            WheelsOnGround++;
            squash[i] = Mathf.Min(press, springTravel + 0.1f);

            Vector3 contact = hub - up * gap, arm = contact - pos;
            Vector3 v = Velocity + Vector3.Cross(spin, arm);
            float stiff = mass * 9.81f / 4f / (springTravel * 0.4f);
            float load = stiff * press - mass * 1.9f * Vector3.Dot(v, up);
            if (press > springTravel) load += stiff * 5f * (press - springTravel);       // bump stop
            load = Mathf.Clamp(load, 0f, mass * 40f);
            Vector3 n = groundNormal[i];

            if (tracked) v -= Vector3.Cross(trackTurn, arm);          // the tracks want to turn the tank this fast
            Quaternion turned = i < 2 && !tracked ? rot * Quaternion.Euler(0, steer * limit, 0) : rot;
            Vector3 ahead = Vector3.ProjectOnPlane(turned * Vector3.forward, n).normalized;
            Vector3 sideways = Vector3.Cross(n, ahead);
            float vAhead = Vector3.Dot(v, ahead), vSide = Vector3.Dot(v, sideways);

            float along = drive / 4f;
            if (braking || (handbrake && i >= 2) || (gas == 0f && Mathf.Abs(forward) < 1.5f))
                along = Mathf.Clamp(-vAhead * mass * 12f, -load * grip, load * grip);
            else along -= vAhead * rolling + Mathf.Clamp(vAhead, -1f, 1f) * load * 0.02f;    // rolling drag
            float across = -vSide * mass * 12f * (handbrake && i >= 2 ? 0.25f : 1f);
            Vector2 tyre = Vector2.ClampMagnitude(new Vector2(along, across), load * grip);   // tyres can only hold so much

            Vector3 friction = ahead * tyre.x + sideways * tyre.y;
            force += n * load + friction;
            torque += Vector3.Cross(arm, n * load) + Vector3.Cross(arm - up * Vector3.Dot(arm, up) * 0.6f, friction);   // 0.6: harder to tip over
        }

        // Body touching the ground
        for (int i = 0; i < 8; i++)
        {
            Vector3 arm = rot * corners[i];
            float deep = Vector3.Dot(cornerGround[i] - (pos + arm), cornerNormal[i]);
            if (deep <= 0f) continue;
            Vector3 v = Velocity + Vector3.Cross(spin, arm);
            float load = Mathf.Clamp(mass * 120f * Mathf.Min(deep, 0.5f) - mass * 4f * Vector3.Dot(v, cornerNormal[i]), 0f, mass * 60f);
            Vector3 slide = Vector3.ProjectOnPlane(v, cornerNormal[i]);
            Vector3 f = cornerNormal[i] * load + Vector3.ClampMagnitude(-slide * mass * 4f, load * 0.6f);
            force += f;
            torque += Vector3.Cross(arm, f);
        }

        // Walls of buildings
        for (int i = 0; i < Feelers; i++)
        {
            if (!atWall[i]) continue;
            Vector3 arm = rot * feeler[i];
            float deep = Vector3.Dot(wallPoint[i] - (pos + arm), wallNormal[i]);
            if (deep <= 0f) continue;
            Vector3 v = Velocity + Vector3.Cross(spin, arm);
            float load = Mathf.Clamp(mass * 90f * Mathf.Min(deep, 1f) - mass * 8f * Vector3.Dot(v, wallNormal[i]), 0f, mass * 150f);
            Vector3 f = wallNormal[i] * load + Vector3.ClampMagnitude(-Vector3.ProjectOnPlane(v, wallNormal[i]) * mass * 2f, load * 0.3f);
            force += f;
            torque += Vector3.Cross(new Vector3(arm.x, arm.y * 0.3f, arm.z), f);
        }

        force -= Velocity * (0.6f * Speed + wet * mass * 0.8f);       // air and water drag
        if (wet > 0f) force += Vector3.up * (mass * 9.81f * 0.4f * wet);

        Velocity += force / mass * dt;
        Vector3 t = Quaternion.Inverse(rot) * torque;
        float a = size.x * size.x, b = size.y * size.y, c = size.z * size.z;
        t = new Vector3(t.x / (mass * (b + c) / 12f), t.y / (mass * (a + c) / 12f), t.z / (mass * (a + b) / 8f));
        spin += rot * t * dt;
        spin = Vector3.ClampMagnitude(spin * (1f - 0.4f * dt), 8f);

        float angle = spin.magnitude;
        if (angle > 1e-5f) rot = (Quaternion.AngleAxis(angle * dt * Mathf.Rad2Deg, spin / angle) * rot).normalized;
        transform.SetPositionAndRotation(pos + Velocity * dt, rot);
    }

    void MoveWheels(float dt)
    {
        float limit = Mathf.Lerp(33f, 4f, Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / 45f));
        for (int i = 0; i < 4; i++)
        {
            if (!wheels[i]) continue;
            wheelTurn[i] = (wheelTurn[i] + ForwardSpeed / wheelRadius * Mathf.Rad2Deg * dt) % 360f;
            wheels[i].localPosition = Hub(i) + Vector3.down * (springTravel - Mathf.Min(squash[i], springTravel));
            wheels[i].localRotation = Quaternion.Euler(0, i < 2 ? steer * limit : 0, 0) * Quaternion.Euler(wheelTurn[i], 0, 0);
            if (parts) parts.SetWheel(i, wheels[i].localPosition, i < 2 ? steer * limit : 0f, wheelTurn[i]);
        }
        if (parts) parts.Pose(dt, steer * limit, gearbox.Gear, gearbox.Rpm, ForwardSpeed, gasPedal, brakePedal, gearbox.Clutch, handbrake);
    }
}
