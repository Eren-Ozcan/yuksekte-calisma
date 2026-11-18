// Batch-mode XR setup: OpenXR loader for Android, Meta XR OpenXR feature set, hand tracking, boot scene.
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod XrSetup.Run -logFile <file>
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

public static class XrSetup
{
    const string OpenXRLoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
    // From Meta XR Core SDK: Editor/OpenXRFeatures/MetaXRFeatureSet.cs (featureSetId).
    const string MetaXRFeatureSetId = "com.meta.openxr.featureset.metaxr";
    const string CameraRigPrefab = "Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab";
    const string HandPrefab = "Packages/com.meta.xr.sdk.core/Prefabs/OVRHandPrefab.prefab";

    public static void Run()
    {
        ProjectBootstrap.ConfigurePlayer();
        EnableOpenXRLoader();
        EnableOpenXRFeatures();
        EnableHandTracking();
        CreateBootScene();
        GenerateManifest();
        AssetDatabase.SaveAssets();
        Debug.Log("[XrSetup] Done.");
    }

    /// <summary>
    /// Meta's setup tool requires a custom manifest with a single GameActivity entry (Rules/AndroidCompatibility.cs).
    /// Generates it from the SDK template, or updates it with the current OVR settings if it exists.
    /// </summary>
    public static void GenerateManifest()
    {
        OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(silentMode: true);
        Debug.Log($"[XrSetup] Custom AndroidManifest.xml present: {OVRManifestPreprocessor.DoesAndroidManifestExist()}");
    }

    /// <summary>Step 2 entry point: manifest, then the grey-box site scene as the only build scene.</summary>
    public static void BuildSite()
    {
        ProjectBootstrap.ConfigurePlayer();
        GenerateManifest();
        SiteGreyboxBuilder.Build();
    }

    static void EnableOpenXRLoader()
    {
        // A fresh project has no XR settings asset until the Project Settings window is opened; create it here.
        // Mirrors XRGeneralSettingsPerBuildTarget.GetOrCreate (internal in XR Management 4.6.1).
        if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget allTargets) || allTargets == null)
        {
            var found = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
            if (found.Length > 0)
            {
                allTargets = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(found[0]));
            }
            else
            {
                allTargets = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                Directory.CreateDirectory("Assets/XR");
                AssetDatabase.CreateAsset(allTargets, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                Debug.Log("[XrSetup] Created XRGeneralSettingsPerBuildTarget asset.");
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, allTargets, true);
        }
        if (!allTargets.HasSettingsForBuildTarget(BuildTargetGroup.Android))
        {
            allTargets.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
        }
        if (!allTargets.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
        {
            allTargets.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        }
        EditorUtility.SetDirty(allTargets);

        var perTarget = allTargets.SettingsForBuildTarget(BuildTargetGroup.Android);
        if (perTarget == null || perTarget.Manager == null)
        {
            Debug.LogError("[XrSetup] Could not create XR settings for Android.");
            return;
        }
        var assigned = XRPackageMetadataStore.AssignLoader(perTarget.Manager, OpenXRLoaderType, BuildTargetGroup.Android);
        Debug.Log($"[XrSetup] OpenXR loader assigned for Android: {assigned}");
        perTarget.InitManagerOnStart = true;
        EditorUtility.SetDirty(perTarget);
    }

    static void EnableOpenXRFeatures()
    {
        foreach (var set in OpenXRFeatureSetManager.FeatureSetsForBuildTarget(BuildTargetGroup.Android))
        {
            Debug.Log($"[XrSetup] Feature set available: {set.featureSetId} '{set.name}' enabled={set.isEnabled}");
        }

        var metaSet = OpenXRFeatureSetManager.GetFeatureSetWithId(BuildTargetGroup.Android, MetaXRFeatureSetId);
        if (metaSet == null)
        {
            Debug.LogError("[XrSetup] Meta XR feature set not found for Android.");
        }
        else
        {
            metaSet.isEnabled = true;
            OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(BuildTargetGroup.Android);
        }

        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        foreach (var feature in settings.GetFeatures())
        {
            // Meta Quest Support is required for Quest builds (Android only). The controller profiles make
            // controllers work as the fallback input (Quest 2 Touch, Quest 3/3S Touch Plus).
            string[] wanted = { "MetaQuestFeature", "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile" };
            if (wanted.Contains(feature.GetType().Name) && !feature.enabled)
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
            }
        }
        foreach (var feature in settings.GetFeatures())
        {
            Debug.Log($"[XrSetup] Feature: {feature.GetType().Name} '{feature.name}' enabled={feature.enabled}");
        }
        EditorUtility.SetDirty(settings);
    }

    static void EnableHandTracking()
    {
        var config = OVRProjectConfig.CachedProjectConfig;
        config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
        OVRProjectConfig.CommitProjectConfig(config);
        Debug.Log($"[XrSetup] Hand tracking support: {config.handTrackingSupport}");
    }

    /// <summary>Instantiates OVRCameraRig (floor-level origin) with tracked hand meshes in the open scene.</summary>
    public static GameObject CreateRigWithHands()
    {
        var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CameraRigPrefab);
        var handAsset = AssetDatabase.LoadAssetAtPath<GameObject>(HandPrefab);
        if (rigAsset == null || handAsset == null)
        {
            Debug.LogError($"[XrSetup] Missing prefab. Rig: {rigAsset != null}, hand: {handAsset != null}");
            return null;
        }

        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset);
        // Stage, not FloorLevel: a system recenter must not move the scene during a run (DESIGN 11.7). Stage keeps the
        // floor at y = 0 and ignores recenter; the rig placement already works from the head's local position.
        rig.GetComponent<OVRManager>().trackingOriginType = OVRManager.TrackingOrigin.Stage;

        // The OpenXR hand types, as the project's hand skeleton version is OpenXR (OculusRuntimeSettings). With the
        // OVR types the skeleton finds its hand only after OVRHand.OnValidate corrects them, which is an editor
        // callback: nothing guarantees it for the built scene (device review 2026-12-13).
        AddHand(rig, handAsset, "LeftHandAnchor", OVRHand.Hand.HandLeft, OVRSkeleton.SkeletonType.XRHandLeft, OVRMesh.MeshType.XRHandLeft);
        AddHand(rig, handAsset, "RightHandAnchor", OVRHand.Hand.HandRight, OVRSkeleton.SkeletonType.XRHandRight, OVRMesh.MeshType.XRHandRight);
        return rig;
    }

    static void CreateBootScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var mainCamera = GameObject.Find("Main Camera");
        if (mainCamera != null) Object.DestroyImmediate(mainCamera);

        if (CreateRigWithHands() == null) return;

        // Reference geometry so that scale and floor height can be judged in the headset.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor_5x5m";
        floor.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.name = "Cube_0.5m_1.5mAhead";
        marker.transform.position = new Vector3(0f, 0.25f, 1.5f);
        marker.transform.localScale = Vector3.one * 0.5f;

        Directory.CreateDirectory(Path.GetDirectoryName(ProjectBootstrap.BootScenePath));
        EditorSceneManager.SaveScene(scene, ProjectBootstrap.BootScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ProjectBootstrap.BootScenePath, true) };
        Debug.Log("[XrSetup] Boot scene saved.");
    }

    static void AddHand(GameObject rig, GameObject handAsset, string anchorName, OVRHand.Hand hand,
        OVRSkeleton.SkeletonType skeleton, OVRMesh.MeshType mesh)
    {
        var anchor = rig.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == anchorName);
        if (anchor == null)
        {
            Debug.LogError($"[XrSetup] Anchor {anchorName} not found in OVRCameraRig.");
            return;
        }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(handAsset, anchor);
        instance.name = hand == OVRHand.Hand.HandLeft ? "OVRHandLeft" : "OVRHandRight";
        // Unpacked, so the scene file holds the hand types themselves. As a prefab instance only the difference to the
        // prefab is saved, and the SDK corrects the prefab in the editor's memory (OVRHand.OnValidate): the left hand's
        // types were then "no difference" and the file fell back to the prefab's own OVR types (2026-12-13).
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        SetEnum(instance.GetComponent<OVRHand>(), "HandType", (int)hand);
        SetEnum(instance.GetComponent<OVRSkeleton>(), "_skeletonType", (int)skeleton);
        SetEnum(instance.GetComponent<OVRMesh>(), "_meshType", (int)mesh);
    }

    // The hand-type fields are serialized privately; set them through SerializedObject so the override is saved.
    static void SetEnum(Object target, string field, int value)
    {
        if (target == null)
        {
            Debug.LogWarning($"[XrSetup] Component missing for field {field}.");
            return;
        }
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null)
        {
            var names = new System.Collections.Generic.List<string>();
            var it = so.GetIterator();
            if (it.NextVisible(true)) { do { names.Add(it.name); } while (it.NextVisible(false)); }
            Debug.LogError($"[XrSetup] Field {field} not found on {target.GetType().Name}; fields: {string.Join(", ", names)}");
            return;
        }
        prop.intValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log($"[XrSetup] {target.GetType().Name}.{field} = {value}");
    }
}
