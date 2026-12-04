using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Soldier with uniform, body armour, helmet and pack. The shapes are built once and shared by everybody.
// Parts: 0 cloth, 1 skin, 2 gear.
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
        if (!torso) BuildShapes();
        materials = new[] { cloth, skin, gear };
        Put(torso, body);
        for (int s = -1; s <= 1; s += 2)
        {
            var hip = Node("Hip", root, new Vector3(s * 0.11f, 0.95f, 0));
            var knee = Node("Knee", hip, new Vector3(0, -0.45f, 0));
            Put(s < 0 ? thighL : thighR, hip);
            Put(shin, knee);
            if (s < 0) { hipL = hip; kneeL = knee; } else { hipR = hip; kneeR = knee; }
        }
        armL = new ArmModel(body, cloth, gear, false, 0.29f, 0.30f, 0.115f, renderers);
        armR = new ArmModel(body, cloth, gear, true, 0.29f, 0.30f, 0.115f, renderers);
        gun = Node("Gun", body, Vector3.zero);
        this.gear = gear;
        SetWeapon(weapon);
        Pose(0f, 0f, false, 0f);
    }

    // Models of soldiers who are gone are kept for the next ones, because building one takes a while.
    static readonly Dictionary<Material, Stack<SoldierModel>> spare = new Dictionary<Material, Stack<SoldierModel>>();

    public static SoldierModel Take(Transform parent, Material cloth, Material skin, Material gear, int weapon)
    {
        while (spare.TryGetValue(cloth, out var stack) && stack.Count > 0)
        {
            var m = stack.Pop();
            if (!m.root) continue;                                   // lost with an old scene
            m.root.SetParent(parent, false);
            m.root.localPosition = Vector3.zero;
            m.root.localRotation = Quaternion.identity;
            m.root.gameObject.SetActive(true);
            m.stride = m.crouch = 0f;
            m.SetWeapon(weapon);
            m.Show(true);
            m.Pose(0f, 0f, false, 0f);
            return m;
        }
        return new SoldierModel(parent, cloth, skin, gear, weapon);
    }

    public void GiveBack()
    {
        if (!root) return;
        root.gameObject.SetActive(false);
        root.SetParent(null, false);
        root.gameObject.hideFlags = HideFlags.HideInHierarchy;
        if (!spare.TryGetValue(materials[0], out var stack)) spare[materials[0]] = stack = new Stack<SoldierModel>();
        stack.Push(this);
    }

    public static int Spare(Material cloth) => spare.TryGetValue(cloth, out var stack) ? stack.Count : 0;

    static Transform Node(string name, Transform parent, Vector3 p)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = p;
        return t;
    }

    static Mesh torso, thighL, thighR, shin;
    readonly Material[] materials;

    void Put(Mesh mesh, Transform parent)
    {
        var g = new GameObject("Shape", typeof(MeshFilter), typeof(MeshRenderer));
        g.transform.SetParent(parent, false);
        g.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterials = materials;
        renderers.Add(r);
    }

    static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);

    // Skin over ovals from bottom to top: height, half width, half depth, forward shift
    static void Body(MeshMaker m, int part, float power, int n, params float[] q)
    {
        var rings = new List<Vector3[]>();
        for (int i = 0; i < q.Length; i += 4) rings.Add(MeshMaker.Oval(P(0, q[i], q[i + 3]), Vector3.right, Vector3.forward, q[i + 1], q[i + 2], n, power));
        m.Loft(part, rings);
    }

    static void BuildShapes()
    {
        var m = new MeshMaker();
        // Jacket and trousers top
        Body(m, 0, 2.4f, 20, -0.10f, 0.10f, 0.095f, 0, -0.06f, 0.165f, 0.120f, 0, 0.02f, 0.170f, 0.125f, 0, 0.10f, 0.158f, 0.115f, 0, 0.14f, 0.164f, 0.120f, 0, 0.28f, 0.185f, 0.128f, 0, 0.40f, 0.205f, 0.122f, 0,
            0.47f, 0.205f, 0.105f, -0.005f, 0.52f, 0.165f, 0.085f, -0.01f, 0.555f, 0.095f, 0.075f, -0.01f, 0.585f, 0.076f, 0.074f, 0);
        Body(m, 0, 2f, 16, 0.56f, 0.078f, 0.076f, 0, 0.60f, 0.074f, 0.072f, 0.005f, 0.605f, 0.05f, 0.05f, 0.005f);                  // collar
        m.Mirror(() => m.Ball(0, P(0.200f, 0.465f, -0.002f), P(0.085f, 0.082f, 0.085f), 14));                                       // shoulders
        // Head: neck, skull and jaw
        Body(m, 1, 2f, 18, 0.55f, 0.055f, 0.06f, -0.005f, 0.61f, 0.054f, 0.060f, 0, 0.625f, 0.058f, 0.075f, 0.012f, 0.64f, 0.066f, 0.092f, 0.020f, 0.67f, 0.074f, 0.100f, 0.016f, 0.70f, 0.080f, 0.104f, 0.008f, 0.74f, 0.083f, 0.105f, 0f, 0.80f, 0.07f, 0.09f, 0f, 0.83f, 0.03f, 0.04f, 0f);
        m.Loft(1, new[] { MeshMaker.Oval(P(0, 0.728f, 0.103f), Vector3.right, Vector3.forward, 0.008f, 0.010f, 8), MeshMaker.Oval(P(0, 0.695f, 0.116f), Vector3.right, Vector3.forward, 0.015f, 0.017f, 8), MeshMaker.Oval(P(0, 0.685f, 0.108f), Vector3.right, Vector3.forward, 0.013f, 0.012f, 8) });      // nose
        m.Mirror(() =>
        {
            m.Ball(1, P(0.080f, 0.700f, -0.002f), P(0.013f, 0.030f, 0.020f), 10);                                                  // ears
            m.Ball(2, P(0.032f, 0.725f, 0.102f), P(0.013f, 0.008f, 0.010f), 8);                                                    // eyes
            m.Bar(2, 0.006f, 5, P(0.094f, 0.76f, 0.01f), P(0.079f, 0.68f, 0.035f), P(0.045f, 0.632f, 0.085f), P(0f, 0.628f, 0.108f));   // chin strap
        });
        m.Box(2, P(0, 0.658f, 0.117f), P(0.045f, 0.008f, 0.012f), 0.003f);
        // Helmet with cover, brim and fittings
        Body(m, 0, 2.2f, 24, 0.735f, 0.122f, 0.135f, -0.012f, 0.75f, 0.128f, 0.140f, -0.012f, 0.775f, 0.126f, 0.139f, -0.010f, 0.81f, 0.117f, 0.130f, -0.008f, 0.84f, 0.095f, 0.108f, -0.008f, 0.858f, 0.062f, 0.072f, -0.008f, 0.866f, 0.02f, 0.025f, -0.008f);
        Body(m, 2, 2.2f, 24, 0.732f, 0.119f, 0.132f, -0.012f, 0.738f, 0.131f, 0.143f, -0.012f, 0.748f, 0.130f, 0.142f, -0.012f, 0.75f, 0.11f, 0.12f, -0.012f);
        m.Box(0, P(0, 0.752f, 0.130f), P(0.15f, 0.014f, 0.05f), Quaternion.Euler(12, 0, 0), 0.006f);
        m.Box(2, P(0, 0.797f, 0.120f), P(0.05f, 0.045f, 0.022f), Quaternion.Euler(-18, 0, 0), 0.008f);
        m.Mirror(() =>
        {
            m.Box(2, P(0.124f, 0.760f, -0.01f), P(0.016f, 0.022f, 0.14f), 0.005f);                                                 // side rails
            m.Ball(2, P(0.102f, 0.700f, -0.005f), P(0.028f, 0.042f, 0.036f), 12);                                                  // ear covers
        });
        for (int i = -4; i <= 4; i++)                                                                                            // goggles worn on the helmet
        {
            var q = Quaternion.Euler(0, i * 11, 0);
            m.Box(2, P(0, 0.815f, -0.01f) + q * P(0, 0, 0.126f), P(0.028f, 0.045f, 0.028f), q * Quaternion.Euler(-28, 0, 0), 0.006f);
        }

        // Armour vest
        Body(m, 2, 3f, 22, 0.09f, 0.168f, 0.130f, 0, 0.11f, 0.180f, 0.142f, 0, 0.26f, 0.195f, 0.150f, 0, 0.37f, 0.185f, 0.148f, 0, 0.44f, 0.140f, 0.132f, -0.002f, 0.455f, 0.12f, 0.115f, -0.002f);
        m.Box(2, P(0, 0.31f, 0.150f), P(0.25f, 0.26f, 0.030f), Quaternion.Euler(-4, 0, 0), 0.02f);
        m.Mirror(() =>
        {
            m.Bar(2, 0.026f, 8, P(0.105f, 0.40f, 0.135f), P(0.115f, 0.50f, 0.075f), P(0.115f, 0.525f, 0.0f), P(0.115f, 0.48f, -0.09f));     // shoulder straps
            m.Box(2, P(0.188f, 0.22f, 0.01f), P(0.045f, 0.17f, 0.15f), 0.018f);                                                    // side pouches
            m.Box(0, P(0.195f, 0.05f, -0.03f), P(0.07f, 0.13f, 0.12f), 0.025f);
        });
        for (int i = -1; i <= 1; i++)                                                                                            // magazine pouches
        {
            m.Box(0, P(i * 0.083f, 0.195f, 0.178f), P(0.072f, 0.15f, 0.045f), 0.014f);
            m.Box(2, P(i * 0.083f, 0.262f, 0.181f), P(0.070f, 0.035f, 0.050f), 0.010f);
            m.Box(2, P(i * 0.083f, 0.292f, 0.182f), P(0.030f, 0.05f, 0.012f), 0.004f);
        }
        for (int i = 0; i < 3; i++) m.Box(2, P(0, 0.335f + i * 0.034f, 0.170f - i * 0.003f), P(0.21f, 0.014f, 0.010f), 0.003f);
        m.Box(2, P(-0.085f, 0.41f, 0.162f), P(0.055f, 0.11f, 0.04f), 0.012f);                                                      // radio
        m.Rod(2, P(-0.105f, 0.45f, 0.165f), P(-0.118f, 0.62f, 0.14f), 0.005f, 0.003f, 5);
        // Belt, bottle, pack with pockets and a rolled mat
        Body(m, 2, 2.4f, 20, 0.00f, 0.172f, 0.126f, 0, 0.01f, 0.178f, 0.133f, 0, 0.05f, 0.176f, 0.131f, 0, 0.06f, 0.16f, 0.115f, 0);
        m.Box(2, P(0, 0.03f, 0.135f), P(0.06f, 0.045f, 0.016f), 0.005f);
        m.Rod(0, P(-0.15f, -0.05f, -0.13f), P(-0.15f, 0.06f, -0.13f), 0.045f, 0.045f, 12);
        m.Rod(2, P(-0.15f, 0.06f, -0.13f), P(-0.15f, 0.085f, -0.13f), 0.020f, 0.020f, 10);
        m.Block(2, 0, 0.10f, 0.135f, -0.29f, -0.12f, 0.50f, 0.115f, -0.25f, -0.10f, 0.05f, 3);
        m.Block(0, 0, 0.12f, 0.095f, -0.335f, -0.25f, 0.31f, 0.085f, -0.315f, -0.25f, 0.03f, 2);
        m.Mirror(() => { m.Block(0, 0.145f, 0.12f, 0.032f, -0.26f, -0.15f, 0.34f, 0.028f, -0.24f, -0.15f, 0.02f, 2); m.Box(2, P(0.055f, 0.36f, -0.278f), P(0.02f, 0.26f, 0.02f), 0.005f); });
        m.Rod(0, P(-0.16f, 0.545f, -0.17f), P(0.16f, 0.545f, -0.17f), 0.055f, 0.055f, 14);
        m.Mirror(() => m.Rod(2, P(0.08f, 0.545f, -0.17f), P(0.10f, 0.545f, -0.17f), 0.058f, 0.058f, 14));
        torso = m.Finish("Soldier body", 3, 50f);

        thighL = Thigh(-1f);
        thighR = Thigh(1f);

        // Lower leg, knee pad and boot
        m = new MeshMaker();
        Body(m, 0, 2.2f, 16, -0.36f, 0.050f, 0.054f, 0, -0.33f, 0.064f, 0.068f, -0.002f, -0.30f, 0.060f, 0.064f, -0.004f, -0.22f, 0.067f, 0.072f, -0.014f, -0.12f, 0.073f, 0.078f, -0.012f, -0.03f, 0.070f, 0.074f, 0, 0.03f, 0.068f, 0.070f, 0, 0.07f, 0.045f, 0.045f, 0);
        Body(m, 2, 2.4f, 16, -0.45f, 0.050f, 0.060f, -0.005f, -0.40f, 0.053f, 0.062f, -0.005f, -0.34f, 0.056f, 0.060f, -0.002f, -0.325f, 0.050f, 0.053f, -0.002f);
        var boot = new List<Vector3[]>();
        foreach (var (z, w, top) in new[] { (-0.085f, 0.030f, -0.40f), (-0.07f, 0.044f, -0.385f), (0.0f, 0.048f, -0.375f), (0.06f, 0.049f, -0.405f), (0.13f, 0.051f, -0.432f), (0.175f, 0.040f, -0.448f), (0.195f, 0.018f, -0.462f) })
            boot.Add(MeshMaker.Rect(P(0, (top - 0.49f) * 0.5f, z), Vector3.right, Vector3.up, w, (top + 0.49f) * 0.5f, 0.03f, 3));
        m.Loft(2, boot);
        m.Plan(2, -0.50f, -0.478f, -0.035f, -0.09f, -0.052f, -0.06f, -0.048f, 0.02f, -0.056f, 0.12f, -0.040f, 0.185f, 0f, 0.203f, 0.040f, 0.185f, 0.056f, 0.12f, 0.048f, 0.02f, 0.052f, -0.06f, 0.035f, -0.09f);
        m.Loft(2, new[] { MeshMaker.Rect(P(0, -0.01f, 0.055f), Vector3.right, Vector3.up, 0.068f, 0.085f, 0.03f, 2), MeshMaker.Rect(P(0, -0.01f, 0.085f), Vector3.right, Vector3.up, 0.056f, 0.070f, 0.03f, 2), MeshMaker.Rect(P(0, -0.01f, 0.096f), Vector3.right, Vector3.up, 0.030f, 0.040f, 0.02f, 2) });
        foreach (float y in new[] { 0.035f, -0.06f }) Body(m, 2, 2.2f, 16, y, 0.065f, 0.068f, -0.002f, y + 0.005f, 0.074f, 0.079f, -0.002f, y + 0.022f, 0.074f, 0.078f, -0.002f, y + 0.027f, 0.065f, 0.068f, -0.002f);
        shin = m.Finish("Soldier lower leg", 3, 50f);
    }

    static Mesh Thigh(float s)
    {
        var m = new MeshMaker();
        Body(m, 0, 2.2f, 16, -0.50f, 0.045f, 0.045f, 0, -0.46f, 0.070f, 0.072f, 0, -0.40f, 0.072f, 0.076f, 0, -0.34f, 0.076f, 0.080f, 0, -0.30f, 0.080f, 0.086f, 0, -0.15f, 0.090f, 0.100f, 0, 0.0f, 0.092f, 0.108f, 0, 0.05f, 0.075f, 0.09f, 0);
        m.Box(0, P(s * 0.088f, -0.24f, 0), P(0.035f, 0.17f, 0.13f), 0.012f);                                   // pocket
        m.Box(0, P(s * 0.092f, -0.165f, 0), P(0.040f, 0.04f, 0.135f), 0.010f);
        if (s > 0)                                                                                             // pistol
        {
            m.Box(2, P(0.110f, -0.16f, 0.01f), P(0.035f, 0.20f, 0.07f), Quaternion.Euler(-6, 0, 0), 0.012f);
            m.Box(2, P(0.112f, -0.045f, -0.02f), P(0.028f, 0.08f, 0.04f), Quaternion.Euler(-14, 0, 0), 0.008f);
            Body(m, 2, 2.2f, 16, -0.215f, 0.08f, 0.09f, 0, -0.21f, 0.091f, 0.099f, 0, -0.18f, 0.094f, 0.102f, 0, -0.175f, 0.08f, 0.09f, 0);
        }
        return m.Finish("Soldier upper leg", 3, 50f);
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
        if (on == shown) return;
        shown = on;
        foreach (var r in renderers) r.enabled = on;
    }
}
