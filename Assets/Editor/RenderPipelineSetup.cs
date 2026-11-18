// Creates and assigns a lean URP asset for Quest 2 (DESIGN 9: 72 fps on mobile hardware).
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod RenderPipelineSetup.Run -logFile <file>
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class RenderPipelineSetup
{
    const string AssetPath = "Assets/Settings/URP_Quest.asset";
    const string RendererPath = "Assets/Settings/URP_Quest_Renderer.asset";

    public static void Run()
    {
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
        if (asset == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, RendererPath);
            asset = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(asset, AssetPath);
            Debug.Log("[URP] Created " + AssetPath);
        }

        // Mobile VR budget: no HDR, no post-process textures, no real-time shadows, 4x MSAA (Meta's usual VR default).
        asset.supportsHDR = false;
        asset.msaaSampleCount = 4;
        asset.renderScale = 1f;
        asset.supportsCameraDepthTexture = false;
        asset.supportsCameraOpaqueTexture = false;
        asset.shadowDistance = 0f;
        // These two have no public setter in URP 17.3; set the serialized fields behind them.
        var so = new SerializedObject(asset);
        so.FindProperty("m_MainLightShadowsSupported").boolValue = false;
        so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
        so.FindProperty("m_AnyShadowsSupported").boolValue = false;
        so.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.Disabled;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);

        GraphicsSettings.defaultRenderPipeline = asset;
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = asset;
        }
        AssetDatabase.SaveAssets();
        RemoveVertigoBlurFeature();
        Debug.Log($"[URP] Assigned. Default pipeline: {GraphicsSettings.defaultRenderPipeline?.name}, quality levels: {QualitySettings.names.Length}");
    }

    const string VertigoBlurMaterialPath = "Assets/Materials/Effects/VertigoBlur.mat";
    const string VertigoBlurFeatureName = "VertigoBlur";

    /// <summary>
    /// The BlurSway vertigo variant was removed (user decision 2026-12-09): takes its full-screen pass off the Quest
    /// renderer and deletes its material, so no full-screen pass ships. The renderer then has no features, and its
    /// intermediate texture mode is Auto (Always forces an extra full-screen copy on Quest).
    /// </summary>
    public static void RemoveVertigoBlurFeature()
    {
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (data == null) { Debug.LogWarning("[URP] Renderer missing."); return; }
        int removed = 0;
        for (int i = data.rendererFeatures.Count - 1; i >= 0; i--)
        {
            var feature = data.rendererFeatures[i];
            if (feature != null && feature.name != VertigoBlurFeatureName) continue;
            data.rendererFeatures.RemoveAt(i);
            if (feature != null) Object.DestroyImmediate(feature, true);
            removed++;
        }
        var so = new SerializedObject(data);
        var map = so.FindProperty("m_RendererFeatureMap");
        map.arraySize = data.rendererFeatures.Count;
        for (int i = 0; i < data.rendererFeatures.Count; i++)
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i], out _, out long id))
                map.GetArrayElementAtIndex(i).longValue = id;
        so.ApplyModifiedPropertiesWithoutUndo();
        data.intermediateTextureMode = IntermediateTextureMode.Auto;
        EditorUtility.SetDirty(data);
        if (AssetDatabase.LoadAssetAtPath<Material>(VertigoBlurMaterialPath) != null) AssetDatabase.DeleteAsset(VertigoBlurMaterialPath);
        AssetDatabase.SaveAssets();
        if (removed > 0) Debug.Log($"[URP] Removed {removed} vertigo blur pass(es) from the renderer.");
    }
}
