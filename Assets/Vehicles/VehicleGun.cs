using UnityEngine;
using UnityEngine.InputSystem;

// A gun on a vehicle. Left mouse fires. Tanks have two guns in one turret: 1 = cannon, 2 = machine gun. Jets fire straight ahead; turrets turn to where you look and fire along the barrel.
[DefaultExecutionOrder(55)]                      // after the camera
public class VehicleGun : MonoBehaviour
{
    public enum Kind { JetCannon, HeavyMachineGun, AutoCannon, NavalGun, TankGun }
    public Kind kind;
    public Vector3 muzzle;                       // for guns that point straight ahead
    public bool straightAhead;
    public GunTurret turret;
    public GunTurret second;                     // small extra gun: fires too when the target is close
    public float secondRange = 2000f;

    Vehicle vehicle;
    Trigger secondTrigger, cannon, coax;
    static readonly Vector3 CoaxAt = new Vector3(0.38f, 0.05f, 0.75f);     // on the barrel
    Vector3 carrier;
    public Trigger Trigger { get; private set; }
    public bool HasTwo => coax != null;
    public Trigger Cannon => cannon;
    public Trigger Coax => coax;
    public Trigger Second => secondTrigger;
    public void Use(int i) { if (HasTwo) Trigger = i == 0 ? cannon : coax; }
    Vector3 Muzzle => coax != null && Trigger == coax ? turret.OnBarrel(CoaxAt) : turret.Muzzle;
    public bool TestFire { get; set; }
    public Vector3 AimPoint { get; private set; }

    // Where a shot fired now would land, at the distance of the aim point.
    public Vector3 HitPoint
    {
        get
        {
            Vector3 from = Muzzle;
            float t = Vector3.Distance(AimPoint, from) / Trigger.weapon.speed;
            return from + (turret.Forward * Trigger.weapon.speed + carrier) * t + Vector3.down * (0.5f * Trigger.weapon.gravity * t * t);
        }
    }

    void Awake()
    {
        vehicle = GetComponent<Vehicle>();
        Trigger = new Trigger(kind switch
        {
            Kind.JetCannon => Weapon.JetCannon, Kind.HeavyMachineGun => Weapon.HeavyMachineGun,
            Kind.AutoCannon => Weapon.AutoCannon, Kind.TankGun => Weapon.TankGun, _ => Weapon.NavalGun
        });
        cannon = Trigger;
        if (kind == Kind.TankGun) coax = new Trigger(Weapon.TankMachineGun);
        if (second) secondTrigger = new Trigger(Weapon.JetCannon);
    }

    void OnEnable()
    {
        if (coax != null) { coax.Reset(); Trigger = cannon; }
        Trigger?.Reset();
        secondTrigger?.Reset();
        if (turret) turret.Centre();
        if (second) second.Centre();
    }

    float last = -1f;
    Trigger lastOf;
    // Sounds of loading
    void Clicks()
    {
        float now = Trigger.Progress;
        if (lastOf == Trigger && now >= 0f && last >= 0f)
            foreach (float at in LoadClicks)
                if (last < at && now >= at) Guns.Instance.Sound(5, transform.position, 0.6f);
        last = now; lastOf = Trigger;
    }
    static readonly float[] LoadClicks = { 0.15f, 0.55f, 0.85f };

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || !Guns.Instance) return;
        var mouse = Mouse.current;
        bool fire = TestFire || mouse != null && mouse.leftButton.isPressed && !WeatherMenu.IsOpen && !MapView.HasMouse && !GameFlow.Covering;
        carrier = vehicle.Velocity;
        Clicks();
        var kb = Keyboard.current;
        if (kb != null && kb[Key.G].wasPressedThisFrame && !WeatherMenu.IsOpen && !GameFlow.Covering) Trigger.Reload();
        if (straightAhead)
        {
            Vector3 from = transform.TransformPoint(muzzle);
            if (fire) Trigger.Pull(from, transform.forward, carrier, 1, vehicle, from);
            return;
        }

        if (HasTwo && kb != null && !WeatherMenu.IsOpen && !GameFlow.Covering)
        {
            if (kb[Key.Digit1].wasPressedThisFrame) Use(0);
            if (kb[Key.Digit2].wasPressedThisFrame) Use(1);
        }
        var cam = Guns.Instance.cam.transform;
        float skip = Vector3.Distance(cam.position, turret.transform.position) + 4f;      // start looking beyond the vehicle itself
        AimPoint = Guns.LookPoint(cam.position + cam.forward * skip, cam.forward, kind == Kind.NavalGun ? 7000f : 3000f);
        turret.Loading(cannon.Progress, kind == Kind.HeavyMachineGun ? 9f : kind == Kind.AutoCannon ? 12f : kind == Kind.NavalGun ? 14f : 2.5f);
        turret.Aim(AimPoint, Trigger.weapon, carrier, dt);
        Vector3 at = Muzzle;
        if (fire && Trigger.Pull(at, turret.Forward, carrier, 1, vehicle, at) > 0 && Trigger != coax)
            turret.Kick(kind == Kind.NavalGun ? 0.7f : kind == Kind.TankGun ? 0.45f : kind == Kind.AutoCannon ? 0.18f : 0.05f);

        if (!second) return;
        second.Loading(secondTrigger.Progress, 15f);
        second.spinning = fire && !secondTrigger.Reloading && second.OnTarget;
        second.Aim(AimPoint, secondTrigger.weapon, carrier, dt);
        if (fire && second.OnTarget && Vector3.Distance(AimPoint, second.Muzzle) < secondRange && secondTrigger.Pull(second.Muzzle, second.Forward, carrier, 1, vehicle, second.Muzzle) > 0) second.Kick(0.05f);
    }
}
