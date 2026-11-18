// Bakes the site's lighting: overcast sky light, soft sun shadows and ambient occlusion into lightmaps (Quest: baked
// light is nearly free at run time). Run after XrSetup.BuildSite, which rebuilds the scene and drops the old bake:
// Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod SiteLighting.Bake -logFile <file>
// Output: Assets/Scenes/Site/ (lightmaps, lighting data) and Assets/Settings/SiteLighting.lighting.
using System.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

public static class SiteLighting
{
    const string SettingsPath = "Assets/Settings/SiteLighting.lighting";

    public static void Bake()
    {
        var scene = EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
        if (settings == null)
        {
            settings = new LightingSettings();
            AssetDatabase.CreateAsset(settings, SettingsPath);
        }
        settings.bakedGI = true;
        settings.realtimeGI = false;
        settings.mixedBakeMode = MixedLightingMode.Subtractive;
        settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        settings.directionalityMode = LightmapsMode.NonDirectional;   // half the lightmap memory; no normal-mapped bake
        settings.lightmapResolution = 8f;      // texels per metre near the trainee; renderers scale it down further away
        settings.lightmapPadding = 2;
        settings.lightmapMaxSize = 2048;
        settings.lightmapCompression = LightmapCompression.NormalQuality;
        settings.ao = true;
        settings.aoMaxDistance = 1.5f;
        settings.aoExponentIndirect = 1f;
        settings.aoExponentDirect = 0f;
        settings.directSampleCount = 32;
        settings.indirectSampleCount = 256;
        settings.environmentSampleCount = 128;
        settings.maxBounces = 3;
        // Open frames: the floors under the slabs get light only by bounce; a little more keeps them grey, not black.
        settings.indirectScale = 1.5f;
        EditorUtility.SetDirty(settings);
        Lightmapping.lightingSettings = settings;
        Lightmapping.giWorkflowMode = Lightmapping.GIWorkflowMode.OnDemand;

        var timer = Stopwatch.StartNew();
        bool ok = Lightmapping.Bake();
        timer.Stop();
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        long bytes = 0;
        foreach (var lm in LightmapSettings.lightmaps)
        {
            if (lm.lightmapColor != null) bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(lm.lightmapColor);
        }
        Debug.Log($"[SiteLighting] Bake {(ok ? "succeeded" : "FAILED")} in {timer.Elapsed.TotalSeconds:0} s; " +
                  $"lightmaps {LightmapSettings.lightmaps.Length}, editor memory {bytes / 1048576f:0.0} MB, " +
                  $"lighting data {(Lightmapping.lightingDataAsset != null ? AssetDatabase.GetAssetPath(Lightmapping.lightingDataAsset) : "none")}");
        if (!ok) EditorApplication.Exit(1);
    }
}
