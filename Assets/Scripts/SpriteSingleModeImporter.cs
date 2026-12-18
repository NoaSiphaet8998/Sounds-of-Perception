#if UNITY_EDITOR
using UnityEditor;

public class SpriteSingleModeImporter : AssetPostprocessor
{
    private const int PostProcessOrder = 0;
    public override int GetPostprocessOrder() => PostProcessOrder;

    private void OnPreprocessTexture()
    {
        var importer = assetImporter as TextureImporter;
        if (importer == null)
            return;

        if (!importer.importSettingsMissing)
            return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;

        var androidSettings = new TextureImporterPlatformSettings
        {
            name = "Android",
            overridden = true,
            maxTextureSize = 2048,
            format = TextureImporterFormat.RGBA32,
            textureCompression = TextureImporterCompression.Uncompressed
        };

        importer.SetPlatformTextureSettings(androidSettings);
    }
}
#endif