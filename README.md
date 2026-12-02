# TAC-IV

A combat simulator made in Unity. Play on the real **Taiwan** at true size, with every road, highway and city, or on a made-up 524 km world. Light bounces in real time. Fly a jet, drive cars or a tank, sail ships, or walk as a soldier.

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
| All | Left mouse = fire, Right mouse = aim, G = reload (soldier: R), Esc or R = choose vehicle, C = camera, M = map (+ - zoom), N = weather and time of day |

## Choose a map

In the main menu: **Map** (Taiwan or made-up world) and **Start in** (14 places, from Taipei to Penghu).

## How it works

Each system has its own document: **https://github.com/MaleWalk/TAC-IV-docs**

The game scene is built from code: **Tools > Terrain > Rebuild Combat Sim Scene**. This replaces the scene, so put changes into `Assets/Terrain/Editor/CombatSceneSetup.cs`.

## Map data credits

- Roads, buildings, rivers and names: © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright), ODbL. The files in `Assets/StreamingAssets/Taiwan` are a derived database under ODbL.
- Heights: produced using Copernicus WorldDEM-30 © DLR e.V. 2010–2014 and © Airbus Defence and Space GmbH 2014–2018, provided under COPERNICUS by the European Union and ESA; all rights reserved.
- Land cover: © ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data (2021) processed by ESA WorldCover consortium, CC BY 4.0.
