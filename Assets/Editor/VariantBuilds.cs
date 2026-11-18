// One build per vertigo variant, all with the Void fall, for side-by-side comparison (user request 2026-12-10).
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Win64 -executeMethod VariantBuilds.Desktop
//       or: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod VariantBuilds.Quest
// Output: Builds/Variants/<n>_<Variant>/YuksekteCalisma.exe and Builds/Variants/WorkingAtHeight_<n>_<Variant>.apk.
// Each APK gets its own application id and name so all four can be installed on the headset side by side.
// The settings asset and the player settings are restored afterwards.
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

public static class VariantBuilds
{
    const string SettingsPath = "Assets/Settings/PrototypeSettings.asset";
    static readonly VertigoVariant[] Variants = { VertigoVariant.Stretch, VertigoVariant.Drop, VertigoVariant.DollyZoom, VertigoVariant.None };

    public static void Desktop() => Run(false, System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-skipFirst") >= 0 ? 1 : 0);

    public static void Quest() => Run(true);

    static void Run(bool quest, int first = 0)
    {
        var settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>(SettingsPath);
        var savedFall = settings.fallVariant;
        var savedVertigo = settings.vertigoVariant;
        string savedDesktopPath = DesktopBuild.BuildPath, savedApkPath = ProjectBootstrap.BuildPath;
        var android = NamedBuildTarget.Android;
        string savedId = PlayerSettings.GetApplicationIdentifier(android);
        string savedName = PlayerSettings.productName;
        try
        {
            for (int i = first; i < Variants.Length; i++)
            {
                var variant = Variants[i];
                string tag = $"{i + 1}_{variant}";
                // A build reloads the assets: load the settings again each time.
                settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>(SettingsPath);
                settings.fallVariant = FallVariant.Void;
                settings.vertigoVariant = variant;
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
                Debug.Log($"[VariantBuilds] Building {tag} ({(quest ? "Quest" : "desktop")})");
                if (quest)
                {
                    PlayerSettings.SetApplicationIdentifier(android, $"{savedId}.v{i + 1}");
                    PlayerSettings.productName = $"{savedName} {i + 1} {variant}";
                    ProjectBootstrap.BuildPath = $"Builds/Variants/WorkingAtHeight_{tag}.apk";
                    Directory.CreateDirectory("Builds/Variants");
                    ProjectBootstrap.BuildAndroid();
                }
                else
                {
                    DesktopBuild.BuildPath = $"Builds/Variants/{tag}/YuksekteCalisma.exe";
                    DesktopBuild.Build();
                }
            }
        }
        finally
        {
            settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>(SettingsPath);
            settings.fallVariant = savedFall;
            settings.vertigoVariant = savedVertigo;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            DesktopBuild.BuildPath = savedDesktopPath;
            ProjectBootstrap.BuildPath = savedApkPath;
            PlayerSettings.SetApplicationIdentifier(android, savedId);
            PlayerSettings.productName = savedName;
            AssetDatabase.SaveAssets();
        }
    }
}
