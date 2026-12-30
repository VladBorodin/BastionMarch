using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BastionMarch.Presentation.EditorTools
{
    // One-scene verification player. Never switch profiles, write EditorBuildSettings
    // or reuse a previous product directory. Run only on a synchronised test copy.
    public static class OperationBuild
    {
        public static void Build()
        {
            string root=Directory.GetParent(Application.dataPath).FullName;
            if(!Application.isBatchMode || !root.EndsWith("-TestRunner",StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(Path.Combine(root,".bastionmarch")))
                throw new InvalidOperationException("Use the isolated Unity test runner.");
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("A Windows 64-bit editor target is required.");
            string id=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",System.Globalization.CultureInfo.InvariantCulture);
            string folder=Path.Combine(root,".bastionmarch","Players",id);
            if(Directory.Exists(folder)) throw new IOException("Player output already exists.");
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"BastionMarch.exe");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=new[]{"Assets/BastionMarch/Scenes/BastionOperation.unity"},
                locationPathName=path,
                target=BuildTarget.StandaloneWindows64,
                options=BuildOptions.StrictMode
            });
            if(report.summary.result!=BuildResult.Succeeded || report.summary.totalErrors>0 || !File.Exists(path))
                throw new InvalidOperationException($"Player build failed with {report.summary.totalErrors} errors");
            Debug.Log($"Operation player: {path}  ({report.summary.totalSize} bytes)");
        }
    }
}
