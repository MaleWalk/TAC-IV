using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Builds the demo scene of the world: ground, rivers, towns and roads, trees, grass, rocks, the sea, sky, clouds and
// weather, and a camera to fly around. No vehicles. Tools > Terrain > Rebuild Demo Scene.
public static class TerrainSceneSetup
{
    const string ScenePath = "Assets/Terrain/Demo/WorldDemo.unity";

    [MenuItem("Tools/Terrain/Rebuild Demo Scene")]
    public static void Build()
    {
        System.IO.Directory.CreateDirectory("Assets/Terrain/Demo");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        cam.nearClipPlane = 0.3f;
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

        var rocks = new GameObject("Rocks").AddComponent<RockRenderer>();
        rocks.cam = cam;
        rocks.material = Mat("Assets/Terrain/Rocks.mat", "Custom/Rocks");
        rocks.placer = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/RockPlace.compute");

        var gi = new GameObject("Realtime GI").AddComponent<RealtimeGI>();
        gi.cam = cam;
        gi.shader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/RealtimeGI.compute");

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

        Vector2 s = terrain.startPosition;
        var place = new Vector3(s.x - Mathf.Round(s.x / 4096f) * 4096f, 0, s.y - Mathf.Round(s.y / 4096f) * 4096f);
        place.y = TerrainGen.Height(s.x, s.y, terrain.settings) + 250f;
        cam.transform.SetPositionAndRotation(place, Quaternion.LookRotation(new Vector3(toMountain.x, -0.05f, toMountain.y)));

        var origin = new GameObject("Floating Origin").AddComponent<FloatingOrigin>();
        origin.focus = cam.transform;
        var fly = cam.gameObject.AddComponent<FlyCamera>();
        fly.terrain = terrain;
        fly.speed = 120f;
        fly.startClearance = 250f;
        fly.enabled = false;                    // after the world is made

        var starter = new GameObject("World Starter").AddComponent<WorldStarter>();
        starter.terrain = terrain;
        starter.cam = cam;
        starter.world = new[] { terrain.gameObject, trees.gameObject, ocean.gameObject, rivers.gameObject, towns.gameObject, grass.gameObject, rocks.gameObject, weather.gameObject };
        starter.enableAfter = new Behaviour[] { fly };
        foreach (var g in starter.world) g.SetActive(false);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("World demo scene made");
    }

    // A start on low land near the sea, in a mild climate, looking towards high mountains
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
        return dir;
    }

    // How the picture looks: natural brightness with clear shadows, glow around bright things, a hint of warm light and
    // cool shade, and the sun's rays. Kept in Assets/Terrain/Picture.asset.
    static void MakeVolume(Camera cam)
    {
        const string path = "Assets/Terrain/Picture.asset";
        var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (!p)
        {
            p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            T Part<T>() where T : VolumeComponent
            {
                var c = p.Add<T>();
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, p);
                return c;
            }
            Part<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var glow = Part<Bloom>();
            glow.threshold.Override(1.0f); glow.intensity.Override(0.30f); glow.scatter.Override(0.70f);
            var colour = Part<ColorAdjustments>();
            colour.postExposure.Override(-0.18f); colour.contrast.Override(20f); colour.saturation.Override(0f);
            Part<WhiteBalance>().temperature.Override(3f);
            var corners = Part<Vignette>();
            corners.intensity.Override(0.20f); corners.smoothness.Override(0.40f);
            EditorUtility.SetDirty(p);
        }
        var v = new GameObject("Picture Settings").AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = 10f;
        v.sharedProfile = p;
        var e = v.gameObject.AddComponent<PictureEffects>();
        e.cam = cam;
        e.material = Mat("Assets/Terrain/SunRays.mat", "Hidden/Custom/SunRays");
        e.measure = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Terrain/Shaders/Exposure.compute");
    }

    // Sets the project's URP asset the way the world looks best: long, sharp shadows and HDR colour. Only when asked,
    // because it changes your project settings.
    [MenuItem("Tools/Terrain/Set Up URP For The World")]
    public static void SetUpPipeline()
    {
        var asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if (!asset) { Debug.LogWarning("No URP asset in Project Settings > Graphics."); return; }
        var s = new SerializedObject(asset);
        const float distance = 1400f;
        s.FindProperty("m_MainLightShadowmapResolution").intValue = 4096;
        s.FindProperty("m_ShadowDistance").floatValue = distance;
        s.FindProperty("m_ShadowCascadeCount").intValue = 4;
        s.FindProperty("m_Cascade4Split").vector3Value = new Vector3(35f, 130f, 420f) / distance;
        s.FindProperty("m_CascadeBorder").floatValue = 0.15f;
        s.FindProperty("m_ShadowDepthBias").floatValue = 0.15f;
        s.FindProperty("m_ShadowNormalBias").floatValue = 0.1f;
        s.FindProperty("m_SupportsHDR").boolValue = true;
        s.FindProperty("m_ColorGradingMode").intValue = (int)ColorGradingMode.HighDynamicRange;
        s.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        Debug.Log("URP set up for the world: " + AssetDatabase.GetAssetPath(asset));
    }

    static Material Mat(string path, string shader)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        m = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
