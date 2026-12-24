// Builds a Windows preview of the site that runs without a headset (mouse look, keyboard), for judging layout and timing.
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Win64 -executeMethod DesktopBuild.Build -logFile <file>
// Output: Builds/Desktop/YuksekteCalisma.exe. The Quest scene (Assets/Scenes/Site.unity) is not changed: the build uses a
// temporary copy without OVRManager, OVRCameraRig and the hands, plus a DesktopPreview component, and deletes it afterwards.
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DesktopBuild
{
    const string TempScenePath = "Assets/Scenes/SiteDesktopPreview_Temp.unity";
    internal static string BuildPath = "Builds/Desktop/YuksekteCalisma.exe";

    public static void Build()
    {
        bool ok = false;
        try
        {
            ok = MakeSceneAndBuild();
        }
        finally
        {
            AssetDatabase.DeleteAsset(TempScenePath);
        }
        if (!ok) EditorApplication.Exit(1);
    }

    public const string PreviewScenePath = "Assets/Scenes/SiteDesktopPreview.unity";

    /// <summary>
    /// The same headset-free copy of the site, kept as Assets/Scenes/SiteDesktopPreview.unity for Play in the editor
    /// (mouse and keyboard, as in the desktop build), and opened. Rebuild it after XrSetup.BuildSite.
    /// Batch: -executeMethod DesktopBuild.MakePreviewScene
    /// </summary>
    [MenuItem("Working at Height/Open Desktop Preview Scene (Play without headset)")]
    public static void MakePreviewScene()
    {
        if (!MakeScene(PreviewScenePath)) { if (Application.isBatchMode) EditorApplication.Exit(1); return; }
        if (!Application.isBatchMode) EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);
    }

    static bool MakeSceneAndBuild()
    {
        if (!MakeScene(TempScenePath)) return false;
        return BuildScene();
    }

    static bool MakeScene(string path)
    {
        var scene = EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);

        var rig = Object.FindFirstObjectByType<OVRCameraRig>();
        var placement = Object.FindFirstObjectByType<RigPlacement>();
        var director = Object.FindFirstObjectByType<FilmDirector>();
        if (rig == null || placement == null || director == null)
        {
            Debug.LogError($"[DesktopBuild] Site scene incomplete. Rig: {rig != null}, placement: {placement != null}, director: {director != null}");
            return false;
        }
        var centerEye = rig.centerEyeAnchor != null ? rig.centerEyeAnchor : rig.transform.Find("TrackingSpace/CenterEyeAnchor");
        var camera = centerEye.GetComponent<Camera>();

        // No headset: remove everything that talks to the XR runtime. Hands go entirely; the anchors stay as plain transforms.
        foreach (var hand in rig.GetComponentsInChildren<OVRHand>(true)) Object.DestroyImmediate(hand.gameObject);
        foreach (var emulator in rig.GetComponentsInChildren<OVRHeadsetEmulator>(true)) Object.DestroyImmediate(emulator);
        var manager = rig.GetComponent<OVRManager>();
        Object.DestroyImmediate(rig);
        if (manager != null) Object.DestroyImmediate(manager);

        foreach (var left in centerEye.root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            Debug.Log($"[DesktopBuild] Kept on the rig: {left.gameObject.name}/{left.GetType().Name}");
        }

        var preview = placement.gameObject.AddComponent<DesktopPreview>();
        var so = new SerializedObject(preview);
        so.FindProperty("head").objectReferenceValue = centerEye;
        so.FindProperty("eyeCamera").objectReferenceValue = camera;
        so.FindProperty("director").objectReferenceValue = director;

        // A grey-box worker for the free camera: follows the head, walks during the glides, falls at `kick`.
        var character = placement.gameObject.AddComponent<PreviewCharacter>();
        var co = new SerializedObject(character);
        co.FindProperty("head").objectReferenceValue = centerEye;
        co.FindProperty("rig").objectReferenceValue = centerEye.root;
        co.FindProperty("director").objectReferenceValue = director;
        co.FindProperty("placement").objectReferenceValue = placement;
        co.FindProperty("settings").objectReferenceValue = new SerializedObject(placement).FindProperty("settings").objectReferenceValue;
        co.ApplyModifiedPropertiesWithoutUndo();
        so.FindProperty("character").objectReferenceValue = character;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, path);
        return true;
    }

    static bool BuildScene()
    {
        string path = ProjectBootstrap.OutputPath(BuildPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { TempScenePath },
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        });
        Debug.Log($"[DesktopBuild] Build result: {report.summary.result}, size {report.summary.totalSize} bytes, errors {report.summary.totalErrors}, time {report.summary.totalTime}");
        return report.summary.result == BuildResult.Succeeded;
    }
}
