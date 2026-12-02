using UnityEngine;

// A gun mount that turns and lifts its barrel towards a point, at a limited speed.
public class GunTurret : MonoBehaviour
{
    public Transform barrel;                     // lifts; its forward is where the gun points
    public float barrelLength = 2f;
    public float turnSpeed = 60f, liftSpeed = 40f;      // degrees per second
    public float lowest = -10f, highest = 70f;
    public float middle;                         // direction of the middle of its arc, 0 = ahead
    public float arc = 180f;                     // how far it turns to each side; 180 = all the way round

    float turn, lift, recoil;
    Vector3 rest;
    bool started;

    public bool OnTarget { get; private set; }
    public bool CanReach { get; private set; } = true;
    public Transform ammo;                       // a box taken off and put back while reloading
    public Transform spin;                       // turning barrels
    [System.NonSerialized] public bool spinning;
    float load = -1f, loadTilt, spinSpeed, spinAngle;
    Vector3 ammoRest;

    // Where the gun really points. Lifting the barrel to reload doesn't change it.
    Quaternion Pointing { get { Begin(); return transform.rotation * Quaternion.Euler(-lift, 0, 0); } }
    public Vector3 Forward => Pointing * Vector3.forward;
    public Vector3 OnBarrel(Vector3 p) => transform.TransformPoint(rest) + Pointing * p;
    public Vector3 Muzzle => OnBarrel(Vector3.forward * barrelLength);

    // progress 0..1 while reloading, otherwise -1. tilt = how far the barrel lifts, degrees.
    public void Loading(float progress, float tilt) { load = progress; loadTilt = tilt; }

    void Begin()
    {
        if (started) return;
        started = true;
        rest = barrel.localPosition;
        if (ammo) ammoRest = ammo.localPosition;
    }

    public void Centre()
    {
        Begin();
        turn = lift = recoil = spinSpeed = 0f;
        load = -1f;
        Show();
    }

    public void Kick(float metres) => recoil = metres;

    public void Aim(Vector3 point, Weapon w, Vector3 carrier, float dt)
    {
        Begin();
        Vector3 pivot = transform.TransformPoint(rest), want = point;
        for (int i = 0; i < 3; i++)
        {
            // Aim above the point because bullets fall, and allow for the vehicle's own speed
            float time = Vector3.Distance(want, pivot) / w.speed;
            want = point + Vector3.up * (0.5f * w.gravity * time * time) - carrier * time;
        }
        Vector3 d = transform.parent.InverseTransformDirection(want - pivot).normalized;
        float yaw = Mathf.DeltaAngle(middle, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg), up = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
        float yawTo = Mathf.Clamp(yaw, -arc, arc), upTo = Mathf.Clamp(up, lowest, highest);
        CanReach = Mathf.Abs(yaw - yawTo) < 0.5f && Mathf.Abs(up - upTo) < 0.5f;
        // With a blocked arc it has to go round the open way
        turn = arc >= 180f ? Mathf.MoveTowardsAngle(turn, yawTo, turnSpeed * dt) : Mathf.MoveTowards(turn, yawTo, turnSpeed * dt);
        lift = Mathf.MoveTowards(lift, upTo, liftSpeed * dt);
        recoil = Mathf.Lerp(recoil, 0f, 1f - Mathf.Exp(-dt * (recoil > 0.3f ? 4f : 7f)));
        spinSpeed = Mathf.MoveTowards(spinSpeed, spinning ? 2400f : 0f, dt * 3000f);
        spinAngle = Mathf.Repeat(spinAngle + spinSpeed * dt, 360f);
        Show();
        OnTarget = CanReach && Mathf.Abs(Mathf.DeltaAngle(turn, yawTo)) < 0.4f && Mathf.Abs(lift - upTo) < 0.4f;
    }

    void Show()
    {
        transform.localRotation = Quaternion.Euler(0, middle + turn, 0);
        float up = load < 0f ? 0f : Mathf.SmoothStep(0f, 1f, load / 0.15f) * Mathf.SmoothStep(0f, 1f, (1f - load) / 0.15f);
        barrel.localRotation = Quaternion.Euler(-lift - up * loadTilt, 0, 0);
        if (ammo)
        {
            // Off to the side and down, then a full one comes back
            float off = load < 0f ? 0f : Mathf.SmoothStep(0f, 1f, (load - 0.18f) / 0.2f) * Mathf.SmoothStep(0f, 1f, (0.8f - load) / 0.25f);
            ammo.localPosition = ammoRest + new Vector3(0.22f, -0.12f, -0.15f) * off;
            ammo.localRotation = Quaternion.Euler(0, 0, -50f * off);
            bool see = load < 0.40f || load > 0.50f;
            if (ammo.gameObject.activeSelf != see) ammo.gameObject.SetActive(see);
        }
        if (spin) spin.localRotation = Quaternion.Euler(0, 0, spinAngle);
        barrel.localPosition = rest + barrel.localRotation * Vector3.back * recoil;
    }
}
