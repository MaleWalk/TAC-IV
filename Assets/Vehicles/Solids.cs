using Unity.Mathematics;
using UnityEngine;

// Lets vehicles bump into buildings and find roads.
public static class Solids
{
    static double3 Map(Vector3 p) => FloatingOrigin.Instance.ToMap(p);

    // If a point is inside a building: the closest wall.
    public static bool Wall(Vector3 p, out Vector3 point, out Vector3 normal)
    {
        point = normal = Vector3.zero;
        double3 m = Map(p);
        int i = Towns.FindBuilding(m.x, m.z, 0f, out float2 local);
        if (i < 0) return false;
        Building b = Towns.GetBuilding(i);
        if (p.y > b.ground + b.height || p.y < b.ground - 5f) return false;
        float2 room = b.half - math.abs(local);
        float2 side = new float2(b.axis.y, -b.axis.x);
        float2 n = room.x < room.y ? side * math.sign(local.x) : b.axis * math.sign(local.y);
        normal = new Vector3(n.x, 0, n.y);
        point = p + normal * math.min(room.x, room.y);
        return true;
    }

    public static bool Inside(Vector3 p, float radius)
    {
        double3 m = Map(p);
        int i = Towns.FindBuilding(m.x, m.z, radius, out _);
        if (i < 0) return false;
        Building b = Towns.GetBuilding(i);
        return p.y < b.ground + b.height + b.roof * 0.6f + radius;
    }

    // Right-hand lane of the closest main road.
    public static bool NearestRoad(double3 near, float most, out double3 map, out float heading)
    {
        map = near; heading = 0f;
        double best = (double)most * most;
        int found = -1;
        var p = (float2)near.xz;
        ref var data = ref Towns.Raw;
        if (data.real != 0)
        {
            // Look in squares further and further out
            int2 c = (int2)math.floor(p / Towns.SegSquare);
            int rings = (int)(most / Towns.SegSquare) + 1, grid = Towns.SegGrid;
            for (int ring = 0; ring <= rings && (found < 0 || (ring - 1) * Towns.SegSquare < math.sqrt(best)); ring++)
                for (int z = -ring; z <= ring; z++)
                    for (int x = -ring; x <= ring; x += math.abs(z) == ring ? 1 : math.max(2 * ring, 1))
                    {
                        int2 q = c + new int2(x, z);
                        if (math.any(q < 0) || math.any(q >= grid)) continue;
                        for (int k = data.segStart[q.y * grid + q.x]; k < data.segStart[q.y * grid + q.x + 1]; k++)
                        {
                            RoadSeg s = data.segs[data.segList[k]];
                            if (s.Kind != RoadSeg.Main || s.IsBridge || s.IsTunnel || s.half < 2.8f) continue;
                            double d = math.distancesq((s.a + s.b) * 0.5f, p);
                            if (d < best) { best = d; found = data.segList[k]; }
                        }
                    }
        }
        else for (int i = 0; i < Towns.SegCount; i++)
        {
            RoadSeg s = Towns.GetSeg(i);
            if (s.Kind != RoadSeg.Main || s.IsBridge) continue;
            double d = math.distancesq(s.a, p);
            if (d < best) { best = d; found = i; }
        }
        if (found < 0) return false;
        RoadSeg r = Towns.GetSeg(found);
        float2 dir = math.normalizesafe(r.b - r.a, new float2(0, 1)), at = math.lerp(r.a, r.b, 0.5f) + new float2(dir.y, -dir.x) * (r.half * 0.5f);
        map = new double3(at.x, 0, at.y);
        heading = math.degrees(math.atan2(dir.x, dir.y));
        return true;
    }
}
