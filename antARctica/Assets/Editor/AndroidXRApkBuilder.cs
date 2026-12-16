using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds the Android XR APK from the command line:
// Unity -batchmode -quit -projectPath <project> -buildTarget Android -executeMethod AndroidXRApkBuilder.Build
public static class AndroidXRApkBuilder
{
    const string Output = "Builds/antARctica.apk";

    public static void Build()
    {
#if UNITY_ANDROID_XR
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        EditorUserBuildSettings.buildAppBundle = false;
        // Stamp the build time, so Settings > Apps shows which build is installed and each build installs as an update.
        var now = System.DateTime.Now;
        PlayerSettings.bundleVersion = now.ToString("yyyy.MM.dd.HHmm");
        PlayerSettings.Android.bundleVersionCode = (int)(System.DateTime.UtcNow - new System.DateTime(2026, 1, 1, 0, 0, 0, System.DateTimeKind.Utc)).TotalMinutes;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Output,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        var summary = report.summary;
        Debug.Log($"[APK] {summary.result}: {Path.GetFullPath(Output)} ({summary.totalSize / 1e6:F1} MB, {summary.totalErrors} errors, {summary.totalWarnings} warnings)");
        if (summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
#else
        // Without the Android XR build profile, the Android XR package turns its features off and the APK won't run on Android XR devices.
        Debug.LogError("[APK] The active build profile isn't Android XR. Switch to it in File > Build Profiles first.");
        EditorApplication.Exit(1);
#endif
    }
}
