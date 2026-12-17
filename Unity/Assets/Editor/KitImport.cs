using System.Linq;
using UnityEditor;

internal sealed class KitImport : AssetPostprocessor
{
    internal static readonly string[] Actions = { "Idle", "Run", "Hammer", "Dig", "Hurt", "Fall", "Climb" };

    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/Kit/Models/", System.StringComparison.Ordinal)) return;
        var model = (ModelImporter)assetImporter;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.importCameras = model.importLights = false;
        model.importAnimation = assetPath.EndsWith("/Motion.fbx");
        model.animationType = model.importAnimation ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        if (!model.importAnimation) return;
        model.preserveHierarchy = true;
        model.animationCompression = ModelImporterAnimationCompression.Off;
        model.clipAnimations = Actions.Select((name,i) => new ModelImporterClipAnimation
        {
            name = name, firstFrame = 1+31*i, lastFrame = 31+31*i,
            loopTime = name != "Hurt" && name != "Fall"
        }).ToArray();
    }
}
