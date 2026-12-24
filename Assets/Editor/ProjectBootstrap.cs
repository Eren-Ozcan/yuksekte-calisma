// Batch-mode entry points for setting up and building the project from the command line.
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod ProjectBootstrap.<Method> -logFile <file>
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ProjectBootstrap
{
    // Placeholders until the user picks the real identity (recorded in docs/PROGRESS.md as assumed).
    const string CompanyName = "Placeholder";
    const string ProductName = "Yuksekte Calisma";
    const string ApplicationId = "com.placeholder.workingatheight";

    public const string BootScenePath = "Assets/Scenes/Boot.unity";
    internal static string BuildPath = "Builds/WorkingAtHeight.apk";

    public static void ConfigurePlayer()
    {
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        PlayerSettings.companyName = CompanyName;
        PlayerSettings.productName = ProductName;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ApplicationId);
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.Android.bundleVersionCode = 1;

        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;

        // Required or recommended by Meta's Project Setup Tool report (Logs/pst_report.json).
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
        PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.pixelLightCount = 1;
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[Bootstrap] Player settings configured.");
    }

    /// <summary>
    /// Batch builds sometimes start with an empty JDK path ("JDK not found"), seen when other Unity editors are open.
    /// Points the Android tools at the JDK that ships with this editor, read through reflection so the editor code
    /// does not need a hard reference to the Android extension assembly.
    /// </summary>
    static void UseEmbeddedJdkIfUnset()
    {
        var type = System.Type.GetType("UnityEditor.Android.AndroidExternalToolsSettings, UnityEditor.Android.Extensions");
        var property = type?.GetProperty("jdkRootPath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (property == null)
        {
            Debug.LogWarning("[Bootstrap] AndroidExternalToolsSettings.jdkRootPath not found; leaving the JDK as it is.");
            return;
        }
        string current = property.GetValue(null) as string;
        string embedded = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer", "OpenJDK");
        Debug.Log($"[Bootstrap] JDK before build: '{current}'");
        if (string.IsNullOrEmpty(current) && Directory.Exists(embedded))
        {
            property.SetValue(null, embedded);
            Debug.Log($"[Bootstrap] JDK set to the embedded one: '{embedded}'");
        }
    }

    public static void BuildAndroid() => Build(BuildPath);

    /// <summary>
    /// The unattended device test's build: the same app with <see cref="DeviceAutoRun"/> compiled in, to its own file.
    /// Never the one to hand out.
    /// </summary>
    public static void BuildAndroidAutoRun() => Build("Builds/WorkingAtHeight-autorun.apk", "WAH_AUTORUN");

    /// <summary>
    /// The path for a player: as given, or the same file name under the folder after -buildDir on the command line
    /// (another disk when this one is full).
    /// </summary>
    internal static string OutputPath(string path)
    {
        var args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "-buildDir");
        return at < 0 || at + 1 >= args.Length ? path : Path.Combine(args[at + 1], path.StartsWith("Builds/") ? path.Substring(7) : Path.GetFileName(path));
    }

    static void Build(string path, params string[] defines)
    {
        path = OutputPath(path);
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0)
        {
            scenes = new[] { BootScenePath };
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        UseEmbeddedJdkIfUnset();
        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = path,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
            extraScriptingDefines = defines,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"[Bootstrap] Build result: {report.summary.result}, size {report.summary.totalSize} bytes, errors {report.summary.totalErrors}, time {report.summary.totalTime}");
        if (report.summary.result != BuildResult.Succeeded)
        {
            EditorApplication.Exit(1);
        }
    }
}
