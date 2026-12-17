using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class MacPlaytest
{
    public static void Run()
    {
        ProjectCheck.Run();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            target = BuildTarget.StandaloneOSX,
            locationPathName = "Builds/Grimbel.app",
            extraScriptingDefines = new[] { "GRIMBEL_PLAYTEST" }
        });
        var result = report.summary;
        if (result.result != BuildResult.Succeeded || result.totalErrors != 0)
            throw new InvalidOperationException($"Mac build {result.result}, {result.totalErrors} errors");
        Debug.Log($"MacPlaytest built {result.outputPath} v{PlayerSettings.bundleVersion}, {result.totalWarnings} warnings");
    }
}
