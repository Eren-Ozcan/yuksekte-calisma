// Checks of project settings that the Quest build depends on (BUILD_BRIEF step 1, DESIGN 9).
// These run in the editor without a headset.
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class ProjectConfigTests
{
    const string SitePath = "Assets/Scenes/Site.unity";
    const string ManifestPath = "Assets/Plugins/Android/AndroidManifest.xml";

    [Test]
    public void Site_IsTheOnlyEnabledBuildScene()
    {
        var enabled = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        Assert.AreEqual(new[] { SitePath }, enabled);
    }

    [Test]
    public void Android_PlayerSettings_MatchQuestRequirements()
    {
        var android = NamedBuildTarget.Android;
        Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(android), "scripting backend");
        Assert.AreEqual(AndroidArchitecture.ARM64, PlayerSettings.Android.targetArchitectures, "ARM64 only");
        Assert.AreEqual(new[] { GraphicsDeviceType.Vulkan }, PlayerSettings.GetGraphicsAPIs(BuildTarget.Android), "Vulkan only");
        Assert.AreEqual(ColorSpace.Linear, PlayerSettings.colorSpace, "linear colour");
        Assert.GreaterOrEqual((int)PlayerSettings.Android.minSdkVersion, 32, "min API level");
    }

    [Test]
    public void UrpAsset_IsAssignedOnEveryQualityLevel()
    {
        Assert.IsInstanceOf<UniversalRenderPipelineAsset>(GraphicsSettings.defaultRenderPipeline, "default pipeline");
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            var pipeline = QualitySettings.GetRenderPipelineAssetAt(i);
            Assert.AreSame(GraphicsSettings.defaultRenderPipeline, pipeline, $"quality level {QualitySettings.names[i]}");
        }
    }

    [Test]
    public void UrpAsset_StaysInsideTheMobileVrBudget()
    {
        var asset = (UniversalRenderPipelineAsset)GraphicsSettings.defaultRenderPipeline;
        Assert.IsFalse(asset.supportsHDR, "HDR");
        Assert.AreEqual(4, asset.msaaSampleCount, "MSAA");
        Assert.AreEqual(1f, asset.renderScale, "render scale");
        Assert.IsFalse(asset.supportsCameraDepthTexture, "depth texture");
        Assert.IsFalse(asset.supportsCameraOpaqueTexture, "opaque texture");
        Assert.IsFalse(asset.supportsMainLightShadows, "main light shadows");
        Assert.AreEqual(LightRenderingMode.Disabled, asset.additionalLightsRenderingMode, "additional lights");
    }

    [Test]
    public void AndroidManifest_DeclaresQuestVrAndOptionalHandTracking()
    {
        Assert.IsTrue(File.Exists(ManifestPath), ManifestPath);
        string manifest = File.ReadAllText(ManifestPath);
        StringAssert.Contains("com.oculus.intent.category.VR", manifest);
        StringAssert.Contains("oculus.software.handtracking", manifest);
        // Controllers are the fallback, so hand tracking must not be required by the store.
        var line = manifest.Split('\n').First(l => l.Contains("oculus.software.handtracking"));
        StringAssert.Contains("android:required=\"false\"", line);
    }

    /// <summary>
    /// The Gradle step strips the INTERNET permission and the Meta telemetry id, and blocks INTERNET in the launcher
    /// (DESIGN: no network, no analytics). The step lives in the editor assembly, so it is reached by reflection.
    /// </summary>
    [Test]
    public void AndroidPrivacy_StripsNetworkAndTelemetry()
    {
        var type = System.Type.GetType("AndroidPrivacyPostprocess, Assembly-CSharp-Editor");
        Assert.IsNotNull(type, "AndroidPrivacyPostprocess not found");
        string dir = Path.Combine(Path.GetTempPath(), "wah_privacy_test");
        Directory.CreateDirectory(dir);
        string library = Path.Combine(dir, "library.xml"), launcher = Path.Combine(dir, "launcher.xml");
        File.WriteAllText(library, "<?xml version=\"1.0\" encoding=\"utf-8\"?><manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">"
            + "<uses-permission android:name=\"android.permission.INTERNET\" /><application>"
            + "<meta-data android:name=\"com.oculus.telemetry.project_guid\" android:value=\"x\" />"
            + "<meta-data android:name=\"com.oculus.vr.focusaware\" android:value=\"true\" /></application></manifest>");
        File.WriteAllText(launcher, "<?xml version=\"1.0\" encoding=\"utf-8\"?><manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"><application /></manifest>");
        int removed = (int)type.GetMethod("Strip").Invoke(null, new object[] { library });
        bool blocked = (bool)type.GetMethod("Block").Invoke(null, new object[] { launcher });
        string lib = File.ReadAllText(library), launch = File.ReadAllText(launcher);
        Assert.AreEqual(2, removed);
        StringAssert.DoesNotContain("android.permission.INTERNET", lib);
        StringAssert.DoesNotContain("telemetry", lib);
        StringAssert.Contains("focusaware", lib);
        Assert.IsTrue(blocked);
        StringAssert.Contains("tools:node=\"remove\"", launch);
        StringAssert.Contains("android.permission.INTERNET", launch);
    }
}
