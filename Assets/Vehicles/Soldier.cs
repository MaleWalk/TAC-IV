using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// The player on foot. WASD move, mouse look, Shift run, Ctrl crouch, Space jump, left mouse fire, right mouse aim,
// 1-4 weapons, R reload, scroll sniper zoom, C first/third person.
public class Soldier : Vehicle
{
    const float Radius = 0.35f;
    public float lookSpeed = 0.08f;

    SoldierModel model;
    readonly GunModel[] held = new GunModel[4];            // guns seen in first person
    ArmModel armL, armR;
    Transform hands;
    readonly Trigger[] triggers = { new Trigger(Weapon.Rifle), new Trigger(Weapon.MachineGun), new Trigger(Weapon.Sniper), new Trigger(Weapon.Rocket) };
    int weapon;
    float yaw, pitch, kick, crouch, fall, aim, hurtAt = -99f;
    float drawn = 1f, sprint, scopeZoom = 8f, breath = 1f, bob, lastProgress = -1f, sway;
    Vector3 lag;                                           // the gun trails a little behind the view
    Vector3 gunAt; Quaternion gunTurn = Quaternion.identity;
    const float DrawTime = 0.4f, Near = 0.04f, FarNear = 0.3f;
    static readonly float[] EyeAway = { 0.30f, 0.15f, 0.12f, 0.15f };
    static readonly float[] Jump = { 0.035f, 0.035f, 0.09f, 0.12f };
    bool firstPerson = true;
    bool onGround, testControl, testFire, testAim;
    Vector3 testMove;
    float groundHeight;

    public Trigger Trigger => triggers[weapon];
    public Trigger Slot(int i) => triggers[i];
    public bool Aiming => aim > 0.5f;
    public float AimAmount => aim;
    public int WeaponIndex => weapon;
    public bool FirstPerson => firstPerson;
    public bool Scoped => firstPerson && weapon >= 2 && aim > 0.8f;        // looking through glass
    public float Zoom => weapon == 2 ? scopeZoom : Trigger.weapon.zoom;
    public bool Sprinting => sprint > 0.4f;
    public float Breath => breath;
    // Half the size of the cone bullets can fly into, degrees.
    public float Spread => Trigger.weapon.spread * 0.7f + Extra * 0.7f;
    float Extra => Mathf.Max(0f, (new Vector2(Velocity.x, Velocity.z).magnitude > 1f ? 1f : 0f) + (aim > 0.5f ? 0f : 0.5f) - (crouch > 0.5f ? 0.15f : 0f));
    public float Yaw => yaw;
    public bool Crouched => crouch > 0.5f;
    public float SinceHurt => Time.time - hurtAt;

    public override Vector3 AimAt => transform.position + Vector3.up * (Tall * 0.7f);
    float Tall => Mathf.Lerp(1.75f, 1.2f, crouch);
    Vector3 Eye => transform.position + Vector3.up * (Tall - 0.12f);

    public override string Controls => "WASD: move    Shift: run    Ctrl: crouch    Space: jump    Left mouse: fire    Right mouse: aim    1-4: weapon    R: reload    Esc: menu    C: first/third person";
    public override string MapLabel => "Map: 524 km x 524 km";
    public override string HudText =>
        $"{Trigger.weapon.name}   {(Trigger.Reloading ? "reloading..." : $"{Trigger.Rounds} / {Trigger.weapon.magazine}")}\n" +
        $"Speed  {new Vector2(Velocity.x, Velocity.z).magnitude * 3.6f:0} km/h\n" +
        $"Height above sea  {transform.position.y - SeaLevel:0} m\n" +
        $"Heading  {(Mathf.RoundToInt(yaw + 359f) % 360 + 360) % 360 + 1:000}°";

    void Build()
    {
        if (model != null) return;
        var b = Battle.Instance;
        model = new SoldierModel(transform, b.friendCloth, b.skin, b.gear, 0);
        hands = new GameObject("First person").transform;
        hands.SetParent(transform, false);
        for (int i = 0; i < 4; i++)
        {
            held[i] = new GunModel(hands, b.gear, i);
            held[i].NoShadows();
            held[i].root.gameObject.SetActive(false);
        }
        armL = new ArmModel(hands, b.friendCloth, b.gear, false, 0.36f, 0.34f, 0.115f);
        armR = new ArmModel(hands, b.friendCloth, b.gear, true, 0.36f, 0.34f, 0.115f);
        armL.NoShadows(); armR.NoShadows();
        armL.Show(false); armR.Show(false);
    }

    // So it can be drawn in the menu before it is ever used.
    public override void BuildForPicture() => Build();

    public override bool FindSpawn(double3 near, out double3 map, out float heading)
    {
        // By a road if there is one, a few steps off the tarmac
        if (Solids.NearestRoad(near, 15000f, out map, out heading))
        {
            float a = math.radians(heading + 90f);
            for (int k = 1; k < 12; k++)
            {
                double2 q = map.xz + new double2(math.sin(a), math.cos(a)) * (k * 2.5);
                if (Ground.RoadEdge(q.x, q.y) < 3f || Ground.Roof(q.x, q.y, 2f) >= 0 || Ground.Bank(q.x, q.y) < 5f) continue;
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
            return h > s.seaLevel + 4f && math.abs(MapHeight(x + 4, z) - h) < 1.5f && math.abs(MapHeight(x, z + 4) - h) < 1.5f && Ground.Bank(x, z) > 8f;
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
        foreach (var t in triggers) t.Reset();
        sprint = 0f; drawn = 1f; breath = 1f; scopeZoom = 8f; lag = Vector3.zero; lastProgress = -1f;
    }

    void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (Guns.Instance && Guns.Instance.cam) { Guns.Instance.cam.fieldOfView = 60f; Guns.Instance.cam.nearClipPlane = FarNear; }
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
    public void SetControls(Vector3 move, float turn, float look, bool fire, bool aim = false) { testAim = aim; testControl = true; testMove = move; yaw = turn; pitch = look; testFire = fire; }
    public void SetWeapon(int i)
    {
        if (i == weapon) return;
        Trigger.Cancel();
        weapon = i;
        drawn = 0f;
        lastProgress = -1f;
        if (Guns.Instance) Guns.Instance.Sound(4, Eye, 0.25f);
    }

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
        bool fire = testFire, aimNow = testControl && testAim;
        float turned = 0f, tilted = 0f;
        if (!testControl && !free && mouse != null)
        {
            Vector2 d = mouse.delta.ReadValue() * lookSpeed * GameSettings.MouseSpeed * Mathf.Lerp(1f, 1f / Zoom, aim);
            yaw += d.x;
            turned = d.x; tilted = -d.y;
            pitch = Mathf.Clamp(pitch - d.y * GameSettings.UpDown, -85f, 85f);
            fire = Trigger.weapon.automatic ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame;
            aimNow = mouse.rightButton.isPressed;
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f && weapon == 2 && aim > 0.5f) scopeZoom = Mathf.Clamp(scopeZoom * (scroll > 0f ? 1.2f : 1f / 1.2f), 4f, 12f);
        }
        if (!testControl && !free && kb != null)
        {
            for (int i = 0; i < 4; i++) if (kb[Key.Digit1 + i].wasPressedThisFrame) SetWeapon(i);
            if (kb[Key.R].wasPressedThisFrame) Trigger.Reload();
        }
        bool busy = Trigger.Reloading || drawn < 1f;
        if (aimNow) run = false;
        aim = Mathf.MoveTowards(aim, aimNow && !busy ? 1f : 0f, dt * (weapon == 2 || weapon == 3 ? 4f : 6f));
        drawn = Mathf.MoveTowards(drawn, 1f, dt / DrawTime);
        if (drawn >= 1f && Trigger.Rounds == 0) Trigger.Reload();
        Clicks();
        // Slow drift of a scope. Holding breath stops it for a while.
        bool steady = Scoped && !testControl && Held(Key.LeftShift) && breath > 0f;
        breath = Mathf.MoveTowards(breath, steady ? 0f : 1f, dt / (steady ? 5f : 3f));
        sway = Mathf.MoveTowards(sway, weapon == 2 && aim > 0.8f ? (steady ? 0.06f : crouch > 0.5f ? 0.45f : 1f) : 0f, dt * 2.5f);
        crouch = Mathf.MoveTowards(crouch, down ? 1f : 0f, dt * 5f);
        kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-dt * 7f));

        Walk(move, run, jump, dt);
        transform.rotation = Quaternion.Euler(0, yaw, 0);
        Vector3 flat = new Vector3(Velocity.x, 0, Velocity.z);
        model.Pose(dt, Vector3.Dot(flat, transform.forward) + Mathf.Abs(Vector3.Dot(flat, transform.right)) * 0.7f, crouch > 0.5f, pitch, Trigger.Progress, Trigger.SinceShot, Trigger.Rounds);
        sprint = Mathf.MoveTowards(sprint, run && flat.magnitude > 4.2f && !Trigger.Reloading ? 1f : 0f, dt * 5f);
        bob = Mathf.Lerp(bob, onGround ? Mathf.Clamp01(flat.magnitude / 4f) : 0f, 1f - Mathf.Exp(-dt * 8f));
        lag = Vector3.Lerp(lag + new Vector3(tilted, turned, 0f) * 0.35f, Vector3.zero, 1f - Mathf.Exp(-dt * 11f));
        lag = Vector3.ClampMagnitude(lag, 5f);
        DistanceTravelled += flat.magnitude * dt;
        if (SinceHurt > 6f) Heal(8f * dt);

        if (fire && drawn >= 1f && sprint < 0.3f)
        {
            Vector3 dir = Look * Vector3.forward, from = Eye;
            if (!firstPerson)
            {
                var c = Guns.Instance.cam.transform;
                dir = (Guns.LookPoint(c.position + c.forward * 3.5f, c.forward) - from).normalized;
            }
            var g = held[weapon];
            Vector3 muzzle = !firstPerson ? model.Muzzle : Scoped ? from + dir * 1.2f - Vector3.up * 0.12f : gunAt + gunTurn * g.Muzzle;
            if (firstPerson && weapon == 3) muzzle += dir * 0.2f;
            int n = Trigger.Pull(from, dir, Vector3.zero, 1, this, muzzle, Extra, !firstPerson ? 1f : Scoped ? 0f : Mathf.Lerp(0.4f, 0.12f, aim));
            if (n > 0)
            {
                kick = Mathf.Min(kick + Trigger.weapon.kick * n, 6f);
                pitch = Mathf.Max(-85f, pitch - Trigger.weapon.kick * 0.12f * n);
                yaw += UnityEngine.Random.Range(-0.1f, 0.1f) * Trigger.weapon.kick;
                if (weapon < 2) ThrowCase(1f);
                if (weapon == 3) Guns.Instance.Dust(from - dir * 1.0f, -dir, 1.6f, new Color(0.7f, 0.7f, 0.7f, 0.4f));      // blast out of the back
            }
        }
        if (weapon == 2 && caseOut && Trigger.SinceShot > 0.55f) { caseOut = false; ThrowCase(1.6f); }
        if (weapon == 2 && Trigger.SinceShot < 0.3f) caseOut = true;
    }

    bool caseOut;

    void ThrowCase(float size)
    {
        var g = held[weapon];
        Vector3 p = firstPerson ? gunAt + gunTurn * g.Eject : model.Eject;
        Quaternion t = firstPerson ? gunTurn : Look;
        if (!Scoped) Guns.Instance.Casing(p, t * new Vector3(2.4f, 1.6f, -0.3f) + Velocity, size);
    }

    void Clicks()
    {
        float now = Trigger.Progress;
        if (now >= 0f && lastProgress >= 0f)
            foreach (float at in GunModel.Clicks[weapon])
                if (lastProgress < at && now >= at) Guns.Instance.Sound(weapon == 1 || weapon == 3 ? 5 : 4, Eye, 0.5f);
        lastProgress = now;
        // Working the bolt
        if (weapon != 2 || now >= 0f) return;
        float s = Trigger.SinceShot, before = s - Time.deltaTime;
        if (before < 0.46f && s >= 0.46f || before < 0.84f && s >= 0.84f) Guns.Instance.Sound(4, Eye, 0.45f);
    }

    Quaternion Look => Quaternion.Euler(pitch - kick + sway * 0.10f * (Mathf.Sin(Time.time * 1.1f) + 0.5f * Mathf.Sin(Time.time * 2.3f)), yaw + sway * 0.10f * (Mathf.Sin(Time.time * 0.8f + 1f) + 0.4f * Mathf.Sin(Time.time * 1.9f)), 0);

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
            int b = Ground.Solid(m.x, m.y + 0.3, m.z, Radius);
            if (b < 0) break;
            Building w = Towns.GetBuilding(b);
            float2 off = (float2)(m.xz - (double2)w.pos), local = new float2(off.x * w.axis.y - off.y * w.axis.x, math.dot(off, w.axis));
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
        Quaternion look = Look;
        cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(30f * Mathf.Deg2Rad) / Mathf.Lerp(1f, Zoom, aim * aim)) * Mathf.Rad2Deg;
        cam.nearClipPlane = firstPerson ? Near : FarNear;
        model.SetWeapon(weapon);
        model.Show(!firstPerson);
        bool inHand = firstPerson && !Scoped;
        for (int i = 0; i < 4; i++)
        {
            bool on = inHand && i == weapon;
            if (held[i].root.gameObject.activeSelf != on) held[i].root.gameObject.SetActive(on);
        }
        armL.Show(inHand); armR.Show(inHand);
        Vector3 eye = Eye;
        if (firstPerson)
        {
            cam.transform.SetPositionAndRotation(eye, look);
            HoldGun(eye, look);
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

    // First-person gun and arms.
    void HoldGun(Vector3 eye, Quaternion look)
    {
        var g = held[weapon];
        var p = g.Animate(Trigger.Progress, Trigger.SinceShot, Trigger.Rounds);
        float a = aim * aim * (3f - 2f * aim), shot = Trigger.SinceShot, step = (float)DistanceTravelled * 2.4f;
        Vector3 hip = weapon == 3 ? new Vector3(0.16f, -0.20f, 0.40f) : new Vector3(0.15f, -0.21f, weapon == 1 ? 0.36f : 0.32f);
        Vector3 sights = new Vector3(-g.Sight.x, -g.Sight.y, EyeAway[weapon] - g.Sight.z);
        if (weapon == 3) sights.z = 0.25f;
        Vector3 at = Vector3.Lerp(hip, sights, a);
        Vector3 turn = Vector3.Lerp(new Vector3(0f, -1.5f, 0f), Vector3.zero, a);
        // Walking and breathing
        float loose = Mathf.Lerp(1f, 0.12f, a);
        at += new Vector3(Mathf.Sin(step) * 0.012f, -Mathf.Abs(Mathf.Cos(step)) * 0.012f, 0f) * (bob * loose);
        at.y += Mathf.Sin(Time.time * 1.6f) * 0.0025f * loose;
        turn += new Vector3(Mathf.Cos(step * 2f) * 0.8f, Mathf.Sin(step) * 1.2f, Mathf.Sin(step) * 1.2f) * (bob * loose);
        turn += new Vector3(lag.x, lag.y, lag.y * 0.5f) * (-loose);
        // Running: gun across the chest
        float run = sprint * sprint * (3f - 2f * sprint) * (1f - a);
        at += new Vector3(-0.03f, -0.05f, 0.00f) * run;
        turn += new Vector3(14f, -38f, 8f) * run;
        // Taking out another gun
        float down = (1f - drawn) * (1f - drawn);
        at += new Vector3(0.03f, -0.34f, -0.05f) * down;
        turn += new Vector3(38f, -8f, 0f) * down;
        // Recoil
        float jump = Jump[weapon] * Mathf.Exp(-shot * 13f) * Mathf.Clamp01(shot * 60f + 0.3f);
        at.z -= jump * Mathf.Lerp(1f, 0.6f, a);
        turn.x -= jump * Mathf.Lerp(90f, 12f, a);
        turn.z += Mathf.Sin(shot * 40f) * jump * 30f * (1f - a);
        // Reloading brings the gun closer to look at
        if (Trigger.Reloading) { float near = Mathf.Clamp01(Mathf.Min(Trigger.Progress, 1f - Trigger.Progress) * 8f); at += (weapon == 3 ? new Vector3(-0.02f, 0.03f, 0.08f) : new Vector3(-0.05f, weapon == 1 ? 0.06f : 0.10f, weapon == 1 ? 0.14f : 0.17f)) * near; }

        gunTurn = look * Quaternion.Euler(turn) * Quaternion.Euler(p.turn);
        gunAt = eye + look * (at + p.shift);
        g.root.SetPositionAndRotation(gunAt, gunTurn);
        armL.Reach(eye + look * new Vector3(-0.22f, -0.30f, 0.02f), gunAt + gunTurn * (p.left - GunModel.LeftTurn * GunModel.LeftPalm), look * new Vector3(-0.7f, -1f, 0f), gunTurn * GunModel.LeftTurn);
        armR.Reach(eye + look * new Vector3(0.24f, -0.32f, -0.04f), gunAt + gunTurn * (p.right - GunModel.RightTurn * GunModel.RightPalm), look * new Vector3(0.8f, -1f, 0f), gunTurn * GunModel.RightTurn);
    }
}
