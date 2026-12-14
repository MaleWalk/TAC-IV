using System.IO;
using UnityEditor;
using UnityEngine;

// Makes the .unitypackage files of the Ocean Kit and the terrain, next to this project's folder.
public static class PackageExport
{
    static string Out(string file) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", file));

    [MenuItem("Tools/Packages/Export Ocean Kit")]
    public static void ExportOcean()
    {
        AssetDatabase.ExportPackage("Assets/OceanKit", Out("OceanKit.unitypackage"), ExportPackageOptions.Recurse);
        Debug.Log("PACKAGE " + Out("OceanKit.unitypackage") + " " + new FileInfo(Out("OceanKit.unitypackage")).Length / 1024 + " KB");
    }

    [MenuItem("Tools/Packages/Export Terrain")]
    public static void ExportTerrain()
    {
        AssetDatabase.ExportPackage("Assets/Terrain", Out("TerrainWorld.unitypackage"), ExportPackageOptions.Recurse);
        Debug.Log("PACKAGE " + Out("TerrainWorld.unitypackage") + " " + new FileInfo(Out("TerrainWorld.unitypackage")).Length / 1024 + " KB");
    }

    // For batch mode: the terrain's demo scene, then the package
    public static void BuildTerrain()
    {
        TerrainSceneSetup.Build();
        ExportTerrain();
        EditorApplication.Exit(0);
    }

    // The lace that sea foam is made of, from the game's own maker, saved as a picture for the Ocean Kit
    [MenuItem("Tools/Packages/Make Ocean Kit Foam Texture")]
    public static void FoamTexture()
    {
        const string path = "Assets/OceanKit/Resources/OceanKitFoamLace.png";
        var lace = SurfaceTextures.Foam(512);
        var rt = RenderTexture.GetTemporary(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(lace, rt);
        var old = RenderTexture.active;
        RenderTexture.active = rt;
        var t = new Texture2D(512, 512, TextureFormat.RGB24, false, true);
        t.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
        RenderTexture.active = old;
        RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        Object.DestroyImmediate(lace);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.SingleChannel;
        var set = new TextureImporterSettings();
        imp.ReadTextureSettings(set);
        set.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
        imp.SetTextureSettings(set);
        imp.sRGBTexture = false;
        imp.mipmapEnabled = true;
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 4;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
    }

    // For batch mode: everything for the Ocean Kit, then the package
    public static void BuildOceanKit()
    {
        FoamTexture();
        OceanKit.OceanKitDemoBuilder.Build();
        ExportOcean();
        EditorApplication.Exit(0);
    }
}
