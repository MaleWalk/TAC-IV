using UnityEngine;

namespace OceanKit
{
    // Anything that leaves a wake on the water. Add it to SeaFoam.Boats while it sails.
    public interface IWakeMaker
    {
        Transform transform { get; }
        bool isActiveAndEnabled { get; }
        float Length { get; }          // metres
        float Width { get; }           // metres
        float SpeedNow { get; }        // metres a second, forwards
        bool Aground { get; }
    }
}
