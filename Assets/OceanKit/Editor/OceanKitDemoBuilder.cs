using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OceanKit
{
    // Makes the demo scene again: the sea, an island, three boats, a sky and a sun. Tools > Ocean Kit > Build Demo Scene.
    public static class OceanKitDemoBuilder
    {
        const string Root = "Assets/OceanKit", Demo = Root + "/Demo", Mats = Root + "/Materials";

        [MenuItem("Tools/Ocean Kit/Build Demo Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(Demo);
            Directory.CreateDirectory(Mats);
            var ocean = Mat(Mats + "/Ocean.mat", "OceanKit/Ocean");
            var spray = Mat(Mats + "/Spray.mat", "OceanKit/Spray");
            var hull = Mat(Mats + "/Boat.mat", "Universal Render Pipeline/Lit");
            hull.SetColor("_BaseColor", new Color(0.78f, 0.8f, 0.82f));
            hull.SetFloat("_Smoothness", 0.45f);
            hull.SetFloat("_Cull", 0f);
            var sky = Mat(Demo + "/Sky.mat", "Skybox/Procedural");
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(hull);
            EditorUtility.SetDirty(sky);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 1500f;
            RenderSettings.fogEndDistance = 30000f;
            RenderSettings.fogColor = new Color(0.66f, 0.75f, 0.84f);

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 2f;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(22f, 200f, 0f);
            RenderSettings.sun = sun;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 60000f;
            camGo.AddComponent<AudioListener>();
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 16f, -90f), Quaternion.Euler(6f, 10f, 0f));

            var volumeGo = new GameObject("Picture");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Look();

            var seaGo = new GameObject("Ocean");
            var sea = seaGo.AddComponent<Ocean>();
            sea.cam = cam;
            sea.material = ocean;
            sea.shore = Island();

            var fx = new GameObject("Splash Effects").AddComponent<SplashEffect>();
            fx.spray = spray;

            var boats = new[]
            {
                MakeBoat("Patrol boat", 22f, 5.5f, 13f, 0.25f, 0.9f, new Vector3(-70f, 0f, 60f), 30f, hull),
                MakeBoat("Freighter", 95f, 15f, 7f, 0.05f, 1f, new Vector3(160f, 0f, 420f), -70f, hull),
                MakeBoat("Speedboat", 9f, 2.8f, 19f, -0.6f, 1f, new Vector3(40f, 0f, 30f), 90f, hull),
            };
            var demo = camGo.AddComponent<OceanDemo>();
            demo.sun = sun;
            demo.boats = boats;

            EditorSceneManager.SaveScene(scene, Demo + "/OceanDemo.unity");
            AssetDatabase.SaveAssets();
            Debug.Log("Ocean Kit: demo scene made");
        }

        static Material Mat(string path, string shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static VolumeProfile Look()
        {
            string path = Demo + "/Look.asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (p) return p;
            p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            var bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.7f);
            var tone = p.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var color = p.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.2f);
            color.saturation.Override(8f);
            foreach (var c in p.components) { c.name = c.GetType().Name; AssetDatabase.AddObjectToAsset(c, p); }
            EditorUtility.SetDirty(p);
            return p;
        }

        // A small island: a Unity Terrain with a shallow shelf around it, so the sea shows shallow water and foam at the shore
        static Terrain Island()
        {
            const int Res = 513;
            const float Size = 3000f, Height = 180f, Bottom = -60f;
            var d = new TerrainData { heightmapResolution = Res, size = new Vector3(Size, Height, Size), alphamapResolution = 256 };
            AssetDatabase.CreateAsset(d, Demo + "/Island.asset");      // first, so the paint maps are saved with it
            var h = new float[Res, Res];
            Vector2 middle = new Vector2(Size * 0.5f, Size * 0.62f);
            for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    Vector2 p = new Vector2(x, z) * (Size / (Res - 1));
                    float wob = (Mathf.PerlinNoise(p.x * 0.004f, p.y * 0.004f) - 0.5f) * 0.6f;
                    float r = (p - middle).magnitude / 470f * (1f + wob);
                    float land = 150f * Mathf.Exp(-r * r) + 20f * Mathf.Exp(-r * r * 0.15f);
                    land += (Mathf.PerlinNoise(p.x * 0.02f + 7f, p.y * 0.02f) - 0.5f) * 14f * Mathf.Clamp01(land / 70f);
                    h[z, x] = Mathf.Clamp01(land / Height);
                }
            d.SetHeights(0, 0, h);

            var sand = Layer("Sand", new Color(0.74f, 0.68f, 0.52f), new Color(0.62f, 0.56f, 0.42f));
            var grass = Layer("Grass", new Color(0.29f, 0.37f, 0.16f), new Color(0.2f, 0.27f, 0.12f));
            d.terrainLayers = new[] { sand, grass };
            int a = d.alphamapResolution;
            var mix = new float[a, a, 2];
            for (int z = 0; z < a; z++)
                for (int x = 0; x < a; x++)
                {
                    float hy = d.GetInterpolatedHeight(x / (a - 1f), z / (a - 1f)) + Bottom;
                    float steep = d.GetSteepness(x / (a - 1f), z / (a - 1f));
                    float g = Mathf.Clamp01((hy - 4f) / 5f) * Mathf.Clamp01((40f - steep) / 10f);
                    mix[z, x, 0] = 1f - g; mix[z, x, 1] = g;
                }
            d.SetAlphamaps(0, 0, mix);
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            var go = Terrain.CreateTerrainGameObject(d);
            go.name = "Island";
            go.transform.position = new Vector3(-Size * 0.5f, Bottom, -200f);
            return go.GetComponent<Terrain>();
        }

        static TerrainLayer Layer(string name, Color a, Color b)
        {
            string png = Demo + "/" + name + ".png";
            var t = new Texture2D(256, 256, TextureFormat.RGB24, false);
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.6f + Mathf.PerlinNoise(x * 0.23f + 9f, y * 0.23f) * 0.4f;
                    t.SetPixel(x, y, Color.Lerp(a, b, n));
                }
            File.WriteAllBytes(png, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(png);
            var layer = new TerrainLayer { diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(png), tileSize = new Vector2(12f, 12f) };
            AssetDatabase.CreateAsset(layer, Demo + "/" + name + ".terrainlayer");
            return layer;
        }

        static Boat MakeBoat(string name, float length, float width, float speed, float rudder, float throttle, Vector3 at, float heading, Material m)
        {
            string path = Demo + "/" + name + " mesh.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh = Boat.MakeModel(length, width); AssetDatabase.CreateAsset(mesh, path); }
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f));
            var b = go.AddComponent<Boat>();
            b.length = length; b.width = width; b.topSpeed = speed; b.rudder = rudder; b.throttle = throttle;
            return b;
        }
    }
}
