using Unity.Mathematics;
using UnityEngine;

// Ground under wheels and feet. Uses the same 2 m grid the graphics card draws, so wheels touch what you see.
public static class GroundSampler
{
    // Height and facing direction of the ground at a Unity position.
    public static float Sample(Vector3 world, out Vector3 normal)
    {
        double3 p = FloatingOrigin.Instance.ToMap(world);
        Ground.Stand(p.x, p.y, p.z, CDLODTerrain.Instance.settings, out float4 spot);
        normal = new Vector3(spot.x, spot.y, spot.z);
        return spot.w;
    }
}
