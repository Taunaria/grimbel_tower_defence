using UnityEditor;
using UnityEngine;

internal sealed class PilotImport : AssetPostprocessor
{
    private bool Pilot => assetPath.StartsWith("Assets/Resources/Pilot/", System.StringComparison.Ordinal);

    private void OnPreprocessTexture()
    {
        if (!Pilot) return;
        var texture = (TextureImporter)assetImporter;
        texture.sRGBTexture = assetPath.EndsWith("Color.jpg");
        texture.maxTextureSize = 2048;
    }

    private void OnPreprocessModel()
    {
        if (!Pilot) return;
        var model = (ModelImporter)assetImporter;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.importCameras = model.importLights = false;
        model.importTangents = ModelImporterTangents.CalculateMikk;
        model.isReadable = assetPath.EndsWith("Watchtower.fbx");
        model.importAnimation = assetPath.EndsWith("Worker.fbx");
        model.animationType = model.importAnimation ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        model.animationCompression = ModelImporterAnimationCompression.Off;
    }
}
