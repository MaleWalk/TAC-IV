using Unity.Mathematics;
using UnityEngine;

// A computer-controlled soldier. Team 1 = player's side, team 2 = enemy.
public class Infantry : MonoBehaviour
{
    public int team;
    public float Health { get; private set; } = 100f;
    public bool Dead { get; private set; }
    public float Height => crouching ? 1.3f : 1.75f;
    public Vector3 Chest => transform.position + Vector3.up * (Height * 0.7f);
    Vector3 Eye => transform.position + Vector3.up * (Height - 0.15f);

    public Vector3 goal;                     // where the squad wants to be (Unity position, moved with the origin)
    public int weaponKind;
    SoldierModel model;
    Trigger trigger, rocket;
    Infantry target;
    Vehicle targetVehicle;
    bool seen, crouching;
    float think, burstUntil, nextBurst, facing, speed, diedAt, sideStep, stuck, detourUntil, detourTurn, seenFor, aimPitch, rocketUntil, takenOut;
    Vector3 fallDirection;

    // What the soldier knows. It can only shoot at what it has noticed.
    const float FieldOfView = 60f;           // degrees to each side that it sees well
    Component noticing;                      // soldier or vehicle it is starting to make out
    float notice, lastThought, lastSeenAt = -99f, knownUntil, lookTurn, nextLook, scare;
    Vector3 known;                           // where it thinks an enemy is
    bool checkedOut;                         // reached that place and found nobody
    // Aiming
    Vector3 guessVelocity, lastPosition;
    Vector2 aimOff;                          // degrees, new for each burst
    float follow = 0.2f, leadGuess = 1f, settled;

    float poseTime;
    static int made;
    readonly int turn = made++;              // so that not all of them move in the same frame

    public Vector3 Velocity { get; private set; }
    public float LastShot { get; set; } = -99f;
    public Component Target => target ? target : targetVehicle;
    // Has lost sight of the enemy but still remembers the place.
    public bool Searching => !seen && Time.time < knownUntil;

    public void SetUp(int team, int weapon, Battle b, float face)
    {
        this.team = team;
        weaponKind = weapon;
        facing = face;
        trigger = new Trigger(weapon == 1 ? Weapon.MachineGun : weapon == 2 ? Weapon.Sniper : Weapon.Rifle);
        if (weapon == 3) rocket = new Trigger(Weapon.Rocket);
        model = SoldierModel.Take(transform, team == 1 ? b.friendCloth : b.enemyCloth, b.skin, b.gear, weapon == 3 ? 0 : weapon);
        think = Time.time + UnityEngine.Random.value;
        goal = lastPosition = transform.position;
        lastThought = Time.time;
    }

    public bool Sees => seen && !Dead;

    // Off the field. The model is kept for the next soldier.
    public void Leave()
    {
        model?.GiveBack();
        model = null;
        Destroy(gameObject);
    }

    void OnEnable() => FloatingOrigin.Shifted += Shift;
    void OnDisable() => FloatingOrigin.Shifted -= Shift;
    void Shift(Vector3 d) { goal += d; known += d; lastPosition += d; }

    public void Hurt(float damage, int fromTeam, object by, Vector3 push)
    {
        if (Dead) return;
        Health -= damage;
        think = Mathf.Min(think, Time.time + 0.2f);
        scare = 1f;
        // Being hit gives away roughly where the shot came from
        if (fromTeam != team && by is Component c && c) Learn(Position(c), 0.2f);
        if (Health > 0f) return;
        Dead = true;
        diedAt = Time.time;
        fallDirection = push;
        Battle.Instance.Died(this, by);
    }

    public void Tick(float dt)
    {
        var cam = Guns.Instance.cam.transform.position;
        float away = Vector3.Distance(cam, transform.position);
        bool visible = away < Mathf.Min(WorldWeather.FogDistance, 1800f);
        model.Show(visible);
        if (Dead)
        {
            float t = Mathf.Clamp01((Time.time - diedAt) * 2.2f);
            model.root.localRotation = Quaternion.Euler(-85f * t * t, 0, 0);
            model.root.localPosition = Vector3.up * (0.12f * t);
            return;
        }
        if (Time.time > think) Think();

        Vector3 want = Vector3.zero;
        scare = Mathf.MoveTowards(scare, 0f, dt / 4f);
        bool fighting = seen && (target && !target.Dead || targetVehicle);
        bool blind = !fighting && Time.time < lastSeenAt + 2.5f && Time.time < knownUntil;      // keeps shooting at the last place for a moment
        if (fighting || blind)
        {
            Vector3 aim = fighting ? AimPoint() : known;
            if (fighting) Track(dt);
            Vector3 flat = aim - transform.position; flat.y = 0f;
            Turn(flat, dt, 260f);
            aimPitch = -Mathf.Atan2(aim.y - Eye.y, Mathf.Max(flat.magnitude, 1f)) * Mathf.Rad2Deg;
            crouching = scare > 0.5f || sideStep == 0f && flat.magnitude > 25f;
            want = Quaternion.Euler(0, facing, 0) * Vector3.right * (sideStep * 2.5f);
            seenFor += dt;
            Shoot(aim, flat.magnitude, blind);
        }
        else
        {
            seenFor = settled = 0f;
            crouching = scare > 0.5f;
            aimPitch = 0f;
            bool alert = Time.time < knownUntil;
            Vector3 to = (alert && team == 2 && !checkedOut ? known : goal) - transform.position; to.y = 0f;
            if (alert && to.magnitude < 12f) checkedOut = true;
            if (Time.time > nextLook) { nextLook = Time.time + UnityEngine.Random.Range(1.5f, 4f); lookTurn = UnityEngine.Random.Range(-1f, 1f); }
            if (to.magnitude > 3f && !crouching)
            {
                if (Time.time > detourUntil) Turn(to, dt, 200f);
                want = Quaternion.Euler(0, facing, 0) * Vector3.forward * (alert ? 2.6f : to.magnitude > 25f ? 4.2f : 2f);
            }
            else
            {
                // Stands and looks around, or towards the noise
                Vector3 watch = alert && !checkedOut ? known - transform.position : to.sqrMagnitude > 1f ? to : transform.forward;
                watch.y = 0f;
                if (alert && !checkedOut) Turn(Quaternion.Euler(0, lookTurn * 25f, 0) * watch, dt, 120f);
                else if (Time.time > nextLook - 1.5f) Turn(Quaternion.Euler(0, lookTurn * 60f * dt, 0) * transform.forward, dt, 60f);
            }
        }
        Move(want, dt);
        Vector3 moved = (transform.position - lastPosition) / Mathf.Max(dt, 1e-3f);
        Velocity = moved.magnitude < 12f ? moved : Vector3.zero;
        lastPosition = transform.position;
        bool launch = rocket != null && (rocketUntil > Time.time || rocket.Progress is > 0f and < 0.9f);
        if (rocket != null) model.SetWeapon(launch ? 3 : 0);
        var inHand = launch ? rocket : trigger;
        // Far away, arms and legs move in fewer, bigger steps
        poseTime += dt;
        if (visible && (away < 150f || (Time.frameCount + turn) % (away < 400f ? 2 : 4) == 0))
        {
            model.Pose(poseTime, Mathf.Abs(Vector3.Dot(want, transform.right)) > 0.5f ? 2f : speed, crouching, aimPitch, inHand.Progress, inHand.SinceShot, inHand.Rounds);
            poseTime = 0f;
        }
    }

    void Turn(Vector3 d, float dt, float rate)
    {
        if (d.sqrMagnitude < 0.01f) return;
        facing = Mathf.MoveTowardsAngle(facing, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, rate * dt);
        transform.rotation = Quaternion.Euler(0, facing, 0);
    }

    void Move(Vector3 v, float dt)
    {
        Vector3 p = transform.position;
        speed = 0f;
        if (v.sqrMagnitude > 0.01f)
        {
            Vector3 next = p + v * dt;
            float ground = GroundSampler.Sample(next, out Vector3 n);
            bool blocked = n.y < 0.72f || CDLODTerrain.Instance.WaterLevel(next) > ground + 0.8f || Solids.Wall(next + Vector3.up + v.normalized * 0.5f, out _, out _);
            if (!blocked)
            {
                p = next;
                speed = v.magnitude;
                stuck = 0f;
            }
            else
            {
                // Walk around things: turn until the way is clear, then keep going that way for a while
                if (Time.time > detourUntil) detourTurn = UnityEngine.Random.value < 0.5f ? 1f : -1f;
                detourUntil = Time.time + UnityEngine.Random.Range(3f, 6f);
                stuck += dt;
                facing += detourTurn * 240f * dt;
                transform.rotation = Quaternion.Euler(0, facing, 0);
                if (stuck > 3f) { detourTurn = -detourTurn; stuck = 0f; }
                if (Solids.Wall(p + Vector3.up, out Vector3 wall, out Vector3 wn)) p += wn * (Vector3.Dot(wall - p, wn) + 0.1f);      // never inside a building
            }
        }
        p.y = GroundSampler.Sample(p + Vector3.up * 0.5f, out _);
        transform.position = p;
    }

    Vector3 AimPoint()
    {
        if (target && !target.Dead) return target.Chest;
        if (!targetVehicle) return transform.position + transform.forward * 50f;
        return targetVehicle.AimAt;
    }

    static Vector3 Position(Component c) => c is Infantry i ? i.Chest : c is Vehicle v ? v.AimAt : c.transform.position;
    static Vector3 Speed(Component c) => c is Infantry i ? i.Velocity : c is Vehicle v ? v.Velocity : Vector3.zero;
    static float ShotAt(Component c) => c is Infantry i ? i.LastShot : c is Vehicle v ? v.LastShot : -99f;

    // Furthest distance, in metres, at which a soldier looking straight at this can make it out.
    public static float SightOn(Component c)
    {
        float range, speed = Speed(c).magnitude;
        if (c is SimpleAircraft) range = 600f;
        else if (c is Soldier || c is Infantry)
        {
            range = 150f;
            if (c is Infantry i ? i.crouching : ((Soldier)c).Crouched) range *= 0.6f;
            range *= speed > 4.5f ? 1.35f : speed > 1f ? 1.15f : 1f;                        // movement catches the eye
        }
        else range = speed > 2f ? 300f : 240f;                                               // cars, tanks, ships
        bool fired = Time.time < ShotAt(c) + 1.5f;
        range *= Mathf.Lerp(1f, c is SimpleAircraft ? 0.5f : fired ? 0.9f : 0.4f, WorldWeather.Night);
        if (fired) range *= 1.5f;                                                            // muzzle flash
        if (WorldWeather.Instance) range *= 1f - 0.35f * Mathf.Clamp01(WorldWeather.Instance.RainAmount);
        return Mathf.Min(range, WorldWeather.FogDistance * 0.2f);
    }

    // Trees between the two hide things.
    float ThroughWoods(Vector3 p)
    {
        var o = FloatingOrigin.Instance;
        return 1f - 0.25f * Ground.Woods(o.ToMap(Eye), o.ToMap(p), CDLODTerrain.Instance.settings);
    }

    // How much it can make out: below 1 = in sight. 0 = right in front.
    float Hidden(Component c)
    {
        Vector3 to = Position(c) - transform.position;
        float d = to.magnitude;
        if (d > 950f) return 9f;
        float angle = Vector3.Angle(transform.forward, new Vector3(to.x, 0, to.z));
        float range = SightOn(c);
        if (angle > 100f) range = Speed(c).magnitude > 4f ? 18f : 6f;                        // behind: only close footsteps
        else if (angle > FieldOfView) range *= 0.45f;                                        // corner of the eye
        if (d > range) return 9f;
        if (d > 20f) range *= ThroughWoods(Position(c));
        return d / Mathf.Max(range, 1f);
    }

    // Learns roughly where an enemy is. error: share of the distance it can be wrong by.
    public void Learn(Vector3 p, float error)
    {
        if (Dead || seen) return;
        Vector3 off = UnityEngine.Random.insideUnitSphere * (Vector3.Distance(p, transform.position) * error); off.y = 0f;
        known = p + off;
        knownUntil = Time.time + 14f;
        checkedOut = false;
    }

    // A bullet passed close by.
    public void Whizz() { scare = Mathf.Min(1f, scare + 0.35f); settled = 0f; }

    // A shot is heard further away than it is seen.
    void Listen(Component c)
    {
        if (Time.time > ShotAt(c) + 0.6f) return;
        float far = c is Vehicle && !(c is Soldier) ? 600f : 380f;
        if (Vector3.Distance(Position(c), transform.position) < far && Time.time > knownUntil - 11f) Learn(Position(c), 0.22f);
    }

    void Think()
    {
        think = Time.time + UnityEngine.Random.Range(0.25f, 0.45f);
        float passed = Mathf.Min(Time.time - lastThought, 1f);
        lastThought = Time.time;
        if (UnityEngine.Random.value < 0.5f) sideStep = UnityEngine.Random.value < 0.25f ? (UnityEngine.Random.value < 0.5f ? -1f : 1f) : 0f;
        Component was = Target, best = null;
        float clearest = 1f;
        void Look(Component c)
        {
            Listen(c);
            float h = Hidden(c);
            if (c == was) h *= 0.75f;                                    // sticks with the same enemy
            if (h < clearest && Guns.Clear(Eye, Position(c))) { clearest = h; best = c; }
        }
        foreach (var s in Battle.Soldiers) if (!s.Dead && s.team != team) Look(s);
        var sel = VehicleSelect.Instance;
        if (team == 2 && sel && sel.Current && !sel.IsOpen) Look(sel.Current);

        if (best != noticing) { notice = best && best == was ? 1f : best && noticing ? notice * 0.4f : 0f; noticing = best; }
        // Close things are noticed at once, far ones take a few seconds
        if (best) notice = Mathf.Min(1f, notice + passed / Mathf.Lerp(0.25f, Searching ? 2f : 3.5f, clearest * clearest));
        else notice = Mathf.Max(0f, notice - passed * 0.5f);
        bool before = seen;
        seen = best && notice >= 1f;
        if (seen)
        {
            target = best as Infantry; targetVehicle = best as Vehicle;
            if (best != was || !before) { guessVelocity = Speed(best) * 0.3f; settled = 0f; if (best != was) seenFor = 0f; NewBurst(); }
            known = Position(best);
            knownUntil = Time.time + 14f; lastSeenAt = Time.time; checkedOut = false;
            // Shouts to the others
            if (!before) foreach (var s in Battle.Soldiers) if (s != this && s.team == team && (s.transform.position - transform.position).sqrMagnitude < 1600f) s.Learn(known, 0.1f);
        }
        else if (before && was is Infantry i && i.Dead) { target = null; lastSeenAt = -99f; knownUntil = 0f; }
    }

    // Watches how the target moves. Always a little late.
    void Track(float dt)
    {
        Vector3 v = Speed(Target);
        guessVelocity = Vector3.Lerp(guessVelocity, v, 1f - Mathf.Exp(-dt * 1.6f));
        float steady = Mathf.Clamp01(1f - (v - guessVelocity).magnitude / 3f) * (v.magnitude < 1f ? 1f : 0.4f);
        settled = Mathf.MoveTowards(settled, steady, dt / 5f);
    }

    // Each burst has its own mistakes.
    void NewBurst()
    {
        float wide = Mathf.Lerp(1.5f, 0.55f, settled) * (crouching ? 0.8f : 1.1f) * (weaponKind == 2 ? 0.4f : 1f) + scare * 1.2f + 0.4f * Mathf.Clamp01(speed / 2f) + 0.4f * WorldWeather.Night;
        if (Target) wide += 1.3f * Mathf.Clamp01(Speed(Target).magnitude / 4f);      // moving targets are hard to hit
        aimOff = UnityEngine.Random.insideUnitCircle * wide;
        follow = UnityEngine.Random.Range(0.1f, 0.5f);                  // seconds the gun trails behind the target
        leadGuess = UnityEngine.Random.Range(0.3f, 1.3f);
    }

    void Shoot(Vector3 aim, float distance, bool blind)
    {
        if (seenFor < 0.7f) return;                                      // time to react
        if (Time.time > nextBurst)
        {
            NewBurst();
            burstUntil = Time.time + UnityEngine.Random.Range(0.25f, weaponKind == 1 ? 1.2f : 0.5f);
            nextBurst = burstUntil + UnityEngine.Random.Range(1f, 2.6f);
        }
        Vector3 facingNow = aim - Eye; facingNow.y = 0f;
        if (Vector3.Angle(transform.forward, facingNow) > 12f) return;
        bool big = !blind && targetVehicle && !(targetVehicle is Soldier);
        var t = big && rocket != null && distance < 260f && !(targetVehicle is SimpleAircraft) ? rocket : trigger;
        if (t == trigger && Time.time > burstUntil) return;
        // Does not know the true speed or distance: it trails behind and guesses how far to aim ahead
        Vector3 moving = blind ? Vector3.zero : Speed(Target);
        float time = distance / t.weapon.speed;
        Vector3 at = aim - moving * (t == rocket ? follow * 0.5f : follow) + guessVelocity * ((blind ? 0f : leadGuess) * time) + Vector3.up * (0.5f * t.weapon.gravity * time * time);
        float shaky = weaponKind == 2 ? 0.1f : 0.5f;
        if (blind) shaky += 1.5f;
        if (t == rocket)
        {
            shaky = 0.6f;
            if (Time.time > rocketUntil) takenOut = Time.time;
            rocketUntil = Time.time + 1.2f;
            if (Time.time < takenOut + 0.6f) return;                     // gets the launcher out first
        }
        else if (rocket != null && (Time.time < rocketUntil || rocket.Progress is > 0f and < 0.9f)) return;
        Vector3 way = Quaternion.LookRotation(at - Eye) * Quaternion.Euler(aimOff.x * 0.7f, aimOff.y, 0f) * Vector3.forward;
        // Holds fire when a friend is in the way
        foreach (var s in Battle.Soldiers)
            if (s != this && !s.Dead && s.team == team && Guns.Body(Eye, way * Mathf.Min(distance, 150f), s.transform.position, s.Height, 0.7f, out _)) return;
        if (t.Pull(Eye, way, Vector3.zero, team, this, model.Muzzle, shaky) > 0 && t != rocket)
            Guns.Instance.Casing(model.Eject, model.Right * 2.2f + Vector3.up * 1.2f, weaponKind == 2 ? 1.5f : 1f);
    }
}
