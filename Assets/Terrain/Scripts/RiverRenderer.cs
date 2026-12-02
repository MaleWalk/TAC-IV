using Unity.Mathematics;
using UnityEngine;

// Draws the water of rivers close to the camera. The list is rebuilt when the camera has moved a bit.
[DefaultExecutionOrder(106)]
public class RiverRenderer : MonoBehaviour
{
    const int Most = 16384;
    const float Near = 7000f, Most1 = 26000f, Refresh = 400f;

    public Camera cam;
    public Material material;

    struct Piece { public float2 a, b, sideA, sideB; public float levelA, levelB, halfA, halfB, distance, fadeA, fadeB, slopeA, slopeB; }

    readonly Piece[] pieces = new Piece[Most];
    ComputeBuffer buffer;
    MaterialPropertyBlock props;
    double2 builtAt = double.MaxValue;
    int builtShift = -1;
    float range;

    public int Drawn { get; private set; }

    void Start()
    {
        buffer = new ComputeBuffer(Most, 68);
        props = new MaterialPropertyBlock();
        props.SetBuffer("_Pieces", buffer);
    }

    void OnDestroy() => buffer?.Release();

    void LateUpdate()
    {
        var origin = FloatingOrigin.Instance;
        if (Rivers.Count == 0) return;
        double2 here = origin.ToMap(cam.transform.position).xz;
        float want = Mathf.Clamp(WorldWeather.FogDistance, Near, Most1);      // further when high up
        if (math.any(math.abs(here - builtAt) > Refresh) || builtShift != origin.ShiftCount || want > range * 1.15f || want < range * 0.75f)
        {
            range = Mathf.Min(want * 1.05f, Most1);
            Collect(here, origin);
        }
        if (Drawn == 0) return;

        material.SetFloat("_WaveTime", Time.time % 4096f);
        var rp = new RenderParams(material)
        {
            worldBounds = new Bounds(cam.transform.position, Vector3.one * 60000f), matProps = props,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, Drawn);
    }

    void Collect(double2 here, FloatingOrigin origin)
    {
        builtAt = here; builtShift = origin.ShiftCount;
        Drawn = 0;
        var o = new float2(origin.X, origin.Z);
        for (int i = 0; i < Rivers.Count && Drawn < Most; i++)
        {
            RiverSeg s = Rivers.Get(i);
            float2 d = (float2)((double2)s.a - here);
            float far = math.dot(d, d);
            if (far > range * range) continue;
            if (far > Near * Near && math.max(s.halfA, s.halfB) * 1600f < math.sqrt(far)) continue;      // too thin to see
            var w = Rivers.Draw[i];
            pieces[Drawn++] = new Piece
            {
                a = s.a - o, b = s.b - o, sideA = w.sideA, sideB = w.sideB, levelA = s.levelA, levelB = s.levelB,
                halfA = s.halfA, halfB = s.halfB, distance = w.distance, fadeA = w.fadeA, fadeB = w.fadeB, slopeA = w.slopeA, slopeB = w.slopeB
            };
        }
        buffer.SetData(pieces, 0, 0, math.max(Drawn, 1));
    }
}
