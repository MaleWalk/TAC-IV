OCEAN KIT (Unity 6, URP)

Try it: open Demo/OceanDemo.unity and press Play.
Use it: add the Ocean script to any object and press Play. It finds the main camera by itself.

KEYS IN THE DEMO
Right mouse        look around
W A S D, Q / E     fly        Shift = faster
Left click         a bomb where the mouse points
Space              a small shell
1 / 2 / 3          calm, normal or rough sea
Z / X              turn the wind
T                  time of day

WHAT IS IN IT
- Endless sea that follows the camera, out to 60 km.
- The 12 biggest waves are added one by one; all smaller waves (26 m down to 7 cm) come from an FFT on the
  graphics card. Far away, waves too small to see make the water rougher instead of sparkling.
- Bright sun glare, sky reflection, light through the wave tops, white caps in a strong wind.
- Wakes and bow waves behind boats. The bow waves lift the water. Close to the camera the wakes are sharp
  (25 cm a pixel), with churned white water. White water runs along the hull, and fast boats throw spray
  off the bow.
- Foam and a ring wave where something hits the water (SplashEffect), with spray and mist.
- Shallow water, calm water and foam along the shore if you give the Ocean a Unity Terrain (the "shore" field).

FOR YOUR OWN GAME
- Height of the water anywhere: Ocean.Instance.WaveHeight(position). Floating things can use it.
- Boats: put the Boat script on your model (pivot at the waterline). It floats, leaves a wake and throws
  spray off the bow at speed (untick Bow Spray to stop that).
  Your own boat script can leave a wake too: add IWakeMaker to it and put it in SeaFoam.Boats.
  For bow spray from your own script, call SplashEffect.BowSpray as Boat does.
- Splashes: SplashEffect.Spawn(position, size). Size 1 = a big bomb, 0.15 = a shell.
  Only foam and the ring wave, without spray: SeaFoam.Instance.Splash(position, startSize, endSize, seconds).
- Colours: change them on Materials/Ocean.mat.
- Floating origin: if your game moves the whole world, call Ocean.Instance.Shift(move). Moves of 4096 m keep
  every wave in place.

NEEDS
- URP (Universal Render Pipeline) and a graphics card with compute shaders (any DirectX 11/12, Vulkan or Metal one).
  Without compute shaders, only the big waves are drawn.
- Not for the built-in renderer or HDRP: the shaders are written for URP.
- The demo scene can be made again with Tools > Ocean Kit > Build Demo Scene.
