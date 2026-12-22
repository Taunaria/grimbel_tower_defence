using System;
using UnityEditor;

internal sealed class FortificationImport : AssetPostprocessor
{
    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/Kit/Fortification/", StringComparison.Ordinal)) return;
        var model = (ModelImporter)assetImporter;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.importCameras = false;
        model.importLights = false;
        model.importAnimation = false;
        model.isReadable = assetPath.Contains("B3TowerBody", StringComparison.Ordinal) ||
            assetPath.Contains("B3Straight", StringComparison.Ordinal) ||
            assetPath.Contains("B3Post", StringComparison.Ordinal) ||
            assetPath.Contains("B3Repair", StringComparison.Ordinal);
    }
}
