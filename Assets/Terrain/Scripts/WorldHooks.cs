using System;
using UnityEngine;

// The world (ground, towns, rivers, sea, weather) works on its own. A game can plug in here to add sounds, smoke and
// damage, and to say where the player is. Everything here is optional: left empty, nothing happens.
public static class WorldHooks
{
    // What the player drives or is. Street lamps light up around it.
    public static Func<Transform> Player;
    // How fast the player moves, so rain streaks lean the right way.
    public static Func<Vector3> PlayerVelocity;
    // A sound: kind (2 big blast, 3 blast, 6 building falling), place, volume.
    public static Action<int, Vector3, float> Sound;
    // A puff of smoke or dust: place, velocity, seconds it lasts, size at the start, size at the end, colour.
    public static Action<Vector3, Vector3, float, float, float, Color> Cloud;
    // A building came down at 'middle'. hurt(p) is the damage for something at Unity position p (0 = safe).
    public static Action<Func<Vector3, float>, Vector3, object> Crushed;
}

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
