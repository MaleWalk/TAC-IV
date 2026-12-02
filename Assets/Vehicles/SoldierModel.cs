using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A simple soldier made of capsules and boxes, with moving legs. Replace with a real model later.
public class SoldierModel
{
    public readonly Transform root;
    public readonly Transform gun;
    readonly Transform body, hipL, hipR, kneeL, kneeR;
    readonly List<Renderer> renderers = new List<Renderer>();
    float stride, crouch;

    public SoldierModel(Transform parent, Material cloth, Material skin, Material gear, int weapon)
    {
        root = Node("Model", parent, Vector3.zero);
        body = Node("Body", root, new Vector3(0, 0.95f, 0));
        Shape(PrimitiveType.Capsule, body, cloth, new Vector3(0, 0.28f, 0), new Vector3(0.40f, 0.36f, 0.26f));
        Shape(PrimitiveType.Cube, body, gear, new Vector3(0, 0.30f, 0.01f), new Vector3(0.42f, 0.40f, 0.32f));
        Shape(PrimitiveType.Cube, body, gear, new Vector3(0, 0.32f, -0.22f), new Vector3(0.32f, 0.40f, 0.16f));
        Shape(PrimitiveType.Cube, body, gear, new Vector3(0, 0.02f, 0), new Vector3(0.38f, 0.08f, 0.26f));
        for (int i = -1; i <= 1; i++) Shape(PrimitiveType.Cube, body, gear, new Vector3(i * 0.12f, 0.18f, 0.19f), new Vector3(0.10f, 0.15f, 0.06f));
        Shape(PrimitiveType.Sphere, body, skin, new Vector3(0, 0.69f, 0.01f), new Vector3(0.21f, 0.25f, 0.23f));
        Shape(PrimitiveType.Sphere, body, gear, new Vector3(0, 0.755f, -0.01f), new Vector3(0.29f, 0.22f, 0.31f));
        Shape(PrimitiveType.Cube, body, gear, new Vector3(0, 0.755f, 0.13f), new Vector3(0.20f, 0.02f, 0.08f));
        // Arms hold the gun in front
        Limb(body, cloth, new Vector3(0.22f, 0.48f, 0.0f), new Vector3(0.27f, 0.24f, 0.10f), 0.11f);
        Limb(body, cloth, new Vector3(0.27f, 0.24f, 0.10f), new Vector3(0.12f, 0.36f, 0.28f), 0.09f);
        Limb(body, cloth, new Vector3(-0.22f, 0.48f, 0.0f), new Vector3(-0.20f, 0.28f, 0.20f), 0.11f);
        Limb(body, cloth, new Vector3(-0.20f, 0.28f, 0.20f), new Vector3(0.06f, 0.38f, 0.52f), 0.09f);
        Shape(PrimitiveType.Sphere, body, skin, new Vector3(0.11f, 0.37f, 0.29f), Vector3.one * 0.09f);
        Shape(PrimitiveType.Sphere, body, skin, new Vector3(0.07f, 0.38f, 0.53f), Vector3.one * 0.09f);
        for (int s = -1; s <= 1; s += 2)
        {
            var hip = Node("Hip", root, new Vector3(s * 0.11f, 0.95f, 0));
            Shape(PrimitiveType.Capsule, hip, cloth, new Vector3(0, -0.22f, 0), new Vector3(0.18f, 0.26f, 0.18f));
            var knee = Node("Knee", hip, new Vector3(0, -0.45f, 0));
            Shape(PrimitiveType.Capsule, knee, cloth, new Vector3(0, -0.20f, 0), new Vector3(0.14f, 0.25f, 0.14f));
            Shape(PrimitiveType.Cube, knee, gear, new Vector3(0, -0.45f, 0.04f), new Vector3(0.12f, 0.10f, 0.28f));
            Shape(PrimitiveType.Cube, knee, gear, new Vector3(0, -0.01f, 0.07f), new Vector3(0.13f, 0.13f, 0.05f));
            if (s < 0) { hipL = hip; kneeL = knee; } else { hipR = hip; kneeR = knee; }
        }
        gun = Node("Gun", body, new Vector3(0.10f, 0.42f, 0.30f));
        MakeGun(gun, gear, weapon, renderers);
    }

    static Transform Node(string name, Transform parent, Vector3 p)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = p;
        return t;
    }

    Transform Shape(PrimitiveType type, Transform parent, Material m, Vector3 p, Vector3 size) => Make(type, parent, m, p, size, renderers);

    static Transform Make(PrimitiveType type, Transform parent, Material m, Vector3 p, Vector3 size, List<Renderer> list)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = p;
        g.transform.localScale = size;
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        list?.Add(r);
        return g.transform;
    }

    void Limb(Transform parent, Material m, Vector3 a, Vector3 b, float width)
    {
        var t = Shape(PrimitiveType.Capsule, parent, m, (a + b) * 0.5f, new Vector3(width, Vector3.Distance(a, b) * 0.5f + width * 0.3f, width));
        t.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
    }

    // Guns point along +z, with the grip at the origin. 0 rifle, 1 machine gun, 2 sniper, 3 rocket launcher.
    public static void MakeGun(Transform t, Material m, int kind, List<Renderer> list = null)
    {
        void Box(float x, float y, float z, float sx, float sy, float sz) => Make(PrimitiveType.Cube, t, m, new Vector3(x, y, z), new Vector3(sx, sy, sz), list);
        if (kind == 3)
        {
            var tube = Make(PrimitiveType.Cylinder, t, m, new Vector3(0.05f, 0.16f, 0.0f), new Vector3(0.12f, 0.55f, 0.12f), list);
            tube.localRotation = Quaternion.Euler(90, 0, 0);
            var head = Make(PrimitiveType.Capsule, t, m, new Vector3(0.05f, 0.16f, 0.65f), new Vector3(0.15f, 0.2f, 0.15f), list);
            head.localRotation = Quaternion.Euler(90, 0, 0);
            Box(0, 0.02f, 0.02f, 0.04f, 0.16f, 0.05f);
            return;
        }
        float barrel = kind == 2 ? 0.75f : kind == 1 ? 0.62f : 0.42f;
        Box(0, 0.06f, 0.10f, 0.055f, 0.09f, 0.40f);                          // body
        Box(0, 0.07f, 0.30f + barrel * 0.5f, 0.024f, 0.024f, barrel);        // barrel
        Box(0, 0.06f, 0.40f, 0.05f, 0.06f, 0.24f);                           // hand guard
        Box(0, 0.03f, -0.22f, 0.045f, 0.11f, 0.26f);                         // stock
        Box(0, -0.04f, 0.0f, 0.04f, 0.12f, 0.05f);                           // grip
        if (kind == 1) Box(0, -0.04f, 0.16f, 0.14f, 0.16f, 0.14f);           // ammo box
        else Box(0, -0.06f, 0.17f, 0.03f, 0.18f, 0.07f);                     // magazine
        if (kind == 2)
        {
            var scope = Make(PrimitiveType.Cylinder, t, m, new Vector3(0, 0.15f, 0.12f), new Vector3(0.055f, 0.16f, 0.055f), list);
            scope.localRotation = Quaternion.Euler(90, 0, 0);
        }
        else Box(0, 0.125f, 0.1f, 0.025f, 0.05f, 0.06f);                     // sight
    }

    // speed = metres per second along the facing direction.
    public void Pose(float dt, float speed, bool crouching, float aimPitch)
    {
        crouch = Mathf.MoveTowards(crouch, crouching ? 1f : 0f, dt * 5f);
        stride += speed * dt * 2.6f;
        float swing = Mathf.Clamp(Mathf.Abs(speed) / 5f, 0f, 1f) * 42f * Mathf.Sin(stride);
        float bend = crouch * 70f;
        hipL.localRotation = Quaternion.Euler(-swing - bend, 0, 0);
        hipR.localRotation = Quaternion.Euler(swing - bend * 0.35f, 0, 0);
        kneeL.localRotation = Quaternion.Euler(Mathf.Max(0f, swing) * 1.2f + bend * 1.25f, 0, 0);
        kneeR.localRotation = Quaternion.Euler(Mathf.Max(0f, -swing) * 1.2f + bend * 1.3f, 0, 0);
        float bob = Mathf.Abs(Mathf.Cos(stride)) * Mathf.Clamp01(Mathf.Abs(speed) / 5f) * 0.04f;
        root.localPosition = new Vector3(0, -0.42f * crouch + bob, 0);
        body.localRotation = Quaternion.Euler(aimPitch * 0.8f + Mathf.Clamp(speed, 0, 6f) * 1.2f, 0, 0);
    }

    public Vector3 Muzzle => gun.TransformPoint(new Vector3(0, 0.07f, 0.75f));

    public void Show(bool on)
    {
        foreach (var r in renderers) if (r.enabled != on) r.enabled = on;
    }
}
