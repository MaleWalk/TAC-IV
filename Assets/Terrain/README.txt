TERRAIN WORLD (Unity 6, URP)

A whole world made while you play: 1000 x 1000 km of mountains, rivers, towns and roads, forests, grass, rocks,
the sea, sky, clouds and weather. Nothing is stored; it is all worked out from numbers.

Try it: open Demo/WorldDemo.unity and press Play. Making the world takes 10 to 30 seconds.
For the best look: Tools > Terrain > Set Up URP For The World (longer shadows, HDR colour; changes your URP asset).

KEYS IN THE DEMO
Right mouse      look around
W A S D, Q / E   fly          Shift = 5 times faster      Mouse wheel = change speed

WHAT IS IN IT
- Ground with photo textures, made in tiles around the camera (CDLODTerrain, TerrainGen).
- Rivers that run to the sea, with banks, beds and foam (Rivers, RiverRenderer).
- Towns, roads, street lamps and power lines; buildings can be broken (Towns, TownBuilder, TownRenderer, Destruction).
- Trees, grass and rocks placed on the graphics card (TreeRenderer, GrassRenderer, RockRenderer).
- The sea with FFT waves, sun glare, wakes and splashes (Ocean, SeaFoam).
- Sky, clouds, rain, snow, fog, lightning and time of day (WorldWeather, CloudRenderer).
- Sun rays, auto exposure and light bouncing off the ground (PictureEffects, RealtimeGI).
- A floating origin: the world moves in steps of 4096 m so far-away places stay sharp (FloatingOrigin).

FOR YOUR OWN GAME
- Copy the scene's objects, or run Tools > Terrain > Rebuild Demo Scene and change it.
- Height of the ground: CDLODTerrain.Instance.GroundHeight(position). Water: WaterLevel(position).
- Your player, sounds, smoke and damage plug in through WorldHooks (see WorldHooks.cs). All optional.
- Boats leave wakes if they have IWakeMaker and are in SeaFoam.Boats. Splashes: SeaFoam.Instance.Splash(...).
- The world starts switched off and WorldStarter makes it behind a loading text. Your own menu can do the same:
  run terrain.Prepare() with a WorldLoader, then switch the world on.

NEEDS
- URP with a graphics card that has compute shaders (DirectX 11/12, Vulkan or Metal).
- Packages: Burst, Collections, Mathematics (URP brings them) and the Input System.
- The scripts use their own assembly (TerrainWorld) which allows unsafe code, so no project setting is needed.
- Not for the built-in renderer or HDRP.
- The Taiwan map is not in this package (its data is large). Without it you get the made-up world.
