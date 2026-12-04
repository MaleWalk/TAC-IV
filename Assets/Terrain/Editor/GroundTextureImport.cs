using UnityEditor;
using UnityEngine;

// The ground photos are one tall picture each, one layer under the other (see Tools/Textures/pack.py).
public class GroundTextureImport : AssetPostprocessor
{
    const int Layers = 15;

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Terrain/Textures/Ground")) return;
        var t = (TextureImporter)assetImporter;
        var s = new TextureImporterSettings();
        t.ReadTextureSettings(s);
        s.textureType = TextureImporterType.Default;
        s.textureShape = TextureImporterShape.Texture2DArray;
        s.flipbookRows = Layers;
        s.flipbookColumns = 1;
        s.sRGBTexture = assetPath.Contains("Colour");
        s.alphaSource = TextureImporterAlphaSource.None;
        s.mipmapEnabled = true;
        s.npotScale = TextureImporterNPOTScale.None;
        s.wrapMode = TextureWrapMode.Repeat;
        s.filterMode = FilterMode.Trilinear;
        s.aniso = 4;
        t.SetTextureSettings(s);
        t.maxTextureSize = 16384;
        t.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
