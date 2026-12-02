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
    public Vector3 Muzzle => barrel.position + barrel.forward * barrelLength;
    public Vector3 Forward => barrel.forward;

    void Begin()
    {
        if (started) return;
        started = true;
        rest = barrel.localPosition;
    }

    public void Centre()
    {
        Begin();
        turn = lift = recoil = 0f;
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
        recoil = Mathf.Lerp(recoil, 0f, 1f - Mathf.Exp(-dt * 9f));
        Show();
        OnTarget = CanReach && Mathf.Abs(Mathf.DeltaAngle(turn, yawTo)) < 0.4f && Mathf.Abs(lift - upTo) < 0.4f;
    }

    void Show()
    {
        transform.localRotation = Quaternion.Euler(0, middle + turn, 0);
        barrel.localRotation = Quaternion.Euler(-lift, 0, 0);
        barrel.localPosition = rest + barrel.localRotation * Vector3.back * recoil;
    }
}
