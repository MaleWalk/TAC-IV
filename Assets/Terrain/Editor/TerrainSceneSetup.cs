using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TerrainSceneSetup
{
    const string ScenePath = "Assets/Scenes/TerrainDemo.unity";

    [MenuItem("Tools/Terrain/Rebuild Demo Scene")]
    public static void Build()
    {
        const string matPath = "Assets/Terrain/CDLODTerrain.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!mat)
        {
            mat = new Material(Shader.Find("Custom/CDLODTerrain"));
            AssetDatabase.CreateAsset(mat, matPath);
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 400000f;
        cam.transform.position = Vector3.up * 2000f;
        cam.transform.rotation = Quaternion.Euler(12, 45, 0);

        var sun = GameObject.Find("Directional Light");
        sun.transform.rotation = Quaternion.Euler(32, -40, 0);

        var terrain = new GameObject("CDLOD Terrain").AddComponent<CDLODTerrain>();
        terrain.cam = cam;
        terrain.material = mat;

        // Start 7 km from the tallest peak, facing it.
        Vector2 peak = Vector2.zero;
        float best = 0f;
        for (int z = 40000; z < CDLODTerrain.MapSize - 40000; z += 1000)
            for (int x = 40000; x < CDLODTerrain.MapSize - 40000; x += 1000)
            {
                float h = TerrainGen.Height(x, z, terrain.settings);
                if (h > best) { best = h; peak = new Vector2(x, z); }
            }
        terrain.startPosition = peak - new Vector2(5000, 5000);
        // The origin snaps to 4096 m steps, so the camera covers the remainder.
        cam.transform.position = new Vector3(
            terrain.startPosition.x - Mathf.Round(terrain.startPosition.x / 4096f) * 4096f, 2000f,
            terrain.startPosition.y - Mathf.Round(terrain.startPosition.y / 4096f) * 4096f);
        Debug.Log($"Tallest peak {best:0} m at {peak}");
        cam.gameObject.AddComponent<FlyCamera>().terrain = terrain;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
    }
}
