using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class CombatSceneSetup
{
    const string ScenePath = "Assets/Scenes/CombatSim.unity";

    [MenuItem("Tools/Terrain/Rebuild Combat Sim Scene")]
    public static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 90000f;
        var camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.TemporalAntiAliasing;
        camData.antialiasingQuality = AntialiasingQuality.High;
        camData.taaSettings.quality = TemporalAAQuality.High;          // also keeps far buildings from flickering
        var sun = GameObject.Find("Directional Light").GetComponent<Light>();
        sun.transform.rotation = Quaternion.Euler(34, -50, 0);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 1f;

        var terrain = new GameObject("CDLOD Terrain").AddComponent<CDLODTerrain>();
        terrain.cam = cam;
        terrain.material = Mat("Assets/Terrain/CDLODTerrain.mat", "Custom/CDLODTerrain");
        Vector2 toMountain = FindStart(terrain);

        var trees = new GameObject("Trees").AddComponent<TreeRenderer>();
        trees.cam = cam;
        trees.material = Mat("Assets/Terrain/Trees.mat", "Custom/Trees");
        trees.cullShader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/TreeCull.compute");

        var ocean = new GameObject("Ocean").AddComponent<Ocean>();
        ocean.cam = cam;
        ocean.material = Mat("Assets/Terrain/Ocean.mat", "Custom/Ocean");

        var rivers = new GameObject("Rivers").AddComponent<RiverRenderer>();
        rivers.cam = cam;
        rivers.material = Mat("Assets/Terrain/River.mat", "Custom/River");

        var towns = new GameObject("Towns and Roads").AddComponent<TownRenderer>();
        towns.cam = cam;
        towns.material = Mat("Assets/Terrain/Structures.mat", "Custom/Structures");
        towns.lampMaterial = Mat("Assets/Terrain/Lamps.mat", "Custom/Lamps");
        towns.cullShader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/CityCull.compute");
        towns.wireMaterial = Mat("Assets/Terrain/Wires.mat", "Custom/Wires");

        var grass = new GameObject("Grass").AddComponent<GrassRenderer>();
        grass.cam = cam;
        grass.material = Mat("Assets/Terrain/Grass.mat", "Custom/Grass");
        grass.placer = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/GrassPlace.compute");

        var rocks = MakeRocks(cam);

        var gi = new GameObject("Realtime GI").AddComponent<RealtimeGI>();
        gi.cam = cam;
        gi.shader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/RealtimeGI.compute");
        foreach (var a in AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset"))
            if (a is UnityEngine.Rendering.Universal.ScriptableRendererFeature f && f.name == "ScreenSpaceAmbientOcclusion") gi.darkCorners = f;

        RenderSettings.skybox = Mat("Assets/Terrain/Sky.mat", "Custom/Sky");
        var weather = new GameObject("Weather").AddComponent<WorldWeather>();
        weather.cam = cam;
        weather.sun = sun;
        weather.clouds = weather.gameObject.AddComponent<CloudRenderer>();
        weather.clouds.material = Mat("Assets/Terrain/Clouds.mat", "Hidden/Custom/Clouds");
        weather.rainMaterial = Mat("Assets/Terrain/Rain.mat", "Custom/Rain");
        weather.boltMaterial = Mat("Assets/Terrain/Lightning.mat", "Universal Render Pipeline/Unlit");
        weather.boltMaterial.SetColor("_BaseColor", new Color(6f, 7f, 10f));
        MakeVolume(cam);
        SetUpShadows(trees.shadowDistance);

        Vector2 s = terrain.startPosition;
        var place = new Vector3(s.x - Mathf.Round(s.x / 4096f) * 4096f, 0, s.y - Mathf.Round(s.y / 4096f) * 4096f);
        place.y = TerrainGen.Height(s.x, s.y, terrain.settings) + 250f;
        cam.transform.SetPositionAndRotation(place, Quaternion.LookRotation(new Vector3(toMountain.x, -0.05f, toMountain.y)));
        cam.nearClipPlane = 0.3f;

        var glass = Lit("Glass", new Color(0.08f, 0.09f, 0.10f), 0.6f, 0.9f);
        var dark = Lit("Engine", new Color(0.12f, 0.11f, 0.10f), 0.8f, 0.4f);

        var frontLamp = Glowing("Front Lamp", new Color(0.9f, 0.92f, 1f), 1.8f);
        var rearLamp = Glowing("Rear Lamp", new Color(0.85f, 0.02f, 0.02f), 1.6f);
        var black = Lit("Black Parts", new Color(0.045f, 0.045f, 0.045f), 0.1f, 0.3f);
        var gunMetal = Lit("Gun Metal", new Color(0.11f, 0.115f, 0.12f), 0.5f, 0.45f);

        var jet = New("Aircraft", Lit("Body", new Color(0.50f, 0.53f, 0.56f), 0.3f, 0.35f), glass, dark,
            Lit("Dark Body", new Color(0.30f, 0.32f, 0.35f), 0.2f, 0.35f), Lit("Missile", new Color(0.72f, 0.73f, 0.73f), 0.1f, 0.4f), Glowing("Engine Glow", new Color(1f, 0.42f, 0.12f), 2.2f));
        jet.AddComponent<AircraftModel>();
        var aircraft = jet.AddComponent<SimpleAircraft>();
        Describe(aircraft, "Fighter jet", "Fly anywhere. Fastest way to see the world", 24, 5, new Vector3(0, 1.25f, 4.2f));

        var truckMats = new[] { Lit("Truck Paint", new Color(0.30f, 0.34f, 0.22f), 0.1f, 0.4f), glass, black, frontLamp, rearLamp, Lit("Canvas", new Color(0.34f, 0.29f, 0.19f), 0f, 0.15f) };
        var truck = MakeCar("Off-road truck", VehicleModels.Shape.Truck, truckMats[0], glass, dark);
        truck.GetComponent<MeshRenderer>().sharedMaterials = truckMats;
        foreach (var w in truck.wheels) w.GetComponent<MeshRenderer>().sharedMaterials = new[] { Lit("Truck Rim", new Color(0.20f, 0.22f, 0.15f), 0.3f, 0.35f), glass, black };
        Describe(truck, "Off-road truck", "Strong and steady. Good on hills. Top speed 150 km/h", 8.5f, 2.8f, new Vector3(-0.35f, 0.75f, 0.2f));
        truck.topSpeedKmh = 150f;

        // The sports car is a finished model with an inside. Tools > Sports Car > Build Model makes it again.
        var sportBody = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SportsCarBuilder.ModelPath));
        sportBody.name = "Sports car";
        var sport = sportBody.AddComponent<Car>();
        sport.parts = sportBody.GetComponent<SportsCars.SportsCarParts>();
        sport.wheels = (Transform[])sport.parts.wheels.Clone();
        Describe(sport, "Sports car", "Six manual gears. Cannot be destroyed. Top speed 260 km/h", 7.5f, 2.2f, sport.parts.driverEye);
        sport.mass = 1450f; sport.maxDrive = 15000f; sport.topSpeedKmh = 260f; sport.grip = 1.25f; sport.rolling = 4f;
        sport.size = new Vector3(1.9f, 1.0f, 4.4f); sport.springTravel = 0.22f; sport.hubHeight = -0.09f; sport.wheelRadius = 0.36f;
        sport.invincible = true;

        var tankPaint = Lit("Tank Paint", new Color(0.36f, 0.34f, 0.22f), 0.15f, 0.25f);
        var rubber = Lit("Track", new Color(0.09f, 0.09f, 0.085f), 0.3f, 0.2f);
        var tankMats = new[] { tankPaint, glass, black, frontLamp, rearLamp, Lit("Canvas", new Color(0.34f, 0.29f, 0.19f), 0f, 0.15f) };
        var tankBody = New("Battle tank", tankMats);
        tankBody.AddComponent<VehicleModels>().shape = VehicleModels.Shape.Tank;
        var tank = tankBody.AddComponent<Car>();
        Describe(tank, "Battle tank", "Heavy armour and a 120 mm cannon. Top speed 68 km/h", 15f, 4.6f, new Vector3(0, 1.95f, -0.9f));
        tank.tracked = true;
        tank.mass = 55000f; tank.power = 1100000f; tank.maxDrive = 330000f; tank.topSpeedKmh = 68f; tank.grip = 1.05f;
        tank.size = new Vector3(3.5f, 1.5f, 7.2f); tank.axleFront = 2.4f; tank.axleRear = -2.4f; tank.trackHalf = 1.45f;
        tank.wheelRadius = 0.38f; tank.springTravel = 0.42f; tank.hubHeight = -0.40f;
        var treads = tankBody.AddComponent<TankTracks>();
        treads.rubber = rubber; treads.metal = tankPaint;

        var grey = Lit("Ship Paint", new Color(0.45f, 0.48f, 0.51f), 0.1f, 0.35f);
        var shipMats = new[] { grey, glass, black, frontLamp, Lit("Ship Deck", new Color(0.24f, 0.26f, 0.28f), 0f, 0.15f), Lit("Ship Bottom", new Color(0.36f, 0.09f, 0.07f), 0f, 0.3f) };
        var boat = New("Patrol boat", shipMats);
        boat.AddComponent<VehicleModels>().shape = VehicleModels.Shape.PatrolBoat;
        var patrol = boat.AddComponent<Ship>();
        Describe(patrol, "Patrol boat", "Small and quick. Top speed 45 kt", 32, 9, new Vector3(0, 4.5f, 2.3f));
        patrol.length = 22f; patrol.width = 5.4f; patrol.draught = 1.2f; patrol.topSpeedKnots = 45f;
        patrol.speedUpTime = 8f; patrol.turnCircle = 90f; patrol.leanInTurns = 9f;

        var war = New("Frigate", shipMats);
        war.AddComponent<VehicleModels>().shape = VehicleModels.Shape.Frigate;
        var frigate = war.AddComponent<Ship>();
        Describe(frigate, "Frigate", "110 m warship. Slow to turn. Top speed 30 kt", 130, 32, new Vector3(0, 13.6f, 17.0f));

        Arm(aircraft, VehicleGun.Kind.JetCannon, new Vector3(0.6f, 0.1f, 6.5f), true, 300f);
        Arm(truck, VehicleGun.Kind.HeavyMachineGun, Vector3.zero, false, 700f);
        var gunMats = new[] { truckMats[0], glass, gunMetal, frontLamp, rearLamp, Lit("Gun Brass", new Color(0.30f, 0.26f, 0.17f), 0.4f, 0.4f) };
        var roof = MakeTurret(truck.transform, "Roof gun", new Vector3(0, 1.25f, -0.1f), VehicleModels.Shape.TruckMount, VehicleModels.Shape.TruckGun, new Vector3(0, 0.16f, 0.1f), 1.55f, gunMats);
        roof.turnSpeed = 130f; roof.liftSpeed = 90f; roof.lowest = -12f; roof.highest = 65f;
        truck.GetComponent<VehicleGun>().turret = roof;
        roof.ammo = Part(roof.barrel, "Ammunition box", VehicleModels.Shape.TruckAmmo, new Vector3(0.18f, 0, 0), gunMats);
        sport.maxHealth = 300f;
        Arm(tank, VehicleGun.Kind.TankGun, Vector3.zero, false, 2600f);
        tank.armour = 60f;
        var tankTurret = MakeTurret(tankBody.transform, "Tank turret", new Vector3(0, 0.55f, -0.15f), VehicleModels.Shape.TankMount, VehicleModels.Shape.TankGun, new Vector3(0, 0.36f, 1.2f), 5.1f, tankMats);
        tankTurret.turnSpeed = 42f; tankTurret.liftSpeed = 28f; tankTurret.lowest = -9f; tankTurret.highest = 22f;
        tank.GetComponent<VehicleGun>().turret = tankTurret;
        Arm(patrol, VehicleGun.Kind.AutoCannon, Vector3.zero, false, 2500f);
        var shipGunMats = new[] { grey, glass, gunMetal, frontLamp, shipMats[4], shipMats[5] };
        var bow = MakeTurret(boat.transform, "Bow gun", new Vector3(0, 3.0f, 5.7f), VehicleModels.Shape.BoatMount, VehicleModels.Shape.BoatGun, new Vector3(0, 0.1f, 0.2f), 3.0f, shipGunMats);
        bow.turnSpeed = 70f; bow.liftSpeed = 50f; bow.lowest = -12f; bow.highest = 70f; bow.arc = 145f;
        patrol.GetComponent<VehicleGun>().turret = bow;

        Arm(frigate, VehicleGun.Kind.NavalGun, Vector3.zero, false, 20000f);
        var main = MakeTurret(war.transform, "Main gun", new Vector3(0, 8.6f, 31.2f), VehicleModels.Shape.ShipMount, VehicleModels.Shape.ShipGun, Vector3.zero, 7.2f, shipGunMats);
        main.turnSpeed = 40f; main.liftSpeed = 30f; main.lowest = -5f; main.highest = 75f; main.arc = 145f;
        var close = MakeTurret(war.transform, "Rear gun", new Vector3(0, 10.7f, -29f), VehicleModels.Shape.CloseMount, VehicleModels.Shape.CloseGun, Vector3.zero, 2.2f, shipGunMats);
        close.turnSpeed = 110f; close.liftSpeed = 90f; close.lowest = -15f; close.highest = 80f; close.middle = 180f; close.arc = 140f;
        var warGun = frigate.GetComponent<VehicleGun>();
        warGun.turret = main;
        close.spin = Part(close.barrel, "Barrels", VehicleModels.Shape.CloseBarrels, Vector3.zero, shipGunMats);
        warGun.second = close;
        var soldier = new GameObject("Soldier").AddComponent<Soldier>();
        Describe(soldier, "Soldier", "On foot, with four weapons. Friends help you fight enemy squads", 4, 1.8f, Vector3.zero);
        soldier.maxHealth = 100f;

        var guns = new GameObject("Guns").AddComponent<Guns>();
        guns.cam = cam;
        guns.effectMaterial = Mat("Assets/Vehicles/Effects.mat", "Custom/Effects");
        var battle = new GameObject("Battle").AddComponent<Battle>();
        battle.friendCloth = Lit("Friend Cloth", new Color(0.24f, 0.29f, 0.17f), 0f, 0.1f);
        battle.enemyCloth = Lit("Enemy Cloth", new Color(0.46f, 0.36f, 0.22f), 0f, 0.1f);
        battle.skin = Lit("Skin", new Color(0.62f, 0.45f, 0.35f), 0f, 0.25f);
        battle.gear = Lit("Gear", new Color(0.18f, 0.18f, 0.17f), 0.1f, 0.3f);

        var origin = new GameObject("Floating Origin").AddComponent<FloatingOrigin>();
        origin.focus = cam.transform;
        var chase = cam.gameObject.AddComponent<ChaseCamera>();
        var select = new GameObject("Vehicle Select").AddComponent<VehicleSelect>();
        select.vehicles = new Vehicle[] { aircraft, truck, sport, patrol, frigate, soldier, tank };
        select.chase = chase;
        select.iconMaterial = Mat("Assets/Vehicles/VehicleIcon.mat", "Hidden/Custom/VehicleIcon");
        var hud = new GameObject("HUD").AddComponent<VehicleHud>();
        hud.gameObject.AddComponent<WeatherMenu>();
        hud.gameObject.AddComponent<MapView>();

        // Everything except the camera, sun, picture settings and floating origin waits for the loading screen.
        var flow = new GameObject("Main Menu and Loading").AddComponent<GameFlow>();
        flow.cam = cam;
        flow.terrain = terrain;
        flow.world = new[] { terrain.gameObject, trees.gameObject, ocean.gameObject, rivers.gameObject, towns.gameObject, grass.gameObject, rocks.gameObject, weather.gameObject,
                             guns.gameObject, battle.gameObject, select.gameObject, hud.gameObject };
        foreach (var g in flow.world) g.SetActive(false);
        foreach (var v in select.vehicles) v.gameObject.SetActive(false);
        var pictures = new System.Collections.Generic.List<Texture2D>();
        for (int i = 1; i <= 9; i++)
        {
            string file = $"Assets/Vehicles/Pictures/menu{i}.jpg";
            if (AssetImporter.GetAtPath(file) is TextureImporter imp && imp.npotScale != TextureImporterNPOTScale.None)
            {
                imp.npotScale = TextureImporterNPOTScale.None;      // keep the picture's own shape
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();
            }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
            if (t) pictures.Add(t);
        }
        flow.pictures = pictures.ToArray();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
    }

    // How the picture looks: natural brightness with clear shadows, glow around bright things, a hint of warm light and cool shade.
    static void MakeVolume(Camera cam)
    {
        const string path = "Assets/Terrain/Picture.asset";
        var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (!p)
        {
            p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
        }
        T Part<T>() where T : VolumeComponent
        {
            if (!p.TryGet(out T c))
            {
                c = p.Add<T>();
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, p);
            }
            EditorUtility.SetDirty(c);
            return c;
        }
        Part<Tonemapping>().mode.Override(TonemappingMode.Neutral);
        var glow = Part<Bloom>();
        glow.threshold.Override(1.0f); glow.intensity.Override(0.30f); glow.scatter.Override(0.70f);
        glow.downscale.Override(BloomDownscaleMode.Quarter); glow.maxIterations.Override(5); glow.highQualityFiltering.Override(true);
        var colour = Part<ColorAdjustments>();
        colour.postExposure.Override(-0.18f); colour.contrast.Override(20f); colour.saturation.Override(0f);
        Part<WhiteBalance>().temperature.Override(3f);
        var tones = Part<ShadowsMidtonesHighlights>();
        tones.shadows.Override(new Vector4(0.97f, 1.0f, 1.06f, 0f)); tones.highlights.Override(new Vector4(1.03f, 1.0f, 0.96f, 0f));
        var corners = Part<Vignette>();
        corners.intensity.Override(0.20f); corners.smoothness.Override(0.40f);
        EditorUtility.SetDirty(p);

        var old = GameObject.Find("Picture Settings");
        var v = old ? old.GetComponent<Volume>() : new GameObject("Picture Settings").AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = 10f;
        v.sharedProfile = p;
        var e = v.GetComponent<PictureEffects>();
        if (!e) e = v.gameObject.AddComponent<PictureEffects>();
        e.cam = cam;
        e.material = Mat("Assets/Terrain/SunRays.mat", "Hidden/Custom/SunRays");
        e.measure = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/Exposure.compute");

        var asset = new SerializedObject(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset"));
        asset.FindProperty("m_ColorGradingMode").intValue = (int)ColorGradingMode.HighDynamicRange;
        asset.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset.targetObject);
    }

    static RockRenderer MakeRocks(Camera cam)
    {
        var rocks = Object.FindAnyObjectByType<RockRenderer>(FindObjectsInactive.Include);
        if (!rocks) rocks = new GameObject("Rocks").AddComponent<RockRenderer>();
        rocks.cam = cam;
        rocks.material = Mat("Assets/Terrain/Rocks.mat", "Custom/Rocks");
        rocks.placer = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/RockPlace.compute");
        return rocks;
    }

    // Puts the rocks into the scene without building the rest again.
    [MenuItem("Tools/Terrain/Add Rocks")]
    public static void AddRocks()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var rocks = MakeRocks(Camera.main);
        rocks.gameObject.SetActive(false);
        var flow = Object.FindAnyObjectByType<GameFlow>();
        if (!System.Array.Exists(flow.world, g => g == rocks.gameObject))
        {
            var list = new System.Collections.Generic.List<GameObject>(flow.world);
            int at = list.FindIndex(g => g && g.GetComponent<GrassRenderer>());
            list.Insert(at + 1, rocks.gameObject);
            flow.world = list.ToArray();
            EditorUtility.SetDirty(flow);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("ROCKS world " + string.Join(", ", System.Array.ConvertAll(flow.world, g => g ? g.name : "?")));
    }

    [MenuItem("Tools/Terrain/Update Picture Settings")]
    public static void UpdatePicture()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        MakeVolume(Camera.main);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    static void SetUpShadows(float distance)
    {
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        var s = new SerializedObject(asset);
        s.FindProperty("m_MainLightShadowmapResolution").intValue = 8192;
        s.FindProperty("m_ShadowDistance").floatValue = distance;
        s.FindProperty("m_ShadowCascadeCount").intValue = 4;
        s.FindProperty("m_Cascade4Split").vector3Value = new Vector3(35f, 130f, 420f) / distance;
        s.FindProperty("m_CascadeBorder").floatValue = 0.15f;
        s.FindProperty("m_ShadowDepthBias").floatValue = 0.15f;
        s.FindProperty("m_ShadowNormalBias").floatValue = 0.1f;           // more than this and thin parts lose their shadow
        s.FindProperty("m_RequireOpaqueTexture").boolValue = false;      // not used, saves time
        s.FindProperty("m_SoftShadowQuality").intValue = 2;              // medium: hard to tell from high, cheaper
        s.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);

        // Depth first, then only the pixels you really see are lit (depth priming).
        // Corner shading works from depth at half size, so no extra pass for surface directions is needed.
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        var r = new SerializedObject(data);
        r.FindProperty("m_DepthPrimingMode").intValue = (int)DepthPrimingMode.Forced;
        r.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
        foreach (var f in data.rendererFeatures)
        {
            var o = new SerializedObject(f);
            if (o.FindProperty("m_Settings.Downsample") == null) continue;
            o.FindProperty("m_Settings.Downsample").boolValue = true;
            o.FindProperty("m_Settings.Source").intValue = 0;             // depth
            o.FindProperty("m_Settings.NormalSamples").intValue = 1;
            o.FindProperty("m_Settings.Radius").floatValue = 0.4f;
            o.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(f);
        }
    }

    static GameObject New(string name, params Material[] mats)
    {
        var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        g.GetComponent<MeshRenderer>().sharedMaterials = mats;
        return g;
    }

    static void Describe(Vehicle v, string title, string text, float distance, float height, Vector3 cockpit)
    {
        v.title = title; v.description = text;
        v.cameraDistance = distance; v.cameraHeight = height; v.cockpit = cockpit;
    }

    static void Arm(Vehicle v, VehicleGun.Kind kind, Vector3 muzzle, bool ahead, float health)
    {
        var g = v.gameObject.AddComponent<VehicleGun>();
        g.kind = kind; g.muzzle = muzzle; g.straightAhead = ahead;
        v.maxHealth = health;
    }

    static GunTurret MakeTurret(Transform parent, string name, Vector3 at, VehicleModels.Shape mount, VehicleModels.Shape gun, Vector3 barrelAt, float length, params Material[] mats)
    {
        var m = New(name, mats);
        m.AddComponent<VehicleModels>().shape = mount;
        m.transform.SetParent(parent, false);
        m.transform.localPosition = at;
        var b = New("Barrel", mats);
        b.AddComponent<VehicleModels>().shape = gun;
        b.transform.SetParent(m.transform, false);
        b.transform.localPosition = barrelAt;
        var t = m.AddComponent<GunTurret>();
        t.barrel = b.transform;
        t.barrelLength = length;
        return t;
    }

    static Transform Part(Transform parent, string name, VehicleModels.Shape shape, Vector3 at, params Material[] mats)
    {
        var g = New(name, mats);
        g.AddComponent<VehicleModels>().shape = shape;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = at;
        return g.transform;
    }

    static Car MakeCar(string name, VehicleModels.Shape shape, Material paint, Material glass, Material dark)
    {
        var g = New(name, paint, glass, dark);
        g.AddComponent<VehicleModels>().shape = shape;
        var car = g.AddComponent<Car>();
        for (int i = 0; i < 4; i++)
        {
            var w = New("Wheel " + (i + 1), Lit("Wheel Rim", new Color(0.6f, 0.6f, 0.62f), 0.8f, 0.6f), glass, dark);
            w.AddComponent<VehicleModels>().shape = VehicleModels.Shape.Wheel;
            w.transform.SetParent(g.transform, false);
            car.wheels[i] = w.transform;
        }
        return car;
    }

    // Looks for a mild, green coast with tall mountains about 15 km away.
    static Vector2 FindStart(CDLODTerrain terrain)
    {
        var s = terrain.settings;
        float best = float.MinValue;
        Vector2 dir = Vector2.up;
        for (int z = 100000; z < CDLODTerrain.MapSize - 100000; z += 2000)
            for (int x = 100000; x < CDLODTerrain.MapSize - 100000; x += 2000)
            {
                float above = TerrainGen.Height(x, z, s, 64f) - s.seaLevel;
                if (above < 5f || above > 80f) continue;
                var c = TerrainGen.Climate(x, z, s);
                float score = -Mathf.Abs(c.x - 0.5f) * 4000f + Mathf.Min(c.y, 0.6f) * 3000f;
                float top = 0f;
                Vector2 topDir = Vector2.up;
                bool sea = false;
                for (int i = 0; i < 16; i++)
                {
                    var d = new Vector2(Mathf.Sin(i * Mathf.PI / 8), Mathf.Cos(i * Mathf.PI / 8));
                    float h = TerrainGen.Height(x + d.x * 15000, z + d.y * 15000, s, 64f);
                    if (h > top) { top = h; topDir = d; }
                    sea |= TerrainGen.Height(x + d.x * 4000, z + d.y * 4000, s, 64f) < s.seaLevel - 10f;
                }
                if (!sea) continue;
                score += top;
                if (score > best) { best = score; terrain.startPosition = new Vector2(x, z); dir = topDir; }
            }
        Debug.Log($"Start {terrain.startPosition}, score {best:0}");
        return dir;
    }

    static Material Mat(string path, string shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        m = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Material Glowing(string name, Color color, float strength)
    {
        var m = Lit(name, color, 0f, 0.8f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", color * strength);
        return m;
    }

    static Material Lit(string name, Color color, float metal, float smooth)
    {
        var m = Mat($"Assets/Aircraft/Jet {name}.mat", "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        return m;
    }
}
