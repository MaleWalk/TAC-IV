using UnityEngine;

namespace SportsCars
{
    // Drives the car on any ground with colliders. Put the SportsCar prefab in a scene and press Play.
    // W/S gas and brake, A/D steer, 1-6 and R gears, 0 neutral, E/Q one gear up/down, G automatic, Space handbrake, F flip upright.
    [RequireComponent(typeof(Rigidbody))]
    public class SportsCarDrive : MonoBehaviour
    {
        public SportsCarParts parts;
        public SportsCarGearbox gearbox = new SportsCarGearbox();
        public bool readKeyboard = true, showHud = true;
        public LayerMask ground = ~0;

        [Header("Handling")]
        public float maxDrive = 15000f;                 // newtons
        public float grip = 1.25f, springTravel = 0.22f;
        public float axleFront = 1.4f, axleRear = -1.35f, trackHalf = 0.82f, wheelRadius = 0.36f, hubHeight = -0.09f;
        public float maxSteer = 33f;

        // Inputs, -1 to 1. Set these yourself with readKeyboard off.
        [System.NonSerialized] public float go, turn;
        [System.NonSerialized] public bool handbrake;

        public float Speed => Vector3.Dot(Body.linearVelocity, transform.forward);      // metres per second
        public int WheelsOnGround { get; private set; }
        Rigidbody Body => body ? body : body = GetComponent<Rigidbody>();

        Rigidbody body;
        float steer, gas, brake, drive;
        readonly float[] squash = new float[4], roll = new float[4];
        readonly RaycastHit[] hits = new RaycastHit[8];
        GUIStyle style;

        float Limit => Mathf.Lerp(maxSteer, 4f, Mathf.Clamp01(Mathf.Abs(Speed) / 45f));     // less steering at speed
        Vector3 Hub(int i) => new Vector3(i % 2 == 0 ? -trackHalf : trackHalf, hubHeight, i < 2 ? axleFront : axleRear);

        void Awake() { Body.centerOfMass = new Vector3(0, -0.25f, 0.02f); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (readKeyboard)
            {
                go = SportsCarInput.Go;
                turn = SportsCarInput.Turn;
                handbrake = SportsCarInput.Handbrake;
                if (SportsCarInput.Gear(out int g)) Shift(g);
                if (SportsCarInput.Up) Shift(gearbox.Gear + 1);
                if (SportsCarInput.Down) Shift(gearbox.Gear - 1);
                if (SportsCarInput.Mode) gearbox.automatic = !gearbox.automatic;
                if (SportsCarInput.Flip) Flip();
            }
            steer = Mathf.MoveTowards(steer, Mathf.Clamp(turn, -1f, 1f), dt * 4f);
            for (int i = 0; i < 4 && parts; i++)
            {
                roll[i] = (roll[i] + Speed / wheelRadius * Mathf.Rad2Deg * dt) % 360f;
                parts.SetWheel(i, Hub(i) + Vector3.down * (springTravel - Mathf.Min(squash[i], springTravel)), i < 2 ? steer * Limit : 0f, roll[i]);
            }
            if (parts) parts.Pose(dt, steer * Limit, gearbox.Gear, gearbox.Rpm, Speed, gas, brake, gearbox.Clutch, handbrake);
        }

        public bool Shift(int gear) => gearbox.Shift(gear, Speed, wheelRadius);

        public void Flip()
        {
            Body.position += Vector3.up;
            Body.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime, forward = Speed, mass = Body.mass;
            gearbox.Pedals(Mathf.Clamp(go, -1f, 1f), forward, wheelRadius, out gas, out brake);
            drive = Mathf.Clamp(gearbox.Drive(dt, gas, forward, wheelRadius), -maxDrive, maxDrive);
            Vector3 up = transform.up;
            WheelsOnGround = 0;
            for (int i = 0; i < 4; i++)
            {
                squash[i] = 0f;
                Vector3 hub = transform.TransformPoint(Hub(i));
                if (!Ground(hub + up * 0.25f, -up, springTravel + wheelRadius + 0.25f, out RaycastHit hit)) continue;
                float press = springTravel + wheelRadius + 0.25f - hit.distance;
                WheelsOnGround++;
                squash[i] = press;
                Vector3 n = hit.normal, v = Body.GetPointVelocity(hit.point);
                float stiff = mass * 9.81f / 4f / (springTravel * 0.4f);
                float load = stiff * press - mass * 1.9f * Vector3.Dot(v, up);
                if (press > springTravel) load += stiff * 4f * (press - springTravel);          // bump stop
                load = Mathf.Clamp(load, 0f, mass * 40f);

                Quaternion turned = i < 2 ? transform.rotation * Quaternion.Euler(0, steer * Limit, 0) : transform.rotation;
                Vector3 ahead = Vector3.ProjectOnPlane(turned * Vector3.forward, n).normalized, side = Vector3.Cross(n, ahead);
                float vAhead = Vector3.Dot(v, ahead), vSide = Vector3.Dot(v, side);
                bool locked = handbrake && i >= 2, parked = go == 0f && Mathf.Abs(forward) < 1f;
                float along;
                if (brake > 0f || locked || parked) along = Mathf.Clamp(-vAhead * mass * 10f, -load * grip, load * grip) * (locked || parked ? 1f : brake);
                else along = drive / 4f - vAhead * 4f - Mathf.Clamp(vAhead, -1f, 1f) * load * 0.02f;
                float across = -vSide * mass * 10f * (locked ? 0.25f : 1f);
                Vector2 tyre = Vector2.ClampMagnitude(new Vector2(along, across), load * grip);  // tyres can only hold so much
                Vector3 arm = hit.point - Body.worldCenterOfMass;
                Body.AddForceAtPosition(n * load, hit.point);
                Body.AddForceAtPosition(ahead * tyre.x + side * tyre.y, hit.point - up * (Vector3.Dot(arm, up) * 0.6f));    // harder to tip over
            }
            Body.AddForce(-Body.linearVelocity * (0.6f * Body.linearVelocity.magnitude));       // air
        }

        bool Ground(Vector3 from, Vector3 dir, float length, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(from, dir, hits, length, ground, QueryTriggerInteraction.Ignore);
            best = default;
            bool any = false;
            for (int i = 0; i < n; i++)
                if (hits[i].rigidbody != Body && (!any || hits[i].distance < best.distance)) { best = hits[i]; any = true; }
            return any;
        }

        void OnGUI()
        {
            if (!showHud) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 18 };
            GUI.Label(new Rect(20, 20, 700, 130), $"{Mathf.Abs(Speed) * 3.6f:0} km/h    gear {gearbox.GearName} ({(gearbox.automatic ? "automatic" : "manual")})    {gearbox.Rpm:0} rpm\n" +
                "W/S gas, brake   A/D steer   1-6, R gears   0 neutral   E/Q up, down   G automatic   Space handbrake   C view\n" + gearbox.Notice, style);
        }
    }
}
