#if UNITY_EDITOR
// Copy only to Assets/Editor in an isolated, verified Windows export.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildRoutePlayer
{
    public static void Run()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        string output = Path.Combine(Directory.GetParent(project).FullName, "Player");
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (!Application.isBatchMode || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("GoldfishP8Route", StringComparison.Ordinal) ||
            File.Exists(Path.Combine(project, ".git")) || Directory.Exists(Path.Combine(project, ".git")) ||
            Directory.Exists(Path.Combine(Application.dataPath, "Appdata")) ||
            Directory.Exists(Path.Combine(Application.dataPath, "gameData")) ||
            !File.Exists(Path.Combine(Application.dataPath, "RoutePlayerProbe.cs")) ||
            Directory.EnumerateFileSystemEntries(output).Any() ||
            !scenes.SequenceEqual(new[] { "Assets/Scenes/Main Menu.unity", "Assets/Scenes/Game Scene.unity" }))
            throw new InvalidOperationException("只允许在已核验的空白隔离副本中构建。");

        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            target = BuildTarget.StandaloneWindows64,
            locationPathName = Path.Combine(output, "Route.exe"),
            extraScriptingDefines = new[] { "GOLDFISH_ROUTE_TRIAL" },
            options = BuildOptions.None
        });
        Debug.Log($"P8BUILD result={result.summary.result} errors={result.summary.totalErrors} bytes={result.summary.totalSize}");
        if (result.summary.result != BuildResult.Succeeded || result.summary.totalErrors != 0)
            throw new InvalidOperationException("独立路线构建未成功。");
    }
}
#endif
