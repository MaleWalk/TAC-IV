using System.Collections.Generic;
using UnityEngine;

// Truck, tank and ship shapes built in code.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public partial class VehicleModels : MonoBehaviour
{
    public enum Shape { Truck, Wheel, PatrolBoat, Frigate, TruckMount, TruckGun, BoatMount, BoatGun, ShipMount, ShipGun, CloseMount, CloseGun, Tank, TankMount, TankGun, TruckAmmo, CloseBarrels, TankWheel, Sprocket }
    public Shape shape;
    public float wheelRadius = 0.42f;

    static readonly Dictionary<(Shape, float), Mesh> made = new Dictionary<(Shape, float), Mesh>();

    void Awake()
    {
        // Wheels of the same size share one shape
        if (!made.TryGetValue((shape, wheelRadius), out var mesh) || !mesh) made[(shape, wheelRadius)] = mesh = Build();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    Mesh Build()
    {
        var m = new MeshMaker();
        switch (shape)
        {
            case Shape.Truck: Truck(m); break;
            case Shape.Tank: Tank(m); break;
            case Shape.TankMount: TankMount(m); break;
            case Shape.TankGun: TankGun(m); break;
            case Shape.TruckMount: TruckMount(m); break;
            case Shape.TruckGun: TruckGun(m); break;
            case Shape.TruckAmmo: TruckAmmo(m); break;
            case Shape.PatrolBoat: PatrolBoat(m); break;
            case Shape.BoatMount: BoatMount(m); break;
            case Shape.BoatGun: BoatGun(m); break;
            case Shape.Frigate: Frigate(m); break;
            case Shape.ShipMount: ShipMount(m); break;
            case Shape.ShipGun: ShipGun(m); break;
            case Shape.CloseMount: CloseMount(m); break;
            case Shape.CloseGun: CloseGun(m); break;
            case Shape.CloseBarrels: CloseBarrels(m); break;
            case Shape.Wheel: TruckWheel(m, wheelRadius); break;
            case Shape.TankWheel: TankWheel(m, wheelRadius); break;
            case Shape.Sprocket: Sprocket(m, wheelRadius); break;
        }
        var mesh = m.Finish(shape.ToString(), 6);
        if (shape == Shape.Tank)                 // so the turret and tracks can be hit too
        {
            var b = mesh.bounds;
            b.Encapsulate(new Vector3(0, 1.35f, 0));
            b.Encapsulate(new Vector3(0, -1f, 0));
            mesh.bounds = b;
        }
        return mesh;
    }
}
