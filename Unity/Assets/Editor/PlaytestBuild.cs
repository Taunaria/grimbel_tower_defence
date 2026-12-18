using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class PlaytestBuild
{
    public static void Windows()
    {
        const BuildTarget target = BuildTarget.StandaloneWindows64;
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            throw new InvalidOperationException("Unity Hub → Installs → 6000.3.21f1 → Add modules → Windows Build Support (Mono)");
        if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) != ScriptingImplementation.Mono2x)
            throw new InvalidOperationException("The Windows playtest requires the Mono scripting backend.");

        var result = Build(target, "Builds/Windows-x64/Grimbel.exe");
        var folder = Path.GetDirectoryName(result.outputPath);
        foreach (var file in new[]
        {
            "Grimbel.exe", "UnityPlayer.dll", "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
            "Grimbel_Data/globalgamemanagers", "Grimbel_Data/level0", "Grimbel_Data/resources.assets",
            "Grimbel_Data/Managed/Assembly-CSharp.dll", "Grimbel_Data/Managed/Grimbel.Simulation.dll"
        })
        {
            var info = new FileInfo(Path.Combine(folder, file));
            if (!info.Exists || info.Length == 0)
                throw new InvalidOperationException($"Missing or empty Windows player file: {info.FullName}");
        }
        Debug.Log($"Windows playtest built {result.outputPath} (x64 Mono), {result.totalErrors} errors, {result.totalWarnings} warnings");
    }

    internal static BuildSummary Build(BuildTarget target, string path)
    {
        if (EditorUserBuildSettings.activeBuildTarget != target)
            throw new InvalidOperationException($"Start Unity with the matching -buildTarget for {target}.");

        ProjectCheck.Run();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            target = target,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            locationPathName = path,
            extraScriptingDefines = new[] { "GRIMBEL_PLAYTEST" }
        });
        var result = report.summary;
        if (result.platform != target || result.result != BuildResult.Succeeded || result.totalErrors != 0)
            throw new InvalidOperationException($"{result.platform} build {result.result}, {result.totalErrors} errors");
        return result;
    }
}
