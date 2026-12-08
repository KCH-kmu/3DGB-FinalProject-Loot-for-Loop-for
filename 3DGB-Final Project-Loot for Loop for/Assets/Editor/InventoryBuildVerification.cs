using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class InventoryBuildVerification
{
    [MenuItem("Tools/Gameplay/Inventory/Save/Build Standalone Verification")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Use Edit mode.");
        var args = Environment.GetCommandLineArgs(); int outputArg = Array.IndexOf(args, "-qaBuildOutput");
        string root = outputArg >= 0 ? Path.GetFullPath(args[outputArg + 1]) : Path.GetFullPath("../.utmp/InventoryBuild"); Directory.CreateDirectory(root);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Path.Combine(root, "Player/LootForLoop.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development,
            extraScriptingDefines = new[] { "LFL_BUILD_QA" }
        });
        File.WriteAllText(Path.Combine(root, "build.txt"), report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize + " time=" + report.summary.totalTime);
        if (report.summary.result != BuildResult.Succeeded) throw new Exception("Standalone verification build failed.");
        Debug.Log("INVENTORY_BUILD: PASS " + report.summary.outputPath);
    }
}
