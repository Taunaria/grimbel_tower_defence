using UnityEditor;
using UnityEngine;

public static class MacPlaytest
{
    public static void Run()
    {
        var result = PlaytestBuild.Build(BuildTarget.StandaloneOSX, "Builds/Grimbel.app");
        Debug.Log($"MacPlaytest built {result.outputPath} v{PlayerSettings.bundleVersion}, {result.totalWarnings} warnings");
    }
}
