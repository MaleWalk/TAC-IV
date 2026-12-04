using UnityEngine;
using UnityEngine.Rendering;

// Rocks around the camera: in river beds, on and below cliffs, on rocky shores, in woods. The graphics card places and draws them.
[DefaultExecutionOrder(113)]
public class RockRenderer : MonoBehaviour
{
    const int Lods = RockMeshes.Lods, ShadowLod = 2, Stride = 48;
    static readonly int[] Capacity = { 800, 4000, 16000, 40000 };
    const int Casters = 8000;
    // Spacing, how far, smallest, biggest (metres)
    static readonly Vector4[] Rings = { new Vector4(0.5f, 22f, 0.07f, 0.2f), new Vector4(1f, 47f, 0.16f, 0.55f), new Vector4(4f, 190f, 0.5f, 1.5f), new Vector4(16f, 820f, 1.4f, 4.2f) };

    public Camera cam;
    public Material material;
    public ComputeShader placer;
    [Range(0f, 2f)] public float amount = 1f;

    readonly ComputeBuffer[] rocks = new ComputeBuffer[Lods], meshes = new ComputeBuffer[Lods];
    readonly GraphicsBuffer[] args = new GraphicsBuffer[Lods];
    readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[Lods];
    ComputeBuffer casters;
    GraphicsBuffer casterArgs;
    MaterialPropertyBlock casterProps;
    readonly Plane[] planes = new Plane[6];
    readonly Vector4[] planeVectors = new Vector4[6];
    static readonly int[] RockIds = { Shader.PropertyToID("_Rocks0"), Shader.PropertyToID("_Rocks1"), Shader.PropertyToID("_Rocks2"), Shader.PropertyToID("_Rocks3") };
    static readonly int CastersId = Shader.PropertyToID("_Casters"), PlanesId = Shader.PropertyToID("_Planes"), CamId = Shader.PropertyToID("_CamPos"), RingId = Shader.PropertyToID("_Ring"), RulesId = Shader.PropertyToID("_RockRules");

    // For tests. Slow. The last number is how many throw shadows.
    public uint[] ReadCounts()
    {
        var a = new uint[4];
        var r = new uint[Lods + 1];
        for (int l = 0; l < Lods; l++) { args[l].GetData(a); r[l] = a[1]; }
        casterArgs.GetData(a); r[Lods] = a[1];
        return r;
    }

    static GraphicsBuffer Args(int verts)
    {
        var b = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 1, GraphicsBuffer.IndirectDrawArgs.size);
        b.SetData(new uint[] { (uint)verts, 0, 0, 0 });
        return b;
    }

    void Start()
    {
        casters = new ComputeBuffer(Casters, Stride, ComputeBufferType.Append);
        casterProps = new MaterialPropertyBlock();
        for (int l = 0; l < Lods; l++)
        {
            var verts = RockMeshes.Build(l, out int perRock);
            meshes[l] = new ComputeBuffer(verts.Length, 24);
            meshes[l].SetData(verts);
            rocks[l] = new ComputeBuffer(Capacity[l], Stride, ComputeBufferType.Append);
            args[l] = Args(perRock);
            props[l] = new MaterialPropertyBlock();
            SetUp(props[l], meshes[l], rocks[l], perRock);
            if (l != ShadowLod) continue;
            casterArgs = Args(perRock);
            SetUp(casterProps, meshes[l], casters, perRock);
        }
    }

    static void SetUp(MaterialPropertyBlock p, ComputeBuffer mesh, ComputeBuffer list, int perRock)
    {
        p.SetBuffer("_RockVerts", mesh);
        p.SetBuffer("_Rocks", list);
        p.SetInt("_VertsPerRock", perRock);
    }

    void OnDestroy()
    {
        for (int l = 0; l < Lods; l++) { rocks[l]?.Release(); meshes[l]?.Release(); args[l]?.Release(); }
        casters?.Release(); casterArgs?.Release();
    }

    void LateUpdate()
    {
        Vector3 c = cam.transform.position;
        float high = c.y - CDLODTerrain.Instance.GroundHeight(c);
        if (amount <= 0f || high > Rings[Rings.Length - 1].y + 300f) return;       // too high to see any
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        for (int i = 0; i < 6; i++) planeVectors[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);

        for (int l = 0; l < Lods; l++)
        {
            rocks[l].SetCounterValue(0);
            placer.SetBuffer(0, RockIds[l], rocks[l]);
        }
        casters.SetCounterValue(0);
        placer.SetBuffer(0, CastersId, casters);
        placer.SetVectorArray(PlanesId, planeVectors);
        placer.SetVector(CamId, c);
        for (int r = 0; r < Rings.Length; r++)
        {
            int groups = Mathf.CeilToInt(Rings[r].y * 2f / Rings[r].x / 8f);
            if (high > Rings[r].y + 100f && r < Rings.Length - 1) continue;
            placer.SetVector(RingId, Rings[r]);
            placer.SetVector(RulesId, new Vector4(amount, groups * 4f, 260f, 0f));
            placer.Dispatch(0, groups, groups, 1);
        }
        for (int l = 0; l < Lods; l++)
        {
            GraphicsBuffer.CopyCount(rocks[l], args[l], 4);
            Draw(c, args[l], props[l], ShadowCastingMode.Off);
        }
        GraphicsBuffer.CopyCount(casters, casterArgs, 4);
        Draw(c, casterArgs, casterProps, ShadowCastingMode.ShadowsOnly);
    }

    void Draw(Vector3 c, GraphicsBuffer args, MaterialPropertyBlock props, ShadowCastingMode shadows)
    {
        var rp = new RenderParams(material) { worldBounds = new Bounds(c, Vector3.one * 2400f), matProps = props, shadowCastingMode = shadows, receiveShadows = false };
        Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, args);
    }
}
