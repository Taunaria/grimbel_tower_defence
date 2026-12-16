using System;
using System.Linq;
using Grimbel.Simulation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class ProjectCheck
{
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        if (!scene.isLoaded || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline))
            throw new InvalidOperationException("The startup scene requires URP.");

        var simulation = typeof(SimulationTime).Assembly;
        if (simulation.GetName().Name != "Grimbel.Simulation" ||
            simulation.GetReferencedAssemblies().Any(a => a.Name.StartsWith("Unity", StringComparison.Ordinal)))
            throw new InvalidOperationException("Expected an independent simulation assembly.");

        Debug.Log($"Project check passed: {scene.name}, URP {pipeline.name}, {simulation.GetName().Name}");
    }
}
