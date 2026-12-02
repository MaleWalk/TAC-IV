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

    public void SetUp(int team, int weapon, Battle b, float face)
    {
        this.team = team;
        weaponKind = weapon;
        facing = face;
        trigger = new Trigger(weapon == 1 ? Weapon.MachineGun : weapon == 2 ? Weapon.Sniper : Weapon.Rifle);
        if (weapon == 3) rocket = new Trigger(Weapon.Rocket);
        model = new SoldierModel(transform, team == 1 ? b.friendCloth : b.enemyCloth, b.skin, b.gear, weapon == 3 ? 0 : weapon);
        think = Time.time + UnityEngine.Random.value;
        goal = transform.position;
    }

    public bool Sees => seen && !Dead;

    void OnEnable() => FloatingOrigin.Shifted += Shift;
    void OnDisable() => FloatingOrigin.Shifted -= Shift;
    void Shift(Vector3 d) => goal += d;

    public void Hurt(float damage, int fromTeam, object by, Vector3 push)
    {
        if (Dead) return;
        Health -= damage;
        think = Mathf.Min(think, Time.time + 0.2f);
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
        model.Show(away < Mathf.Min(WorldWeather.FogDistance, 1800f));
        if (Dead)
        {
            float t = Mathf.Clamp01((Time.time - diedAt) * 2.2f);
            model.root.localRotation = Quaternion.Euler(-85f * t * t, 0, 0);
            model.root.localPosition = Vector3.up * (0.12f * t);
            return;
        }
        if (Time.time > think) Think();

        Vector3 want = Vector3.zero;
        bool fighting = seen && (target && !target.Dead || targetVehicle);
        if (fighting)
        {
            Vector3 aim = AimPoint();
            Vector3 flat = aim - transform.position; flat.y = 0f;
            Turn(flat, dt, 260f);
            aimPitch = -Mathf.Atan2(aim.y - Eye.y, Mathf.Max(flat.magnitude, 1f)) * Mathf.Rad2Deg;
            crouching = sideStep == 0f && flat.magnitude > 25f;
            want = Quaternion.Euler(0, facing, 0) * Vector3.right * (sideStep * 2.5f);
            seenFor += dt;
            Shoot(aim, flat.magnitude);
        }
        else
        {
            seenFor = 0f;
            crouching = false;
            aimPitch = 0f;
            Vector3 to = goal - transform.position; to.y = 0f;
            if (to.magnitude > 3f)
            {
                if (Time.time > detourUntil) Turn(to, dt, 200f);
                want = Quaternion.Euler(0, facing, 0) * Vector3.forward * (to.magnitude > 25f ? 4.2f : 2f);
            }
        }
        Move(want, dt);
        bool launch = rocket != null && (rocketUntil > Time.time || rocket.Progress is > 0f and < 0.9f);
        if (rocket != null) model.SetWeapon(launch ? 3 : 0);
        var inHand = launch ? rocket : trigger;
        model.Pose(dt, Mathf.Abs(Vector3.Dot(want, transform.right)) > 0.5f ? 2f : speed, crouching, aimPitch, inHand.Progress, inHand.SinceShot, inHand.Rounds);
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

    void Think()
    {
        think = Time.time + UnityEngine.Random.Range(0.4f, 0.8f);
        sideStep = UnityEngine.Random.value < 0.25f ? (UnityEngine.Random.value < 0.5f ? -1f : 1f) : 0f;
        float sight = Mathf.Min(320f, WorldWeather.FogDistance * 0.35f), best = sight;
        Infantry found = null;
        foreach (var s in Battle.Soldiers)
        {
            if (s.Dead || s.team == team) continue;
            float d = Vector3.Distance(s.transform.position, transform.position);
            if (d < best) { best = d; found = s; }
        }
        Vehicle veh = null;
        var sel = VehicleSelect.Instance;
        if (team == 2 && sel && sel.Current && !sel.IsOpen)
        {
            float d = Vector3.Distance(sel.Current.AimAt, transform.position) * 0.9f;       // the player draws a bit more attention
            if (d < best || d < sight && sel.Current is SimpleAircraft) { best = d; veh = sel.Current; found = null; }
        }
        target = found; targetVehicle = veh;
        seen = (found || veh) && Guns.Clear(Eye, AimPoint());
    }

    void Shoot(Vector3 aim, float distance)
    {
        if (seenFor < 0.7f) return;                                      // time to react
        if (Time.time > nextBurst)
        {
            burstUntil = Time.time + UnityEngine.Random.Range(0.25f, weaponKind == 1 ? 1.2f : 0.5f);
            nextBurst = burstUntil + UnityEngine.Random.Range(1f, 2.6f);
        }
        Vector3 facingNow = aim - Eye; facingNow.y = 0f;
        if (Vector3.Angle(transform.forward, facingNow) > 12f) return;
        bool big = targetVehicle && !(targetVehicle is Soldier);
        var t = big && rocket != null && distance < 260f && !(targetVehicle is SimpleAircraft) ? rocket : trigger;
        if (t == trigger && Time.time > burstUntil) return;
        Vector3 moving = targetVehicle ? targetVehicle.Velocity : Vector3.zero;
        float time = distance / t.weapon.speed;
        Vector3 at = aim + moving * time + Vector3.up * (0.5f * t.weapon.gravity * time * time);
        float shaky = Mathf.Lerp(2.6f, 1.1f, Mathf.Clamp01(seenFor / 5f)) * (crouching ? 0.8f : 1.2f);
        if (t == rocket) shaky = 1f;
        if (t == rocket)
        {
            if (Time.time > rocketUntil) takenOut = Time.time;
            rocketUntil = Time.time + 1.2f;
            if (Time.time < takenOut + 0.6f) return;                     // gets the launcher out first
        }
        else if (rocket != null && (Time.time < rocketUntil || rocket.Progress is > 0f and < 0.9f)) return;
        Vector3 muzzle = model.Muzzle;
        if (t.Pull(Eye, (at - Eye).normalized, Vector3.zero, team, this, muzzle, shaky) > 0 && t != rocket)
            Guns.Instance.Casing(model.Eject, model.Right * 2.2f + Vector3.up * 1.2f, weaponKind == 2 ? 1.5f : 1f);
    }
}
