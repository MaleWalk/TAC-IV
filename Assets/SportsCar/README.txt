SPORTS CAR (Unity 6)

Try it: open Demo.unity and press Play.
Use it: drag SportsCar.prefab onto ground that has a collider.
Only the look, without driving: use SportsCarModel.prefab.

KEYS
W / S        gas / brake
A / D        steer
1 to 6, R    choose a gear     0 = neutral
E / Q        one gear up / down
G            automatic gears on or off
Space        handbrake
F            put the car upright
C            outside / driver view (needs SportsCarCamera on the camera)
Right mouse  look around

The materials change by themselves to fit URP, HDRP or the built-in renderer.
If they look pink: Tools > Sports Car > Fix Materials.
To drive it from your own script: turn off readKeyboard on SportsCarDrive, set go, turn and handbrake, and call Shift(gear). Reverse is -1, neutral is 0.
