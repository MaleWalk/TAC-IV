using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A simple soldier made of capsules and boxes, with moving legs. Replace with a real model later.
public class SoldierModel
{
    public readonly Transform root;
    readonly Transform gun;
    readonly GunModel[] guns = new GunModel[4];
    readonly Material gear;
    readonly ArmModel armL, armR;
    GunModel held;
    bool shown = true;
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
        for (int s = -1; s <= 1; s += 2) Shape(PrimitiveType.Sphere, body, cloth, new Vector3(s * 0.21f, 0.48f, 0), Vector3.one * 0.145f);
        armL = new ArmModel(body, cloth, gear, false, 0.29f, 0.30f, 0.115f, renderers);
        armR = new ArmModel(body, cloth, gear, true, 0.29f, 0.30f, 0.115f, renderers);
        gun = Node("Gun", body, Vector3.zero);
        this.gear = gear;
        SetWeapon(weapon);
        Pose(0f, 0f, false, 0f);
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

    // 0 rifle, 1 machine gun, 2 sniper, 3 rocket launcher.
    public void SetWeapon(int kind)
    {
        if (held != null && held.kind == kind) return;
        if (held != null) held.root.gameObject.SetActive(false);
        if (guns[kind] == null)
        {
            guns[kind] = new GunModel(gun, gear, kind, renderers);
            foreach (var r in guns[kind].root.GetComponentsInChildren<Renderer>(true)) r.enabled = shown;
        }
        held = guns[kind];
        held.root.gameObject.SetActive(true);
    }

    // speed = metres per second along the facing direction.
    public void Pose(float dt, float speed, bool crouching, float aimPitch, float reload = -1f, float sinceShot = 99f, int rounds = 1)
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

        var p = held.Animate(reload, sinceShot, rounds);
        Vector3 hold = held.kind == 3 ? new Vector3(0.21f, 0.50f, 0.14f) : new Vector3(0.11f, 0.42f, held.kind == 1 ? 0.36f : 0.31f);
        float back = 0.04f * Mathf.Exp(-sinceShot * 14f);
        gun.localPosition = hold + p.shift + Vector3.back * back;
        gun.localRotation = Quaternion.Euler(p.turn);
        Vector3 down = body.TransformDirection(new Vector3(-0.5f, -1f, -0.2f)), downR = body.TransformDirection(new Vector3(0.6f, -1f, -0.3f));
        Quaternion g = gun.rotation;
        armL.Reach(body.TransformPoint(new Vector3(-0.21f, 0.48f, 0)), gun.TransformPoint(p.left) - g * GunModel.LeftTurn * GunModel.LeftPalm, down, g * GunModel.LeftTurn);
        armR.Reach(body.TransformPoint(new Vector3(0.21f, 0.48f, 0)), gun.TransformPoint(p.right) - g * GunModel.RightTurn * GunModel.RightPalm, downR, g * GunModel.RightTurn);
    }

    public Vector3 Muzzle => gun.TransformPoint(held.Muzzle);
    public Vector3 Eject => gun.TransformPoint(held.Eject);
    public Vector3 Right => gun.right;

    public void Show(bool on)
    {
        shown = on;
        foreach (var r in renderers) if (r.enabled != on) r.enabled = on;
    }
}
