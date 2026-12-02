using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// The player on foot. WASD move, mouse look, Shift run, Ctrl crouch, Space jump, left mouse fire, right mouse aim,
// 1-4 weapons, R reload, C first/third person.
public class Soldier : Vehicle
{
    const float Radius = 0.35f;
    public float lookSpeed = 0.08f;

    SoldierModel model;
    readonly Transform[] held = new Transform[4];          // guns seen in first person
    readonly Trigger[] triggers = { new Trigger(Weapon.Rifle), new Trigger(Weapon.MachineGun), new Trigger(Weapon.Sniper), new Trigger(Weapon.Rocket) };
    int weapon;
    float yaw, pitch, kick, crouch, fall, aim, hurtAt = -99f;
    bool firstPerson = true;
    bool onGround, testControl, testFire;
    Vector3 testMove;
    float groundHeight;

    public Trigger Trigger => triggers[weapon];
    public bool Aiming => aim > 0.5f;
    public float Yaw => yaw;
    public float SinceHurt => Time.time - hurtAt;

    public override Vector3 AimAt => transform.position + Vector3.up * (Tall * 0.7f);
    float Tall => Mathf.Lerp(1.75f, 1.2f, crouch);
    Vector3 Eye => transform.position + Vector3.up * (Tall - 0.12f);

    public override string Controls => "WASD: move    Shift: run    Ctrl: crouch    Space: jump    Left mouse: fire    Right mouse: aim    1-4: weapon    R: reload    Esc: menu    C: first/third person";
    public override string MapLabel => "Map: 524 km x 524 km";
    public override string HudText =>
        $"{Trigger.weapon.name}   {(Trigger.Reloading ? "reloading..." : $"{Trigger.rounds} / {Trigger.weapon.magazine}")}\n" +
        $"Speed  {new Vector2(Velocity.x, Velocity.z).magnitude * 3.6f:0} km/h\n" +
        $"Height above sea  {transform.position.y - SeaLevel:0} m\n" +
        $"Heading  {(Mathf.RoundToInt(yaw + 359f) % 360 + 360) % 360 + 1:000}°";

    void Build()
    {
        if (model != null) return;
        var b = Battle.Instance;
        model = new SoldierModel(transform, b.friendCloth, b.skin, b.gear, 0);
        for (int i = 0; i < 4; i++)
        {
            held[i] = new GameObject("Held gun").transform;
            held[i].SetParent(transform, false);
            SoldierModel.MakeGun(held[i], b.gear, i);
            foreach (var r in held[i].GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            held[i].gameObject.SetActive(false);
        }
    }

    public override bool FindSpawn(double3 near, out double3 map, out float heading)
    {
        // By a road if there is one, a few steps off the tarmac
        if (Solids.NearestRoad(near, 15000f, out map, out heading))
        {
            float a = math.radians(heading + 90f);
            for (int k = 1; k < 12; k++)
            {
                double2 q = map.xz + new double2(math.sin(a), math.cos(a)) * (k * 2.5);
                if (Towns.RoadEdge(q.x, q.y) < 3f || Towns.NearBuilding(q.x, q.y, 2f) || Rivers.BankDistance(q.x, q.y, out _) < 5f) continue;
                map = new double3(q.x, 0, q.y);
                break;
            }
            return true;
        }
        heading = 0f;
        var s = Terrain.settings;
        return Search(near, 60f, 120000f, (x, z) =>
        {
            float h = MapHeight(x, z);
            return h > s.seaLevel + 4f && math.abs(MapHeight(x + 4, z) - h) < 1.5f && math.abs(MapHeight(x, z + 4) - h) < 1.5f && Rivers.BankDistance(x, z, out _) > 8f;
        }, out map);
    }

    public override void Place(Vector3 p, float heading)
    {
        Build();
        p.y = GroundSampler.Sample(p + Vector3.up * 2f, out _);
        transform.SetPositionAndRotation(p, Quaternion.Euler(0, heading, 0));
        yaw = heading; pitch = kick = crouch = fall = aim = 0f;
        Velocity = Vector3.zero;
        hurtAt = -99f;
        Notice = null;
        foreach (var t in triggers) { t.rounds = t.weapon.magazine; t.reloadUntil = 0f; }
    }

    void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (Guns.Instance && Guns.Instance.cam) Guns.Instance.cam.fieldOfView = 60f;
    }

    public override void Hurt(float damage, int fromTeam)
    {
        if (fromTeam == 2) hurtAt = Time.time;
        base.Hurt(damage, fromTeam);
    }

    public override bool HitBy(Vector3 from, Vector3 d, out float t) => Guns.Body(from, d, transform.position, Tall, 0.32f, out t);
    public override Vector3 HitBoxPoint(Vector3 p)
    {
        Vector3 q = transform.position;
        q.y = Mathf.Clamp(p.y, q.y, q.y + Tall);
        return q;
    }

    // For tests.
    public void SetControls(Vector3 move, float turn, float look, bool fire) { testControl = true; testMove = move; yaw = turn; pitch = look; testFire = fire; }
    public void SetWeapon(int i) { if (i != weapon) weapon = i; }

    void Update()
    {
        bool free = VehicleSelect.Instance.IsOpen || WeatherMenu.IsOpen || GameFlow.Covering;
        Cursor.lockState = free || testControl ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free || testControl;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        Vector3 move = testControl ? testMove : new Vector3(Axis(Key.D, Key.A), 0, Axis(Key.W, Key.S));
        bool run = !testControl && Held(Key.LeftShift) && move.z > 0f, down = !testControl && (Held(Key.LeftCtrl) || Held(Key.RightCtrl)), jump = !testControl && Held(Key.Space);
        var mouse = Mouse.current; var kb = Keyboard.current;
        bool fire = testFire, aimNow = false;
        if (!testControl && !free && mouse != null)
        {
            Vector2 d = mouse.delta.ReadValue() * lookSpeed * GameSettings.MouseSpeed * Mathf.Lerp(1f, 1f / Trigger.weapon.zoom, aim);
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y * GameSettings.UpDown, -85f, 85f);
            fire = Trigger.weapon.automatic ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame;
            aimNow = mouse.rightButton.isPressed;
        }
        if (!testControl && !free && kb != null)
        {
            for (int i = 0; i < 4; i++) if (kb[Key.Digit1 + i].wasPressedThisFrame) SetWeapon(i);
            if (kb[Key.R].wasPressedThisFrame) Trigger.Reload();
        }
        aim = Mathf.MoveTowards(aim, aimNow ? 1f : 0f, dt * 6f);
        crouch = Mathf.MoveTowards(crouch, down ? 1f : 0f, dt * 5f);
        kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-dt * 7f));

        Walk(move, run, jump, dt);
        transform.rotation = Quaternion.Euler(0, yaw, 0);
        Vector3 flat = new Vector3(Velocity.x, 0, Velocity.z);
        model.Pose(dt, Vector3.Dot(flat, transform.forward) + Mathf.Abs(Vector3.Dot(flat, transform.right)) * 0.7f, crouch > 0.5f, pitch);
        DistanceTravelled += flat.magnitude * dt;
        if (SinceHurt > 6f) Heal(8f * dt);

        if (fire && !(run && flat.magnitude > 5f))
        {
            Vector3 dir = Quaternion.Euler(pitch - kick, yaw, 0) * Vector3.forward, from = Eye;
            if (!firstPerson)
            {
                var c = Guns.Instance.cam.transform;
                dir = (Guns.LookPoint(c.position + c.forward * 3.5f, c.forward) - from).normalized;
            }
            Vector3 muzzle = firstPerson ? from + dir * 0.8f + transform.right * (0.12f * (1f - aim)) - Vector3.up * 0.1f : model.Muzzle;
            float spread = (flat.magnitude > 1f ? 1f : 0f) + (aim > 0.5f ? 0f : 0.5f) - (crouch > 0.5f ? 0.15f : 0f);
            int n = Trigger.Pull(from, dir, Vector3.zero, 1, this, muzzle, Mathf.Max(0f, spread));
            if (n > 0)
            {
                kick = Mathf.Min(kick + Trigger.weapon.kick * n, 6f);
                pitch = Mathf.Max(-85f, pitch - Trigger.weapon.kick * 0.12f * n);
                yaw += UnityEngine.Random.Range(-0.1f, 0.1f) * Trigger.weapon.kick;
            }
        }
    }

    void Walk(Vector3 move, bool run, bool jump, float dt)
    {
        Vector3 p = transform.position;
        float ground = GroundSampler.Sample(p + Vector3.up * 0.6f, out Vector3 n);
        float water = Terrain.WaterLevel(p), depth = water - ground;
        bool swim = depth > 1.3f && p.y < water - 1.1f;
        float speed = swim ? 1.6f : crouch > 0.5f ? 1.8f : run ? 6.2f : 3.6f;
        if (aim > 0.5f) speed = Mathf.Min(speed, 1.8f);
        Vector3 want = Quaternion.Euler(0, yaw, 0) * Vector3.ClampMagnitude(move, 1f) * speed;
        // Uphill is slower, and cliffs can't be climbed
        float up = -Vector3.Dot(new Vector3(n.x, 0, n.z), want.normalized);
        if (onGround && up > 0f) want *= n.y < 0.62f ? 0f : Mathf.Clamp01(1.15f - up * 0.9f);
        if (onGround && n.y < 0.5f) want += new Vector3(n.x, 0, n.z) * 5f;
        Vector3 flat = Vector3.Lerp(new Vector3(Velocity.x, 0, Velocity.z), want, 1f - Mathf.Exp(-dt * (onGround ? 12f : 2f)));

        p += flat * dt;
        for (int i = 0; i < 2; i++)                                           // slide along walls
        {
            double3 m = FloatingOrigin.Instance.ToMap(p);
            int b = Towns.FindBuilding(m.x, m.z, Radius, out float2 local);
            if (b < 0) break;
            Building w = Towns.GetBuilding(b);
            if (p.y > w.ground + w.height - 0.3f) break;
            float2 room = w.half + Radius - math.abs(local), side = new float2(w.axis.y, -w.axis.x);
            float2 push = room.x < room.y ? side * (math.sign(local.x) * room.x) : w.axis * (math.sign(local.y) * room.y);
            p += new Vector3(push.x, 0, push.y);
        }

        ground = GroundSampler.Sample(new Vector3(p.x, p.y + 0.6f, p.z), out n);
        if (swim)
        {
            fall = 0f;
            onGround = false;
            p.y = Mathf.Lerp(p.y, water - 1.35f, 1f - Mathf.Exp(-dt * 3f));
        }
        else if (onGround && jump) { fall = 4.2f; onGround = false; p.y += 0.05f; }
        else if (onGround && p.y - ground < 0.45f) { p.y = ground; fall = 0f; }
        else
        {
            onGround = false;
            fall -= 9.81f * dt;
            p.y += fall * dt;
        }
        if (p.y <= ground)
        {
            if (fall < -11f) Hurt((-fall - 11f) * 12f, 0);                    // hard landing
            p.y = ground;
            fall = 0f;
            onGround = true;
        }
        Velocity = new Vector3(flat.x, fall, flat.z);
        transform.position = p;
    }

    public override bool DriveCamera(Camera cam, bool otherView)
    {
        if (model == null) return false;
        firstPerson = !otherView;
        Quaternion look = Quaternion.Euler(pitch - kick, yaw, 0);
        bool scoped = firstPerson && weapon == 2 && aim > 0.7f;
        cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(30f * Mathf.Deg2Rad) / Mathf.Lerp(1f, Trigger.weapon.zoom, aim)) * Mathf.Rad2Deg;
        model.Show(!firstPerson);
        for (int i = 0; i < 4; i++)
        {
            bool on = firstPerson && i == weapon && !scoped;
            if (held[i].gameObject.activeSelf != on) held[i].gameObject.SetActive(on);
        }
        Vector3 eye = Eye;
        if (firstPerson)
        {
            cam.transform.SetPositionAndRotation(eye, look);
            float bob = Mathf.Sin((float)DistanceTravelled * 2.4f) * Mathf.Clamp01(new Vector2(Velocity.x, Velocity.z).magnitude / 4f);
            float lower = Trigger.Reloading ? 0.18f : 0f;
            Vector3 offset = Vector3.Lerp(new Vector3(0.20f, -0.26f, 0.48f), new Vector3(0f, -0.185f, 0.42f), aim) + new Vector3(bob * 0.008f, Mathf.Abs(bob) * -0.01f - lower, -kick * 0.02f);
            if (weapon == 3) offset += new Vector3(0.06f, -0.12f, 0.55f);
            held[weapon].SetPositionAndRotation(eye + look * offset, look);
            return true;
        }
        Vector3 pivot = eye + look * new Vector3(0.55f, 0.15f, 0f);
        float back = Mathf.Lerp(3.0f, 1.5f, aim);
        while (back > 0.4f && Solids.Wall(pivot - look * Vector3.forward * back, out _, out _)) back -= 0.3f;
        Vector3 p = pivot - look * Vector3.forward * back;
        p.y = Mathf.Max(p.y, Terrain.SurfaceHeight(p) + 0.35f);
        cam.transform.SetPositionAndRotation(p, look);
        return true;
    }
}
