using System;
using System.Collections.Generic;
using System.IO;
using SportsCars;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Builds the sports car and saves it as normal Unity files in Assets/SportsCar.
// Tools > Sports Car > Build makes the model. Export Package writes a file for other projects.
public static partial class SportsCarBuilder
{
    const string Folder = "Assets/SportsCar";
    public const string ModelPath = Folder + "/SportsCarModel.prefab", CarPath = Folder + "/SportsCar.prefab", DemoPath = Folder + "/Demo.unity", PackagePath = "SportsCar.unitypackage";

    [MenuItem("Tools/Sports Car/Build Model")]
    public static void Build()
    {
        foreach (var d in new[] { "Meshes", "Materials", "Textures" }) Directory.CreateDirectory(Folder + "/" + d);
        Textures();
        SportsCarMaterials.Make();

        var root = new GameObject("SportsCarModel");
        var parts = root.AddComponent<SportsCarParts>();
        Give(root, "Body", Body);
        Child(root, "Glass", GlassParts, false);
        parts.rearLamps = Child(root, "Rear lamps", RearLampParts, false).GetComponent<Renderer>();
        Child(root, "Interior", Interior);

        parts.steeringWheel = Child(root, "Steering wheel", SteeringShape).transform;
        parts.steeringWheel.SetLocalPositionAndRotation(WheelAt, WheelTurn);
        parts.gearStick = Child(root, "Gear stick", StickShape).transform;
        parts.gearStick.localPosition = StickAt;
        parts.handbrake = Child(root, "Handbrake", HandbrakeShape).transform;
        parts.handbrake.localPosition = HandAt;
        string[] names = { "Clutch", "Brake", "Gas" };
        float[] px = { -0.475f, -0.365f, -0.265f };
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            parts.pedals[i] = Child(root, names[i] + " pedal", m => PedalShape(m, k == 2 ? 0.046f : 0.070f, k == 2 ? 0.125f : 0.062f)).transform;
            parts.pedals[i].localPosition = new Vector3(px[i], k == 2 ? -0.075f : -0.065f, 0.80f);
        }
        parts.rpmNeedle = Pivot(root, "Rpm needle", G(0, 0, 0));
        Child(parts.rpmNeedle.gameObject, "Needle", m => NeedleShape(m, 0.066f), false, "Needle big");
        parts.speedNeedle = Pivot(root, "Speed needle", G(0.124f, 0, 0));
        Child(parts.speedNeedle.gameObject, "Needle", m => NeedleShape(m, 0.053f), false, "Needle small");
        // The needle turns inside its own tilted holder
        foreach (var n in new[] { parts.rpmNeedle, parts.speedNeedle })
        {
            var hold = new GameObject(n.name + " holder").transform;
            hold.SetParent(root.transform, false);
            hold.SetLocalPositionAndRotation(n.localPosition, GaugeTurn);
            n.SetParent(hold, false);
            n.localPosition = Vector3.zero;
        }
        var digits = Pivot(root, "Gear number", G(0, -0.026f, 0.001f));
        digits.localRotation = GaugeTurn;
        for (int i = 0; i < 8; i++)
        {
            string s = "RN123456"[i].ToString();
            parts.gearDigits[i] = Child(digits.gameObject, "Gear " + s, m => Text(m, s == "R" ? Red : Cyan, s, Vector3.zero, Vector3.right, Vector3.up, 0.019f, 0.0030f), false);
            parts.gearDigits[i].SetActive(i == 2);
        }
        for (int i = 0; i < 4; i++)
        {
            string side = i % 2 == 0 ? "left" : "right", end = i < 2 ? "Front " : "Rear ";
            var at = new Vector3(i % 2 == 0 ? -0.82f : 0.82f, WheelY, i < 2 ? FrontAxle : RearAxle);
            Quaternion turn = i % 2 == 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;        // outside faces out
            parts.wheels[i] = Pivot(root, end + side + " wheel", at);
            Child(parts.wheels[i].gameObject, "Wheel", Wheel).transform.localRotation = turn;
            parts.brakes[i] = Pivot(root, end + side + " brake", at);
            Child(parts.brakes[i].gameObject, "Caliper", BrakeCaliper).transform.localRotation = turn;
        }
        // Soft lights at the sides, so the cabin is never black and the gear plate does not glare
        for (int s = -1; s <= 1; s += 2)
        {
            var lamp = Pivot(root, s < 0 ? "Cabin light L" : "Cabin light R", new Vector3(s * 0.4f, 0.34f, -0.08f)).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 1.35f; lamp.intensity = 0.22f; lamp.color = new Color(1f, 0.95f, 0.88f);
            lamp.shadows = LightShadows.None;
        }
        PrefabUtility.SaveAsPrefabAsset(root, ModelPath);

        // Car that drives in any project
        var car = new GameObject("SportsCar");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath), car.transform);
        var body = car.AddComponent<Rigidbody>();
        body.mass = 1450f;
        body.linearDamping = 0f;
        body.angularDamping = 0.4f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        var low = car.AddComponent<BoxCollider>();
        low.center = new Vector3(0, -0.05f, 0); low.size = new Vector3(1.88f, 0.62f, 4.45f);
        var high = car.AddComponent<BoxCollider>();
        high.center = new Vector3(0, 0.40f, -0.25f); high.size = new Vector3(1.25f, 0.40f, 1.7f);
        car.AddComponent<SportsCarDrive>().parts = model.GetComponent<SportsCarParts>();
        PrefabUtility.SaveAsPrefabAsset(car, CarPath);
        UnityEngine.Object.DestroyImmediate(car);
        UnityEngine.Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
    }

    static Transform Pivot(GameObject root, string name, Vector3 at)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root.transform, false);
        t.localPosition = at;
        return t;
    }

    static GameObject Child(GameObject parent, string name, Action<MeshMaker> draw, bool shadow = true, string file = null)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent.transform, false);
        Give(g, file ?? name, draw, shadow);
        return g;
    }

    static void Give(GameObject g, string file, Action<MeshMaker> draw, bool shadow = true)
    {
        string path = $"{Folder}/Meshes/{file}.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        var m = new MeshMaker();
        draw(m);
        var made = Tidy(m.Finish(file, Count), out var used);
        if (!mesh) AssetDatabase.CreateAsset(mesh = made, path);
        else
        {
            EditorUtility.CopySerialized(made, mesh);      // keeps links to the file
            mesh.name = file;
            EditorUtility.SetDirty(mesh);
        }
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>();
        var mats = new Material[used.Count];
        for (int i = 0; i < used.Count; i++) mats[i] = AssetDatabase.LoadAssetAtPath<Material>(SportsCarMaterials.PathOf(used[i]));
        r.sharedMaterials = mats;
        r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
        Debug.Log($"SPORTSCAR {file}: {mesh.triangles.Length / 3} triangles, {used.Count} materials, size {mesh.bounds.size}");
    }

    // Leaves out unused materials and adds texture positions (flat projection from the side each face points to)
    static Mesh Tidy(Mesh from, out List<int> used)
    {
        used = new List<int>();
        var v = from.vertices;
        var n = from.normals;
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var lists = new List<List<int>>();
        var known = new Dictionary<(int, int), int>();
        for (int s = 0; s < from.subMeshCount; s++)
        {
            var t = from.GetTriangles(s);
            if (t.Length == 0) continue;
            used.Add(s);
            var list = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                float ax = Mathf.Abs(f.x), ay = Mathf.Abs(f.y), az = Mathf.Abs(f.z);
                int axis = ax > ay && ax > az ? 0 : ay > az ? 1 : 2;
                for (int c = 0; c < 3; c++)
                {
                    int k = t[i + c];
                    if (!known.TryGetValue((k, axis), out int id))
                    {
                        known[(k, axis)] = id = verts.Count;
                        Vector3 p = v[k];
                        verts.Add(p); normals.Add(n[k]);
                        uv.Add(axis == 0 ? new Vector2(p.z, p.y) : axis == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
                    }
                    list.Add(id);
                }
            }
            lists.Add(list);
        }
        var mesh = new Mesh { name = from.name, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, subMeshCount = lists.Count };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        for (int i = 0; i < lists.Count; i++) mesh.SetTriangles(lists[i], i);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        mesh.Optimize();
        return mesh;
    }

    // --- Surface bumps: leather grain, cloth, woven carbon ---
    static void Textures()
    {
        const int S = 512;
        var rnd = new System.Random(4);
        var dots = new Vector2[34 * 34];
        for (int i = 0; i < dots.Length; i++) dots[i] = new Vector2(i % 34 + (float)rnd.NextDouble(), i / 34 + (float)rnd.NextDouble());
        Bump("Leather", S, (x, y) =>
        {
            // Little cells with soft valleys between them
            float px = x * 34f / S, py = y * 34f / S, a = 9f, b = 9f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int cx = Mathf.FloorToInt(px) + i, cy = Mathf.FloorToInt(py) + j;
                    Vector2 d = dots[(cy + 34) % 34 * 34 + (cx + 34) % 34] + new Vector2(cx - (cx + 34) % 34, cy - (cy + 34) % 34);
                    float q = (d - new Vector2(px, py)).sqrMagnitude;
                    if (q < a) { b = a; a = q; } else if (q < b) b = q;
                }
            return Mathf.SmoothStep(0f, 1f, (Mathf.Sqrt(b) - Mathf.Sqrt(a)) * 2.2f) * 2.2f;
        });
        var noise = new float[S * S];
        for (int i = 0; i < noise.Length; i++) noise[i] = (float)rnd.NextDouble();
        Bump("Fabric", S, (x, y) =>
        {
            float s = 0f;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) s += noise[(y + j + S) % S * S + (x + i + S) % S];
            return s / 9f * 5f;
        });
        Bump("Carbon", S, (x, y) =>
        {
            // Two-over-two weave
            int k = S / 8, cx = x / k, cy = y / k;
            bool over = (cx + cy) % 4 < 2;
            float u = (over ? x : y) % k / (float)k;
            return Mathf.Sin(u * Mathf.PI) * 5f + ((over ? y : x) % 8 < 4 ? 0.25f : 0f);
        });
    }

    static void Bump(string name, int size, Func<int, int, float> height)
    {
        string path = $"{Folder}/Textures/{name} Normal.png";
        if (File.Exists(path)) return;
        var h = new float[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) h[y * size + x] = height(x, y);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = h[y * size + (x + 1) % size] - h[y * size + (x + size - 1) % size], dy = h[(y + 1) % size * size + x] - h[(y + size - 1) % size * size + x];
                Vector3 n = new Vector3(-dx, -dy, 2f).normalized;
                px[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f);
            }
        var t = new Texture2D(size, size, TextureFormat.RGB24, false);
        t.SetPixels(px);
        File.WriteAllBytes(path, t.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.NormalMap;
        imp.anisoLevel = 8;
        imp.SaveAndReimport();
    }

    // --- Small test ground with the car, and the package file ---
    [MenuItem("Tools/Sports Car/Build Demo Scene")]
    public static void Demo()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        var sun = UnityEngine.Object.FindAnyObjectByType<Light>();
        sun.transform.rotation = Quaternion.Euler(42, -35, 0);
        sun.shadows = LightShadows.Soft;
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = Vector3.one * 1600f;
        Material Extra(int i) => AssetDatabase.LoadAssetAtPath<Material>(SportsCarMaterials.PathOf(Count + i));
        ground.GetComponent<Renderer>().sharedMaterial = Extra(0);
        for (int i = 0; i < 60; i++)
            foreach (float x in new[] { -6f, 6f })
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = "Marker";
                c.transform.position = new Vector3(x, 0.4f, i * 25f);
                c.transform.localScale = new Vector3(0.25f, 0.8f, 0.25f);
                c.GetComponent<Renderer>().sharedMaterial = Extra(1);
            }
        var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ramp.name = "Ramp";
        ramp.transform.SetPositionAndRotation(new Vector3(20, 0.3f, 40), Quaternion.Euler(-8, 0, 0));
        ramp.transform.localScale = new Vector3(8, 1, 16);
        ramp.GetComponent<Renderer>().sharedMaterial = Extra(1);
        var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CarPath));
        car.transform.position = new Vector3(0, 0.65f, 0);
        cam.transform.position = new Vector3(0, 2.5f, -6.5f);
        cam.gameObject.AddComponent<SportsCarCamera>().car = car.GetComponentInChildren<SportsCarParts>();
        EditorSceneManager.SaveScene(scene, DemoPath);
    }

    [MenuItem("Tools/Sports Car/Export Package")]
    public static void Export()
    {
        AssetDatabase.ExportPackage(Folder, PackagePath, ExportPackageOptions.Recurse);
        Debug.Log("SPORTSCAR package " + Path.GetFullPath(PackagePath) + " " + new FileInfo(PackagePath).Length / 1024 + " KB");
    }
}
