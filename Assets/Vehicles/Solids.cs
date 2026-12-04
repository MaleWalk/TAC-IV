using Unity.Mathematics;
using UnityEngine;

// Lets vehicles bump into buildings and find roads.
public static class Solids
{
    static double3 Map(Vector3 p) => FloatingOrigin.Instance.ToMap(p);

    // If a point is inside a building: the closest wall.
    public static bool Wall(Vector3 p, out Vector3 point, out Vector3 normal)
    {
        double3 m = Map(p);
        bool inside = Ground.Wall(m.x, m.y, m.z, out float3 step, out float3 n) != 0;
        point = p + (Vector3)step;
        normal = n;
        return inside;
    }

    public static bool Inside(Vector3 p, float radius)
    {
        double3 m = Map(p);
        int i = Ground.Solid(m.x, m.y, m.z, radius);
        if (i < 0) i = Ground.Solid(m.x, m.y - radius, m.z, radius);
        if (i < 0) i = Ground.Roof(m.x, m.z, radius);                    // between the walls and the top of the roof
        if (i < 0) return false;
        Building b = Towns.GetBuilding(i);
        return p.y < b.ground + b.height + b.roof * 0.6f + radius;
    }

    // Right-hand lane of the closest main road.
    public static bool NearestRoad(double3 near, float most, out double3 map, out float heading)
    {
        map = near; heading = 0f;
        int found = Ground.NearestRoad(near.x, near.z, most);
        if (found < 0) return false;
        RoadSeg r = Towns.GetSeg(found);
        float2 dir = math.normalizesafe(r.b - r.a, new float2(0, 1)), at = math.lerp(r.a, r.b, 0.5f) + new float2(dir.y, -dir.x) * (r.half * 0.5f);
        map = new double3(at.x, 0, at.y);
        heading = math.degrees(math.atan2(dir.x, dir.y));
        return true;
    }
}
