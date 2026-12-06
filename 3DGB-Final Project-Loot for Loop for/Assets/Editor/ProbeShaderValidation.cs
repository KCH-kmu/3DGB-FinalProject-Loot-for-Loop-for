using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class ProbeShaderValidation
{
    const string Path = "Packages/com.unity.render-pipelines.core/Editor/Lighting/ProbeVolume/VirtualOffset/TraceVirtualOffset.urtshader";
    [MenuItem("Tools/Gameplay/Rendering/Inspect Probe Shader")]
    public static void Inspect() => Report(false);
    [MenuItem("Tools/Gameplay/Rendering/Reimport Probe Shader")]
    public static void Reimport()
    {
        Report(true);
        const string package = "Packages/com.unity.render-pipelines.core";
        string directory = FileUtil.GetPhysicalPath(package);
        int count = 0;
        foreach (var file in Directory.GetFiles(directory, "*.urtshader", SearchOption.AllDirectories))
        {
            string assetPath = package + file.Substring(directory.Length).Replace('\\', '/');
            if (assetPath.Contains("/Tests/")) continue;
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            if (!AssetDatabase.LoadAssetAtPath<ComputeShader>(assetPath) || !AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RayTracingShader>(assetPath))
                throw new System.Exception("Shader import failed: " + assetPath);
            count++;
        }
        Debug.Log("PROBE_SHADER_REPAIR: PASS " + count + " unified ray tracing shader assets");
    }
    static void Report(bool reimport)
    {
        var report = new StringBuilder();
        report.AppendLine("Graphics API: " + SystemInfo.graphicsDeviceType);
        report.AppendLine("Importer: " + AssetImporter.GetAtPath(Path)?.GetType().FullName);
        void Assets(string stage)
        {
            report.AppendLine(stage);
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(Path))
            {
                if (!asset) continue;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long id);
                report.AppendLine(asset.GetType().FullName + " " + asset.name + " " + guid + ":" + id);
            }
            report.AppendLine("Compute loaded: " + (AssetDatabase.LoadAssetAtPath<ComputeShader>(Path) != null));
            report.AppendLine("RayTracing loaded: " + (AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RayTracingShader>(Path) != null));
        }
        Assets("Before");
        if (reimport)
        {
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Assets("After");
        }
        var args = System.Environment.GetCommandLineArgs();
        int reportArg = System.Array.IndexOf(args, "-probeReportRoot");
        string root = reportArg >= 0 && reportArg + 1 < args.Length ? args[reportArg + 1] : "../.utmp/ProbeShader";
        Directory.CreateDirectory(root);
        File.WriteAllText(System.IO.Path.Combine(root, (reimport ? "reimport" : "inspect") + ".txt"), report.ToString());
        Debug.Log(report.ToString());
    }
}
