using UnityEngine;
using UnityEngine.Rendering;

// Grass, ferns and flowers around the camera. The graphics card plants and draws them.
[DefaultExecutionOrder(112)]
public class GrassRenderer : MonoBehaviour
{
    const int Near = 60000, Far = 90000, BladesNear = 6, BladesFar = 5;

    public Camera cam;
    public Material material;
    public ComputeShader placer;
    [Range(0f, 1f)] public float density = 1f;

    ComputeBuffer near, far;
    GraphicsBuffer nearArgs, farArgs;
    MaterialPropertyBlock nearProps, farProps;
    readonly Plane[] planes = new Plane[6];
    readonly Vector4[] planeVectors = new Vector4[6];

    // For tests. Slow.
    public uint[] ReadCounts()
    {
        var a = new uint[4]; var r = new uint[2];
        nearArgs.GetData(a); r[0] = a[1];
        farArgs.GetData(a); r[1] = a[1];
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
        near = new ComputeBuffer(Near, 48, ComputeBufferType.Append);
        far = new ComputeBuffer(Far, 48, ComputeBufferType.Append);
        nearArgs = Args(BladesNear * 9);
        farArgs = Args(BladesFar * 3);
        nearProps = new MaterialPropertyBlock();
        nearProps.SetBuffer("_Tufts", near); nearProps.SetInt("_BladeVerts", 9); nearProps.SetFloat("_Widen", 1f);
        farProps = new MaterialPropertyBlock();
        farProps.SetBuffer("_Tufts", far); farProps.SetInt("_BladeVerts", 3); farProps.SetFloat("_Widen", 2.6f);
    }

    void OnDestroy() { near?.Release(); far?.Release(); nearArgs?.Release(); farArgs?.Release(); }

    void LateUpdate()
    {
        Vector3 c = cam.transform.position;
        if (density <= 0f || c.y - CDLODTerrain.Instance.GroundHeight(c) > 130f) return;
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        for (int i = 0; i < 6; i++) planeVectors[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);

        near.SetCounterValue(0); far.SetCounterValue(0);
        placer.SetBuffer(0, "_Near", near);
        placer.SetBuffer(0, "_Far", far);
        placer.SetVectorArray("_Planes", planeVectors);
        placer.SetVector("_CamPos", c);
        // Three rings, each twice as wide as the last
        for (int r = 0; r < 3; r++)
        {
            float step = 0.25f * (1 << r);
            placer.SetVector("_Ring", new Vector4(step, step * 127f, r == 0 ? 1 : 0, density * (1f)));
            placer.Dispatch(0, 32, 32, 1);
        }
        GraphicsBuffer.CopyCount(near, nearArgs, 4);
        GraphicsBuffer.CopyCount(far, farArgs, 4);
        Draw(c, nearArgs, nearProps);
        Draw(c, farArgs, farProps);
    }

    void Draw(Vector3 c, GraphicsBuffer args, MaterialPropertyBlock props)
    {
        var rp = new RenderParams(material)
        {
            worldBounds = new Bounds(c, Vector3.one * 600f), matProps = props,
            shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, args);
    }
}
