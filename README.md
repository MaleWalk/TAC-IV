# Test Terrain

A combat simulator made in Unity, on a 524 km × 524 km world. Fly a jet, drive cars or a tank, sail ships, or walk as a soldier.

## Open it

1. Install Unity **6000.4.9f1** (URP).
2. Clone or download this repository.
3. Add the folder in Unity Hub and open it. The first time takes a few minutes.
4. Open `Assets/Scenes/CombatSim.unity` and press Play.

Tested on Windows with DirectX 12 and an RTX 3070. VR is not built yet.

## Keys

| | |
|---|---|
| Jet | Arrows = pitch and roll, A/D = yaw, W/S = throttle |
| Car, tank | W/S = go and brake, A/D = steer, Space = handbrake |
| Ship | W/S = throttle, A/D = rudder, X = stop |
| Soldier | WASD, mouse, Shift = run, Ctrl = crouch, Space = jump, 1–4 = weapon |
| All | Left mouse = fire, Esc or R = choose vehicle (soldier: R = reload), C = camera, N = weather |

## How it works

Each system has its own document: **https://github.com/MaleWalk/test-terrain-docs**

The game scene is built from code: **Tools > Terrain > Rebuild Combat Sim Scene**. This replaces the scene, so put changes into `Assets/Terrain/Editor/CombatSceneSetup.cs`.
