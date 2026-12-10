using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CargoSquad.Editor
{
    /// <summary>Reproducible Windows release; does not rewrite scene or Player Settings assets.</summary>
    public static class Phase3Build
    {
        public static void WindowsRelease()
        {
            const string scene = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
            string folder = Path.GetFullPath("Builds/Phase3/Windows");
            Directory.CreateDirectory(folder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.Combine(folder, "CargoSquad.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            Directory.CreateDirectory("ValidationResults/Phase3");
            File.WriteAllText("ValidationResults/Phase3/build-summary.json", JsonUtility.ToJson(new Summary
            {
                unity = Application.unityVersion, result = report.summary.result.ToString(),
                bytes = report.summary.totalSize.ToString(), seconds = report.summary.totalTime.TotalSeconds,
                errors = report.summary.totalErrors, warnings = report.summary.totalWarnings,
                scene = scene, developmentBuild = false
            }, true));
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Phase 3 build failed: " + report.summary.result);
        }

        [Serializable] class Summary
        {
            public string unity, result, bytes, scene;
            public double seconds;
            public int errors, warnings;
            public bool developmentBuild;
        }
    }
}
