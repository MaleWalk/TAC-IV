using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

// Anything the player can drive.
public abstract class Vehicle : MonoBehaviour
{
    // Puts everything in place so it can be drawn in the menu before it is ever used.
    public virtual void BuildForPicture() { }

    public const float MsToKnots = 1.943844f, MetresToFeet = 3.28084f, MetresToNm = 1f / 1852f;

    [Header("Menu and camera")]
    public string title = "Vehicle";
    public string description = "";
    public float cameraDistance = 24f, cameraHeight = 5f;
    public Vector3 cockpit = new Vector3(0, 1.2f, 0);

    public Vector3 Velocity { get; protected set; }
    public double DistanceTravelled { get; protected set; }
    public string Notice { get; protected set; }            // short warning on screen
    public float Speed => Velocity.magnitude;
    public float LastShot { get; set; } = -99f;             // enemies hear it and see the flash

    public virtual bool CameraRolls => false;               // aircraft tilt the camera, others don't
    [Header("Health")]
    public float maxHealth = 400f;
    [Tooltip("Hits weaker than this do nothing.")]
    public float armour;
    [Tooltip("Nothing can damage or sink it.")]
    public bool invincible;
    public float Health { get; private set; } = 1f;
    public bool Wrecked { get; private set; }

    public void Repair() { Health = maxHealth; Wrecked = false; }
    protected void Heal(float amount) => Health = Mathf.Min(maxHealth, Health + amount);

    public virtual void Hurt(float damage, int fromTeam)
    {
        if (invincible || Wrecked || fromTeam == 1 || damage < armour) return;                // no damage from your own side
        Stats.Hurt(this, Mathf.Min(damage, Health));
        Health -= damage;
        if (Health > 0f) return;
        Health = 0f;
        Wrecked = true;
        if (!(this is Soldier) && Guns.Instance) Guns.Instance.Explode(AimAt, 9f, 0f, 0, this, this);
        VehicleSelect.Instance.Open(this is Soldier ? "You were killed. Choose again" : "Your vehicle was destroyed. Choose again");
    }

    // Box used for being hit
    Bounds box;
    bool haveBox;
    Bounds Box
    {
        get
        {
            if (haveBox) return box;
            var f = GetComponent<MeshFilter>();
            box = f && f.sharedMesh ? f.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 2f);
            haveBox = true;
            return box;
        }
    }

    public virtual Vector3 AimAt => transform.TransformPoint(Box.center);
    public virtual Vector3 HitBoxPoint(Vector3 p) => transform.TransformPoint(Box.ClosestPoint(transform.InverseTransformPoint(p)));
    public virtual bool HitBy(Vector3 from, Vector3 d, out float t)
    {
        t = 0f;
        Vector3 a = transform.InverseTransformPoint(from), v = transform.InverseTransformVector(d);
        if (Box.Contains(a)) return true;
        float len = v.magnitude;
        if (len < 1e-5f || !Box.IntersectRay(new Ray(a, v / len), out float far) || far > len) return false;
        t = far / len;
        return true;
    }

    // True if the vehicle moves the camera itself.
    public virtual bool DriveCamera(Camera cam, bool otherView) => false;

    public abstract string Controls { get; }
    public abstract string HudText { get; }
    public abstract string MapLabel { get; }

    // Finds a good starting place close to a map position. False if there is none.
    public abstract bool FindSpawn(double3 near, out double3 map, out float heading);
    public abstract void Place(Vector3 position, float heading);

    protected static CDLODTerrain Terrain => CDLODTerrain.Instance;
    protected static float SeaLevel => CDLODTerrain.Instance.settings.seaLevel;

    protected string HeadingText => $"{Mathf.RoundToInt(transform.eulerAngles.y + 359f) % 360 + 1:000}°";   // 360 = north

    // True keyboard state: +1, 0 or -1.
    protected static float Axis(Key plus, Key minus)
    {
        var kb = Keyboard.current;
        return kb == null ? 0f : (kb[plus].isPressed ? 1f : 0f) - (kb[minus].isPressed ? 1f : 0f);
    }

    protected static bool Held(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;

    // Looks outward in circles for the first spot that passes the test.
    protected static bool Search(double3 near, float step, float maxDistance, System.Func<double, double, bool> ok, out double3 found)
    {
        const double edge = 3000;
        for (float r = 0; r <= maxDistance; r += Mathf.Max(step, r * 0.04f))
            for (int i = 0; i < (r == 0 ? 1 : 24); i++)
            {
                double x = near.x + Mathf.Sin(i * Mathf.PI / 12f) * r, z = near.z + Mathf.Cos(i * Mathf.PI / 12f) * r;
                if (x < edge || z < edge || x > TerrainGen.MapSize - edge || z > TerrainGen.MapSize - edge || !ok(x, z)) continue;
                found = new double3(x, 0, z);
                return true;
            }
        found = near;
        return false;
    }

    protected static float MapHeight(double x, double z, float spacing = 2f) => Ground.Land(x, z, Terrain.settings, spacing);
}
