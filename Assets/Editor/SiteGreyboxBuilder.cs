// Builds the grey-box construction site scene for prototype step 2 (DESIGN 5, 12).
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod SiteGreyboxBuilder.Build -logFile <file>
// Re-running replaces the scene; hand edits to Assets/Scenes/Site.unity are lost.
//
// World layout (metres): slab top of the trainee's building at y = 0, slab edge at z = 0, plank along +z,
// street 9 m below at y = -9 running along x in the gap between the buildings.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SiteGreyboxBuilder
{
    public const string ScenePath = "Assets/Scenes/Site.unity";
    const string SettingsPath = "Assets/Settings/PrototypeSettings.asset";
    const string CueTablePath = "Assets/Settings/CueTable.asset";
    // The voice track (audio/staging/manifest.md: Demucs voice stem, rain leak reduced; same timing as the mix, 128 s).
    // Leveled phrase by phrase to -22 dBFS, 48 kHz mono (Tools/level_voice.py, audit 2026-12-09); voice_full_clean.wav is its source.
    const string NarrationPath = "Assets/Audio/Voice/voice_full_leveled.wav";
    const string AudioFolder = "Assets/Audio";
    const string EffectsFolder = "Assets/Materials/Effects";
    /// <summary>The bedroom (DESIGN 6.4) stands far from the site, beyond the camera's far plane, above the slab plane
    /// so the vertigo stretch never touches it.</summary>
    public static readonly Vector3 BedroomOrigin = new Vector3(0f, 0f, -600f);

    // Neighbourhood layout (metres), from the user's site plan. x across the view, z along the plank.
    const float RowWidth = 8f;          // the trainee's row of flats, and both construction frames
    const float RowHalf = RowWidth / 2f;
    const float OppositeDepth = 5f;     // the opposite frame along z
    const float SideStreetWidth = 12f;  // two-lane street: 2.5 m sidewalk, 7 m road, 2.5 m sidewalk
    const float SideStreetOuter = RowHalf + SideStreetWidth; // 16: far edge of the first side street
    const float FlatsRowDepth = 14f;    // rows of flats beyond the side streets
    const float MainRoadZ = 22f;        // centre of the main road between the neighbourhood and the OSB
    // Traffic enters and leaves the main road at 320 m, behind the 300 m backdrop cylinder (BuildBackdrop), so no car
    // pops in or out in view (user feedback 2026-12-07); the asphalt runs on to 330 m.
    const float MainRoadEnd = 320f;
    // Where the film's truck comes onto the main road. Not further out: the film starts it on the `step_on` cue to be
    // under the plank truckUnderPlank after `nobody`, which leaves 13.8 s, and from here the drive takes 13 s. It looks
    // for room between the cars over the next 50 m (ScriptedMover.StartSearch), so it appears at x -100 to -50: behind
    // the rows of flats (x -30 to -16, up to z 11) for anyone on the near half of the plank.
    const float TruckStartX = -100f;
    const float MainRoadLength = 660f;
    const float MainRoadCarLane = 2.2f; // car lanes from the main road's centre line; trucks keep to the outer lanes
    // Cross-street lanes from the centre line. The side streets are one way and drive down the middle: parked cars
    // take both curbs (SiteDetails.ParkedCars).
    const float SideStreetLane = 1.5f;
    const float MainRoadWidth = 16f;    // four lanes
    const float NeighbourhoodFrontZ = 11f; // where the rows end, at the sidewalk of the main road
    const float NeighbourhoodBackZ = -150f;

    static readonly float[] CrossStreets = { -60f, -110f };

    static PrototypeSettings settings;
    static readonly List<float> sideStreetCentres = new List<float>();

    public static void Build()
    {
        settings = LoadOrCreateSettings();
        SiteLook.ReadCommandLine();
        SiteDetails.Begin();
        VehicleKit.Begin();
        PropKit.Begin();
        ScenePropKit.Begin();
        GlovesKit.Begin();
        PeopleKit.Begin();
        carShadow = null;
        groundShade = null;
        buildingShade = null;
        TreeKit.Begin();
        sideStreetCentres.Clear();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var concrete = Mat("Concrete", new Color(0.55f, 0.55f, 0.53f));
        var concreteDark = Mat("ConcreteDark", new Color(0.36f, 0.36f, 0.35f));
        var wood = Mat("WetPlank", new Color(0.32f, 0.24f, 0.16f), 0.55f);
        var asphalt = Mat("Asphalt", new Color(0.12f, 0.12f, 0.13f), 0.45f);
        var pavement = Mat("Pavement", new Color(0.4f, 0.4f, 0.4f));
        var factoryLit = Mat("FactoryLit", new Color(0.9f, 0.75f, 0.45f));
        factoryLit.EnableKeyword("_EMISSION");
        factoryLit.SetColor("_EmissionColor", new Color(1.2f, 0.9f, 0.5f));
        var boot = Mat("Boots", new Color(0.15f, 0.13f, 0.1f));
        Color[] carColors = { new Color(0.7f, 0.1f, 0.1f), new Color(0.85f, 0.85f, 0.85f), new Color(0.1f, 0.2f, 0.5f), new Color(0.2f, 0.2f, 0.2f), new Color(0.8f, 0.7f, 0.2f), new Color(0.3f, 0.45f, 0.3f) };

        SetupEnvironment();

        float h = settings.slabHeight;
        float gap = settings.gapWidth;

        // Layout from the user's site plan (docs/references/user_site_plan_2026-12-07.png, docs/scene.md):
        // the trainee's building is the front end of a row of attached flats; a one-lane street with two sidewalks
        // runs under the plank; the opposite building is a shallow frame; behind it a wide main road, then the OSB.
        // Two-lane streets run along both sides of the row, with more rows of flats beyond them.

        // Trainee's building: narrow open concrete frame (8 m wide, 12 m deep), three slabs (DESIGN 5).
        var near = new GameObject("NearBuilding").transform;
        BuildFrame(near, zFront: 0f, zBack: -12f, floors: 3, h, concrete, concreteDark, width: RowWidth);
        // Opposite building: top slab level with the trainee's slab so the plank is horizontal.
        // As wide as the trainee's building, only 5 m deep, so the main road and the OSB show right behind it.
        var far = new GameObject("OppositeBuilding").transform;
        BuildFrame(far, zFront: gap, zBack: gap + OppositeDepth, floors: 3, h, concrete, concreteDark, width: RowWidth);

        // Plank: lying on both slabs (bottom at slab level, 0.6 m on each), so it visibly rests on the opposite building
        // (user feedback 2026-12-07: it looked as if it ended at the far slab's edge when sunk flush into the slabs).
        var plank = Box("Plank", null, new Vector3(0f, settings.plankThickness / 2f, gap / 2f),
            new Vector3(settings.plankWidth, settings.plankThickness, settings.plankLength), wood);
        plank.transform.localRotation = Quaternion.Euler(0.4f, 0f, 0f); // slightly bowed look: one end a touch lower
        // Cut into 10 cm strips along its length so it can bend: it dips and twists over the gap while its ends stay
        // on the slabs (PlankMotion; user feedback 2026-12-10: the whole plank sank and rocked into the concrete).
        if (SiteLook.Textured)
            plank.GetComponent<MeshFilter>().sharedMesh = SiteLook.BoxMesh(
                new Vector3(settings.plankWidth, settings.plankThickness, settings.plankLength), false, null,
                Mathf.CeilToInt(settings.plankLength / 0.1f));
        var harnessModel = BuildHarness(near, out var heldHarness);

        // The street under the plank: one lane with a sidewalk on each side, joining the two side streets.
        var street = new GameObject("Street").transform;
        const float sidewalk = 1.5f;
        // Between the first side streets only: their own asphalt takes over there (no coplanar overlap, which flickers).
        float plankStreetHalf = RowHalf + 2.5f;
        Box("Asphalt", street, new Vector3(0f, -h - 0.05f, gap / 2f), new Vector3(2f * plankStreetHalf, 0.1f, gap - 2f * sidewalk), asphalt);
        Box("SidewalkNear", street, new Vector3(0f, -h + 0.05f, sidewalk / 2f), new Vector3(2f * RowHalf, 0.2f, sidewalk), pavement);
        Box("SidewalkFar", street, new Vector3(0f, -h + 0.05f, gap - sidewalk / 2f), new Vector3(2f * RowHalf, 0.2f, sidewalk), pavement);
        // Surroundings (DESIGN 5): the neighbourhood around the trainee, the main road and the OSB ahead.
        var surroundings = new GameObject("Surroundings").transform;
        var rng = new System.Random(7);
        BuildNeighbourhood(surroundings, rng, h, gap, asphalt, pavement, concrete, carColors);

        // An occasional car creeps through, one way (the street is a single 3 m lane): in from the far west end of the
        // main road, right into the left side street, left under the plank, right into the right side street and on
        // into the neighbourhood, east along the first cross street and back to the main road up the next northbound
        // street (StreetTraffic route mode: no car appears in the middle of a street). The old route went straight back
        // out to the main road 20 m on, which looked pointless (user feedback 2026-12-10).
        // DESIGN 13.3: a car below every 6-10 s (the settings' interval). The route is long (in and out along the main
        // road), so the pool needs about 7 cars or it runs dry and the street goes quiet for 25-40 s (audit 2026-12-09).
        var streetTraffic = CreateTraffic("Traffic", Vector3.zero, 0f, halfLength: SideStreetOuter, laneOffset: 0f,
            count: 7, carColors, detailed: true, intervalMin: -1f, intervalMax: -1f, prewarm: 3,
            routes: new List<Vector3[]> { PlankRoute(-h, gap) });
        BuildIndustrialZone(surroundings, rng, h, factoryLit);
        BuildBackdrop();
        if (CloudSky) BuildSky();

        // Details from the Turkish street references (SiteDetails): curbs, markings, poles, balconies, shops,
        // the construction site's bars, bricks and hoarding, the OSB yard.
        SiteDetails.Decorate(new SiteDetails.Layout
        {
            Ground = -h, Gap = gap, RowHalf = RowHalf, SideStreets = sideStreetCentres, CrossStreets = CrossStreets,
            MainRoadZ = MainRoadZ, MainRoadWidth = MainRoadWidth,
            NeighbourhoodFrontZ = NeighbourhoodFrontZ, NeighbourhoodBackZ = NeighbourhoodBackZ,
            CrossStreetHalf = RowHalf + 3f * (SideStreetWidth + FlatsRowDepth),
        }, surroundings, street, near, far, surroundings.Find("IndustrialZone"));

        // Start spot: on the slab, 0.6 m before the edge, facing along the plank (DESIGN 5, 12.1).
        var startSpot = new GameObject("StartSpot").transform;
        startSpot.SetPositionAndRotation(new Vector3(0f, 0f, -settings.startToEdge), Quaternion.identity);

        // Camera rig with hands, comfort vignette and screen fade on the eye camera.
        var rig = XrSetup.CreateRigWithHands();
        rig.transform.SetPositionAndRotation(startSpot.position, startSpot.rotation);
        var centerEye = FindChild(rig.transform, "CenterEyeAnchor");
        // Master gain and limiter on the listener (audit 2026-12-09: the mix sat at -23.3 LUFS; target -18).
        var listener = rig.GetComponentInChildren<AudioListener>(true);
        if (listener != null) listener.gameObject.AddComponent<MasterLimiter>();
        else Debug.LogWarning("[SiteGreybox] No audio listener on the rig: master limiter skipped.");
        var camera = centerEye.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = RenderSettings.fogColor;
        camera.nearClipPlane = RigPlacement.EyeNearClip;
        camera.farClipPlane = 450f;
        var ovrVignette = centerEye.gameObject.AddComponent<OVRVignette>();
        var fade = centerEye.gameObject.AddComponent<OVRScreenFade>();
        fade.fadeTime = 0.5f;
        fade.fadeOnStart = false; // the film director owns the fade (ViewFader)
        // URP draws transparent queues up to 5000: the fade at 4999, the text over it at 5000 (ViewFader).
        fade.renderQueue = 4999;

        var systems = new GameObject("Systems");
        var comfort = systems.AddComponent<ComfortVignette>();
        SetRef(comfort, "settings", settings);
        SetRef(comfort, "vignette", ovrVignette);

        var placement = systems.AddComponent<RigPlacement>();
        SetRef(placement, "settings", settings);
        SetRef(placement, "rig", rig.transform);
        SetRef(placement, "startSpot", startSpot);
        SetRef(placement, "head", centerEye);
        SetRef(placement, "vignette", comfort);

        // The film (DESIGN 11, 13): cue clock with the narration, plank motion, vertigo, weather, scripted pass-bys,
        // the bedroom, and the director that hangs them on the cues.
        var narration = systems.AddComponent<AudioSource>();
        narration.clip = LoadNarration();
        narration.playOnAwake = false;
        narration.spatialBlend = 0f;
        narration.loop = false;
        var timeline = systems.AddComponent<CueTimeline>();
        SetRef(timeline, "table", LoadOrCreateCueTable());
        SetRef(timeline, "narration", narration);

        var plankMotion = plank.AddComponent<PlankMotion>();
        SetRef(plankMotion, "settings", settings);
        SetRef(plankMotion, "load", centerEye);

        var vertigo = systems.AddComponent<VertigoEffect>();
        SetRef(vertigo, "settings", settings);
        SetRef(vertigo, "placement", placement);
        SetRef(vertigo, "head", centerEye);

        var effectsObject = new GameObject("SceneEffects");
        var effects = effectsObject.AddComponent<SceneEffects>();
        SetRef(effects, "settings", settings);
        SetRef(effects, "rainMaterial", RainMaterial());
        SetRef(effects, "gritMaterial", concreteDark);
        SetRef(effects, "eyeCamera", camera);

        var truck = BuildTruck(h, gap);
        var pedestrian = BuildPedestrian(h, gap);
        BuildSidewalkWalkers(h);
        var bedSpot = BuildBedroom();
        var bedroomEffects = BuildBedroomEffects();
        var haptics = systems.AddComponent<ControllerHaptics>();
        SetRef(haptics, "settings", settings);
        var sounds = systems.AddComponent<SoundCues>();
        // BlurSway and its full-screen pass were removed (user decision 2026-12-09): drop the pass from the renderer.
        RenderPipelineSetup.RemoveVertigoBlurFeature();
        var seagull = BuildSeagull();
        var watch = BuildWristwatch(rig.transform);
        var palm = BuildPalmRain(rig.transform, haptics);
        var gloves = BuildGloves(rig.transform);
        // Gloves on the held controllers (slice 2, A4): the watch, the palm drops and the guided actions read their hands.
        var controllerGloves = BuildControllerGloves(rig.transform);
        SetRef(watch, "controllerHands", controllerGloves);
        SetRef(watch, "eye", centerEye);
        SetRef(palm, "controllerHands", controllerGloves);

        var faderText = BuildFaderText(centerEye);
        var fader = centerEye.gameObject.AddComponent<ViewFader>();
        SetRef(fader, "screenFade", fade);
        SetRef(fader, "text", faderText);

        var director = systems.AddComponent<FilmDirector>();
        SetRef(director, "settings", settings);
        SetRef(director, "timeline", timeline);
        SetRef(director, "placement", placement);
        SetRef(director, "head", centerEye);
        SetRef(director, "fader", fader);
        SetRef(director, "plank", plankMotion);
        SetRef(director, "vertigo", vertigo);
        SetRef(director, "effects", effects);
        SetRef(director, "truck", truck);
        SetRef(director, "pedestrian", pedestrian);
        SetRef(director, "streetBelow", streetTraffic);
        SetRef(director, "bedSpot", bedSpot);
        SetRef(director, "haptics", haptics);
        SetRef(director, "sounds", sounds);
        // Trainer controls on a Touch controller for the prototype test: restart, fall and vertigo variant, start.
        var trainer = systems.AddComponent<TrainerControls>();
        SetRef(trainer, "director", director);
        SetRef(trainer, "fader", fader);
        SetRef(director, "bedroom", bedroomEffects);
        SetRef(director, "seagull", seagull);
        SetRef(director, "palm", palm);
        SetRef(director, "watch", watch);
        SetRef(director, "gloves", gloves);
        SetRef(director, "controllerGloves", controllerGloves);
        // The harness to take, look at and put back (slice 3, W3); null without the harness kit.
        var harnessGrab = BuildHarnessGrab(harnessModel, heldHarness, systems, rig.transform, timeline, startSpot, plankMotion);
        if (harnessGrab != null) SetRef(director, "harness", harnessGrab);
        // A hand holding the harness keeps its controller glove closed (the open hand otherwise, 2026-12-24).
        if (harnessGrab != null) SetRef(controllerGloves, "harness", harnessGrab);
        // The actions the voice waits for (docs/INTERACTION_PLAN.md, build contract slices 1, 2 and 3).
        var guided = BuildGuidedActions(rig.transform, centerEye, startSpot, surroundings, gap, palm, watch, controllerGloves, harnessGrab);
        SetRef(director, "actions", guided);
        // Walk mode (slice 2, B4): the steps are positions on the plank, read from the rig placement.
        SetRef(guided, "placement", placement);
        // The hint while the voice waits (slice 2, A3).
        BuildHintDisplay(centerEye, guided, startSpot, gap);
        // Walk mode (slice 2, part B): thumbstick walk and turn, and the transparent walls at the limits.
        BuildWalkControls(director, placement, comfort);

        // Feet stand-in: two boots under the head, with trouser legs up to the hips (Tools/Blender/boots.py; user
        // feedback 2026-12-08: the box boots looked bad, the legs should show). Boxes when the models are missing.
        var feet = new GameObject("FeetStandIn").transform;
        var bootLeft = LoadModelMesh("Assets/Models/Boots/Boot_Left.fbx");
        var bootRight = LoadModelMesh("Assets/Models/Boots/Boot_Right.fbx");
        var legMesh = LoadModelMesh("Assets/Models/Boots/Leg.fbx");
        var hipsMesh = LoadModelMesh("Assets/Models/Boots/Hips.fbx");
        // Torso_v5 (slice 4, gloves_v8.py): a body in a work jacket seen from above (chest and belly, collar, zip, pockets,
        // hi-vis bands), same origin, stretch line and shoulders as Torso_v4.
        var torsoMesh = LoadModelMesh("Assets/Models/Boots/Torso_v5.fbx");
        var upperArmMesh = LoadModelMesh("Assets/Models/Boots/UpperArm.fbx");
        var forearmMesh = LoadModelMesh("Assets/Models/Boots/Forearm.fbx");
        if (bootLeft != null && bootRight != null && legMesh != null && hipsMesh != null)
        {
            // Matte tan work-boot leather (boots v2, audit 2026-12-09: the glossy dark brown read as a dress shoe).
            var leather = Mat("BootLeather", new Color(0.46f, 0.36f, 0.25f), 0.12f);
            var rubber = Mat("BootRubber", new Color(0.04f, 0.04f, 0.04f), 0.1f);
            var cloth = Mat("Trousers", new Color(0.1f, 0.11f, 0.15f), 0.05f);
            MeshPart("BootLeft", feet, bootLeft, new Vector3(-0.11f, 0f, 0.02f), leather, rubber, cloth);
            MeshPart("BootRight", feet, bootRight, new Vector3(0.11f, 0f, 0.02f), leather, rubber, cloth);
            MeshPart("LegLeft", feet, legMesh, Vector3.zero, cloth);
            MeshPart("LegRight", feet, legMesh, Vector3.zero, cloth);
            MeshPart("Hips", feet, hipsMesh, Vector3.zero, cloth, leather);
            // The work jacket (torso and sleeves, v8 kit) is on the gloves' palette: one material slot "GlovesPalette"
            // for the whole upper-body kit (the v7 lining cap in its own dark material read as a hollow tube).
            var jacket = GlovesKit.Available ? GlovesKit.Material() : Mat("Jacket", new Color(0.2f, 0.21f, 0.18f), 0.05f);
            if (torsoMesh != null) MeshPart("Torso", feet, torsoMesh, Vector3.zero, jacket);
            // Jacket sleeves (slice 3, W2.3; ArmRig stretches them from the shoulder to the glove's SleeveEnd); the hem's
            // inside closes in jacket cloth. Saved hidden: they show only with their glove.
            if (upperArmMesh != null && forearmMesh != null)
            {
                foreach (var (name, mesh) in new[] { ("UpperArmLeft", upperArmMesh), ("ForearmLeft", forearmMesh),
                                                     ("UpperArmRight", upperArmMesh), ("ForearmRight", forearmMesh) })
                {
                    var sleeve = MeshPart(name, feet, mesh, Vector3.zero, jacket);
                    sleeve.GetComponent<MeshRenderer>().lightProbeUsage = LightProbeUsage.BlendProbes;
                    sleeve.SetActive(false);
                }
            }
        }
        else
        {
            Box("BootLeft", feet, new Vector3(-0.11f, 0.06f, 0.02f), new Vector3(0.11f, 0.12f, 0.29f), boot, world: false);
            Box("BootRight", feet, new Vector3(0.11f, 0.06f, 0.02f), new Vector3(0.11f, 0.12f, 0.29f), boot, world: false);
        }
        var feetComponent = feet.gameObject.AddComponent<FeetStandIn>();
        SetRef(feetComponent, "head", centerEye);
        SetRef(feetComponent, "rig", rig.transform);
        SetRef(feetComponent, "placement", placement);
        SetRef(feetComponent, "plank", plank.transform);
        // Walk mode steps (slice 3, W2.4) read the interaction model from the settings.
        SetRef(feetComponent, "settings", settings);
        // Awake in the bedroom the torso and the sleeves are pyjamas (FeetStandIn.SitInBed).
        if (GlovesKit.WakeAvailable)
        {
            SetRef(feetComponent, "pyjamas", GlovesKit.Pyjamas());
            SetRef(feetComponent, "pyjamaTrousers", Mat("PyjamaTrousers", GlovesKit.PyjamaCloth, 0.04f));
        }
        // The arms (slice 3, W2.3), posed by the body at the end of each frame.
        var armRig = feet.gameObject.AddComponent<ArmRig>();
        SetRef(armRig, "hands", controllerGloves);
        SetRef(armRig, "settings", settings);
        SetRef(director, "feet", feetComponent);

        var filmAudio = BuildFilmAudio(systems, timeline, sounds, narration, centerEye, feet, bedSpot, seagull, truck != null ? truck.gameObject : null, near);
        // The early fall's sound (slice 3, W4): the site stops, the fall rush, the narrator's line slot.
        SetRef(director, "filmAudio", filmAudio);

        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[SiteGreybox] Scene built: " + ScenePath);
    }

    static CueTable LoadOrCreateCueTable()
    {
        var asset = AssetDatabase.LoadAssetAtPath<CueTable>(CueTablePath);
        if (asset != null) return asset;
        Directory.CreateDirectory(Path.GetDirectoryName(CueTablePath));
        asset = CueTable.CreateDefault();
        AssetDatabase.CreateAsset(asset, CueTablePath);
        return asset;
    }

    /// <summary>
    /// The voice track (128 s): streamed, Vorbis, mono (a voice in the middle; half the decoding). The cues follow its
    /// play position.
    /// </summary>
    static AudioClip LoadNarration()
    {
        var clip = ImportClip(NarrationPath, mono: true);
        if (clip == null) Debug.LogWarning("[SiteGreybox] Narration not found at " + NarrationPath + "; the timeline runs on game time.");
        return clip;
    }

    /// <summary>
    /// Imports a clip with Quest settings: Vorbis throughout; streamed when over 20 s (voice track, beds, the long
    /// thunder roll), compressed in memory when over 1.5 s, decompressed on load when shorter (creaks, squeaks, beats:
    /// small and played often). Mono clips stay mono and are placed in 3D by FilmAudio; stereo beds play 2D.
    /// </summary>
    static AudioClip ImportClip(string path, bool mono = false)
    {
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null) return null;
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        float length = clip != null ? clip.length : 0f;
        var load = length > 20f ? AudioClipLoadType.Streaming : length > 1.5f ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
        float quality = path == NarrationPath ? 0.6f : length > 20f ? 0.45f : 0.5f;
        // Clips held in memory load with the scene, not on the main thread at their first Play() (the fall rush plays
        // on the kick frame). Streamed clips open their stream at Play() anyway.
        bool preload = load != AudioClipLoadType.Streaming;
        // The narration is leveled offline: Normalize would set its gain from its loudest sample instead.
        var serialized = new SerializedObject(importer);
        var normalizeProp = serialized.FindProperty("m_Normalize") ?? serialized.FindProperty("normalize");
        bool normalize = path != NarrationPath;
        bool normalizeWrong = normalizeProp != null && normalizeProp.boolValue != normalize;
        var sample = importer.defaultSampleSettings;
        if (sample.loadType != load || sample.compressionFormat != AudioCompressionFormat.Vorbis || Mathf.Abs(sample.quality - quality) > 0.001f
            || importer.forceToMono != mono || sample.preloadAudioData != preload || normalizeWrong)
        {
            if (normalizeWrong)
            {
                normalizeProp.boolValue = normalize;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            sample.preloadAudioData = preload;
            sample.loadType = load;
            sample.compressionFormat = AudioCompressionFormat.Vorbis;
            sample.quality = quality;
            sample.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = sample;
            importer.forceToMono = mono;
            importer.SaveAndReimport();
            clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
        return clip;
    }

    /// <summary>
    /// Spans of the voice track where the narrator speaks: 20 ms frames above -45 dBFS RMS (the track's noise floor
    /// sits near -73), gaps under 1.2 s bridged so the duck does not pump between phrases, spans under 0.12 s dropped,
    /// then the mute windows cut out (the placed voices duck for themselves there). Read from the WAV file, since the
    /// imported clip is streamed Vorbis and cannot be read back.
    /// </summary>
    internal static List<Vector2> SpeechSpans(string wavPath, Vector2[] muteWindows)
    {
        var result = new List<Vector2>();
        if (!ReadWavMono(wavPath, out var samples, out int rate)) { Debug.LogWarning("[SiteGreybox] Could not read " + wavPath + " for speech spans."); return result; }
        const float frame = 0.02f, threshold = -45f, bridge = 1.2f, shortest = 0.12f;   // 1.2 s: the bed pumped 10-15 dB between phrases at 0.4
        int hop = Mathf.Max(1, Mathf.RoundToInt(rate * frame));
        var raw = new List<Vector2>();
        float start = -1f;
        int frames = samples.Length / hop;
        for (int f = 0; f <= frames; f++)
        {
            bool on = false;
            if (f < frames)
            {
                double sum = 0;
                for (int i = f * hop; i < (f + 1) * hop; i++) sum += samples[i] * samples[i];
                on = 10.0 * System.Math.Log10(sum / hop + 1e-12) > threshold;
            }
            float t = f * frame;
            if (on && start < 0f) start = t;
            else if (!on && start >= 0f) { raw.Add(new Vector2(start, t)); start = -1f; }
        }
        var merged = new List<Vector2>();
        foreach (var s in raw)
        {
            if (merged.Count > 0 && s.x - merged[merged.Count - 1].y < bridge) merged[merged.Count - 1] = new Vector2(merged[merged.Count - 1].x, s.y);
            else merged.Add(s);
        }
        foreach (var s in merged)
        {
            if (s.y - s.x < shortest) continue;
            // Cut the mute windows out of the span.
            var pieces = new List<Vector2> { s };
            foreach (var w in muteWindows)
            {
                var next = new List<Vector2>();
                foreach (var p in pieces)
                {
                    if (w.y <= p.x || w.x >= p.y) { next.Add(p); continue; }
                    if (p.x < w.x) next.Add(new Vector2(p.x, w.x));
                    if (p.y > w.y) next.Add(new Vector2(w.y, p.y));
                }
                pieces = next;
            }
            foreach (var p in pieces) if (p.y - p.x >= shortest) result.Add(p);
        }
        return result;
    }

    /// <summary>A PCM (16, 24 or 32 bit) or 32-bit float WAV file as mono samples.</summary>
    static bool ReadWavMono(string path, out float[] samples, out int rate)
    {
        samples = null; rate = 0;
        if (!File.Exists(path)) return false;
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 44 || System.Text.Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF") return false;
        int format = 0, channels = 0, bits = 0, pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
            int size = System.BitConverter.ToInt32(bytes, pos + 4);
            int body = pos + 8;
            if (id == "fmt ")
            {
                format = System.BitConverter.ToUInt16(bytes, body);
                channels = System.BitConverter.ToUInt16(bytes, body + 2);
                rate = System.BitConverter.ToInt32(bytes, body + 4);
                bits = System.BitConverter.ToUInt16(bytes, body + 14);
                if (format == 0xFFFE && size >= 26) format = System.BitConverter.ToUInt16(bytes, body + 24);
            }
            else if (id == "data" && channels > 0)
            {
                int width = bits / 8;
                int count = Mathf.Min(size, bytes.Length - body) / (width * channels);
                samples = new float[count];
                for (int i = 0; i < count; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < channels; c++)
                    {
                        int at = body + (i * channels + c) * width;
                        float v;
                        if (format == 3 && bits == 32) v = System.BitConverter.ToSingle(bytes, at);
                        else if (bits == 16) v = System.BitConverter.ToInt16(bytes, at) / 32768f;
                        else if (bits == 24) v = ((bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16)) << 8 >> 8) / 8388608f;
                        else if (bits == 32) v = System.BitConverter.ToInt32(bytes, at) / 2147483648f;
                        else return false;
                        sum += v;
                    }
                    samples[i] = sum / channels;
                }
                return true;
            }
            pos = body + size + (size & 1);
        }
        return false;
    }

    static AudioClip Sfx(string name)
    {
        var clip = ImportClip($"{AudioFolder}/Sfx/{name}.wav");
        if (clip == null) Debug.LogWarning("[SiteGreybox] Sound missing: " + name);
        return clip;
    }

    static AudioClip[] Sfx(string prefix, int from, int to)
    {
        var list = new List<AudioClip>();
        for (int i = from; i <= to; i++)
        {
            var clip = Sfx($"{prefix}{i:00}");
            if (clip != null) list.Add(clip);
        }
        return list.ToArray();
    }

    /// <summary>
    /// The film's sound (FilmAudio; audio/staging/manifest.md): the voice track, the inner voices and the woman placed
    /// in space where the track is muted for them, beds, placed loops and one-shots on the cues and SoundCues hooks.
    /// </summary>
    static FilmAudio BuildFilmAudio(GameObject systems, CueTimeline timeline, SoundCues sounds, AudioSource narration, Transform head,
        Transform feet, Transform bedSpot, Seagull seagull, GameObject truck, Transform near)
    {
        var go = new GameObject("FilmAudio");
        go.transform.SetParent(systems.transform, false);
        var audio = go.AddComponent<FilmAudio>();
        var so = new SerializedObject(audio);
        void Ref(string field, Object value) => so.FindProperty(field).objectReferenceValue = value;
        void Clips(string field, AudioClip[] clips)
        {
            var prop = so.FindProperty(field);
            prop.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }
        Ref("settings", settings);
        Ref("timeline", timeline);
        Ref("sounds", sounds);
        Ref("narration", narration);
        Ref("head", head);
        Ref("feet", feet);
        Ref("bedSpot", bedSpot);
        Ref("seagull", seagull);
        Ref("truck", truck);
        Ref("tarp", near.Find("BlueTarp"));
        Ref("plasticSheet", near.Find("PlasticSheet"));
        var room = bedSpot.parent;
        Ref("bedroomWindow", room.Find("WindowSky"));
        // The partner's voice comes from her mouth once the trainee is in the bedroom (user decision 2026-12-23).
        Ref("partnerMouth", room.Find("Bed/PartnerMouth"));

        // Inner voices and the woman: start times in the recording, from the manifest (Whisper word timestamps). The
        // clips are the loudness-matched copies (Tools/match_voices.py: B and the woman at -20 dBFS voiced RMS, A 2 dB
        // under); A's last line was 10 dB under B in the cut and got lost in the mix.
        var lines = new (string file, float start, FilmAudio.Placement where)[]
        {
            ("vo_inner_A_01_cikma", 82.30f, FilmAudio.Placement.RightOfHead),
            ("vo_inner_B_01_bir_sey_olmaz", 86.28f, FilmAudio.Placement.LeftOfHead),
            ("vo_inner_A_02_ama_sistem_yok", 87.27f, FilmAudio.Placement.RightOfHead),
            ("vo_inner_B_02_sisteme_gerek_yok", 88.78f, FilmAudio.Placement.LeftOfHead),
            ("vo_inner_A_03_onceligin_guvenligin", 92.25f, FilmAudio.Placement.RightOfHead),
            ("vo_inner_B_03_isine_karisan_kimse_yok", 93.98f, FilmAudio.Placement.LeftOfHead),
            ("vo_inner_B_04_sen_dikkat_edersin", 95.84f, FilmAudio.Placement.LeftOfHead),
            ("vo_woman_hayatim_uyan", 112.26f, FilmAudio.Placement.LeftOfBed),
        };
        var voices = so.FindProperty("voices");
        voices.arraySize = lines.Length;
        for (int i = 0; i < lines.Length; i++)
        {
            var e = voices.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("clip").objectReferenceValue = ImportClip($"{AudioFolder}/Voice/Matched/{lines[i].file}.wav");
            e.FindPropertyRelative("start").floatValue = lines[i].start;
            // The value, not enumValueIndex: Placement has aliases (Behind, CloseInFront), so its name list is longer
            // than its values and an index of 1 or 2 lands on the wrong placement (B was saved as A, the woman as B).
            e.FindPropertyRelative("where").intValue = (int)lines[i].where;
        }
        // The voice track is muted from the first inner voice to the last (except the narrator's own line between
        // them, 84.20-85.95 s) and under the woman, as the manifest says: nothing is heard twice.
        var windows = new[] { new Vector2(82.30f, 84.20f), new Vector2(85.95f, 97.30f), new Vector2(112.26f, 118.04f) };
        var mute = so.FindProperty("muteWindows");
        mute.arraySize = windows.Length;
        for (int i = 0; i < windows.Length; i++) mute.GetArrayElementAtIndex(i).vector2Value = windows[i];
        // Where the narrator speaks outside those windows: everything but the voices ducks under it (package 8).
        var spans = SpeechSpans(NarrationPath, windows);
        var speech = so.FindProperty("speechSpans");
        speech.arraySize = spans.Count;
        float spoken = 0f;
        for (int i = 0; i < spans.Count; i++) { speech.GetArrayElementAtIndex(i).vector2Value = spans[i]; spoken += spans[i].y - spans[i].x; }
        Debug.Log($"[SiteGreybox] Narration speech spans: {spans.Count}, {spoken:0.0} s of speech outside the voice windows.");

        Ref("rainLight", Sfx("amb_rain_light_loop"));
        Ref("rainHeavy", Sfx("amb_rain_heavy_loop"));
        Ref("windBed", Sfx("amb_wind_bed_loop"));
        Ref("trafficBelow", Sfx("amb_traffic_below_loop"));
        Ref("bedroomRain", Sfx("amb_rain_window_bedroom_loop"));
        Ref("roomTone", Sfx("amb_bedroom_roomtone_loop"));
        Ref("rainOnPlank", Sfx("sfx_rain_on_plank_loop"));
        Ref("tarpFlap", Sfx("sfx_tarp_flap_loop"));
        Ref("plasticFlap", Sfx("sfx_plastic_sheet_flap_loop"));
        Ref("thunderDistant", Sfx("thunder_distant_01"));
        Ref("thunderClose", Sfx("thunder_close_crack"));
        Ref("gustAtNape", Sfx("sfx_gust_nape_stereo"));
        Clips("gusts", Sfx("sfx_wind_gust_", 1, 4));
        Ref("fallRush", Sfx("sfx_fall_rush_v2_a"));
        Ref("musicDrone", ImportClip($"{AudioFolder}/Music/music_drone_loop.wav"));   // our own synthesis (Tools/make_drone.py)   // package 6: 1.2 s of air past the ears, from `kick`
        Ref("heartbeat", Sfx("sfx_heartbeat_single"));
        Clips("bootSqueaks", new[] { Sfx("sfx_boot_skid_v2_b") });   // package 6: the squeak that carries `slippery`
        Ref("gritRoll", Sfx("sfx_grit_roll_edge"));
        Clips("gritHits", Sfx("sfx_grit_hit_street_", 1, 3));
        Clips("carPasses", Sfx("sfx_car_pass_wet_", 1, 3));
        Ref("truckPass", Sfx("sfx_truck_pass_spray"));
        Ref("carHorn", Sfx("sfx_car_horn_01"));
        Ref("gullCall", Sfx("sfx_seagull_call_01"));
        Ref("gullFlyOff", Sfx("sfx_seagull_call_02"));
        Ref("gullWings", Sfx("sfx_seagull_takeoff_wings"));
        // sfx_slippers_walk_away and sfx_door_left_ajar are no longer played: the partner stays seated (2026-12-23).
        Clips("plankStress", Sfx("sfx_plank_stress_", 1, 8));
        Clips("plankCreaks", Sfx("sfx_plank_creak_", 6, 8));
        so.ApplyModifiedPropertiesWithoutUndo();
        return audio;
    }

    /// <summary>Rain streaks: unlit, transparent, a little blue-grey. Saved as an asset so the build includes the shader.</summary>
    static Material RainMaterial()
    {
        Directory.CreateDirectory(EffectsFolder);
        string path = EffectsFolder + "/Rain.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        material.SetColor("_BaseColor", new Color(0.85f, 0.9f, 0.95f, 0.55f));
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>The scripted truck (DESIGN 13.3: the largest moving thing in the scene), along the street under the plank.</summary>
    static ScriptedMover BuildTruck(float h, float gap)
    {
        var root = new GameObject("ScriptedTruck").transform;
        var cab = Mat("TruckCab", new Color(0.75f, 0.75f, 0.72f), 0.35f);
        var box = Mat("TruckBox", new Color(0.18f, 0.32f, 0.55f), 0.2f);
        var tyre = Mat("Tyre", new Color(0.06f, 0.06f, 0.06f), 0.1f);
        var glass = Mat("CabGlass", new Color(0.12f, 0.15f, 0.18f), 0.8f);
        // Local +z is the direction of travel.
        Box("Chassis", root, new Vector3(0f, 0.75f, 0f), new Vector3(2.3f, 0.35f, 8f), tyre, world: false);
        Box("Cab", root, new Vector3(0f, 1.75f, 2.9f), new Vector3(2.3f, 1.9f, 2f), cab, world: false);
        Box("Windscreen", root, new Vector3(0f, 2.15f, 3.91f), new Vector3(2.1f, 0.8f, 0.04f), glass, world: false);
        Box("CargoBox", root, new Vector3(0f, 2.2f, -1.1f), new Vector3(2.4f, 2.6f, 5.6f), box, world: false);
        foreach (float z in new[] { 2.9f, -0.6f, -2.8f })
            foreach (float x in new[] { -1.05f, 1.05f })
                Box("Wheel", root, new Vector3(x, 0.5f, z), new Vector3(0.35f, 1f, 1f), tyre, world: false);
        if (VehicleKit.Available)
        {
            // The Blender box truck replaces the boxes; the boxes above are removed again so names stay one set.
            for (int c = root.childCount - 1; c >= 0; c--) Object.DestroyImmediate(root.GetChild(c).gameObject);
            MovingVehicle(root, "BoxTruck_white_blue");
        }
        var mover = root.gameObject.AddComponent<ScriptedMover>();
        // The plank cars' way (PlankRoute), from 100 m west on the main road, in the cars' lane: right into the left side
        // street, left under the plank, right into the right side street, and gone left behind the flats into the first
        // cross street. It used to drive straight along the plank street, through both rows of flats (user feedback
        // 2026-12-10). FilmDirector starts it LeadTime early, so it is under the plank at the same moment.
        float y = -h;
        var path = LaneRoute(y, new[]
        {
            new Vector2(TruckStartX, MainRoadZ), new Vector2(PlankStreetLeft, MainRoadZ), new Vector2(PlankStreetLeft, gap / 2f),
            new Vector2(PlankStreetRight, gap / 2f), new Vector2(PlankStreetRight, CrossStreets[0]),
            new Vector2(PlankStreetRight + 14f, CrossStreets[0]),
        // In the cars' lane, not the outer one: from the outer lane it turned into the side street beside the cars
        // turning from the inner lane, and the two blocked each other for good (review 2026-12-13).
        }, new[] { MainRoadCarLane, 0f, 0f, 0f, SideStreetLane });
        mover.Path = path;
        float along = 0f, mark = 0f;
        for (int i = 1; i < path.Length; i++)
        {
            float step = Vector3.Distance(path[i - 1], path[i]);
            if (path[i - 1].x < 0f && path[i].x >= 0f)
            {
                mark = along + step * (-path[i - 1].x) / (path[i].x - path[i - 1].x);
                break;
            }
            along += step;
        }
        mover.MarkDistance = mark;
        mover.From = path[0];
        mover.To = path[path.Length - 1];
        mover.Speed = 9f;
        mover.InTraffic = true;
        EditorUtility.SetDirty(mover);
        root.position = mover.From;
        root.gameObject.SetActive(false);
        return mover;
    }

    /// <summary>The pedestrian with the red umbrella who crosses directly under the plank (DESIGN 13.3).</summary>
    /// <summary>
    /// Pedestrians who walk up and down the sidewalks of the two side streets next to the plank, for the whole
    /// session (SidewalkWalker, not on the film timeline). Lanes: the inner sidewalks beside the trainee's row and the
    /// construction frames, and the curb side of the outer (shop) sidewalks, clear of the people standing at the shops.
    /// </summary>
    static void BuildSidewalkWalkers(float h)
    {
        if (!PeopleKit.Available) return;
        var parent = new GameObject("SidewalkWalkers").transform;
        float y = -h + 0.15f;   // top of the side-street sidewalks
        // The sidewalks are 2.5 m wide (inner x = 4 to 6.5, outer 13.5 to 16, shop faces at 16); the parked cars stand
        // on the road (SiteDetails.ParkedCars). The walkers keep to the curb half of the sidewalks, clear of the people
        // standing within 0.45 m of the shop faces on both sides.
        float inner = RowHalf + 1.6f;   // clear of the people standing at the middle row's shop faces (x = 4)
        float outer = SideStreetOuter - 1.25f;
        // name, lane x, z from, z to, speed, phase along the round trip (m)
        var lanes = new (string model, float x, float z0, float z1, float speed, float offset)[]
        {
            ("PedA", outer, -26f, 9f, 1.3f, 10f),
            ("PedB", -outer, 9f, -26f, 1.1f, 25f),
            // Inner lanes turn at the corner of the plank street (its mouth is open from z = 1.5), right below the
            // trainee's building, instead of walking across the street mouth above the asphalt.
            ("PedC", -inner, -24f, 1.2f, 1.4f, 40f),
            ("PedD", inner, 1.2f, -24f, 1.2f, 5f),
        };
        foreach (var lane in lanes)
        {
            var root = new GameObject("Walker_" + lane.model).transform;
            root.SetParent(parent, false);
            PersonPart("Body", root, lane.model + "_Body", Vector3.zero);
            var left = PersonPart("LegL", root, lane.model + "_LegL", PeopleKit.Hip(lane.model + "_LegL")).transform;
            var right = PersonPart("LegR", root, lane.model + "_LegR", PeopleKit.Hip(lane.model + "_LegR")).transform;
            root.gameObject.AddComponent<TrafficYield>();
            var walker = root.gameObject.AddComponent<SidewalkWalker>();
            walker.Configure(new Vector3(lane.x, y, lane.z0), new Vector3(lane.x, y, lane.z1), lane.speed, lane.offset, left, right);
            walker.Place(0f);
        }
    }

    static ScriptedMover BuildPedestrian(float h, float gap)
    {
        var root = new GameObject("ScriptedPedestrian").transform;
        var coat = Mat("PedestrianCoat", new Color(0.2f, 0.2f, 0.24f), 0.2f);
        var trousers = Mat("PedestrianTrousers", new Color(0.12f, 0.12f, 0.14f), 0.15f);
        var skin = Mat("PedestrianSkin", new Color(0.78f, 0.62f, 0.5f), 0.2f);
        var umbrella = Mat("Umbrella", new Color(0.7f, 0.08f, 0.08f), 0.5f);
        Box("Legs", root, new Vector3(0f, 0.42f, 0f), new Vector3(0.3f, 0.84f, 0.2f), trousers, world: false);
        Box("Coat", root, new Vector3(0f, 1.12f, 0f), new Vector3(0.44f, 0.64f, 0.28f), coat, world: false);
        Shape(PrimitiveType.Sphere, "Head", root, new Vector3(0f, 1.6f, 0f), new Vector3(0.21f, 0.25f, 0.23f), skin, world: false);
        Box("UmbrellaStick", root, new Vector3(0.12f, 1.55f, 0.1f), new Vector3(0.02f, 0.75f, 0.02f), trousers, world: false);
        Shape(PrimitiveType.Sphere, "UmbrellaCanopy", root, new Vector3(0.12f, 1.95f, 0.1f), new Vector3(1.05f, 0.32f, 1.05f), umbrella, world: false);
        Transform legLeft = null, legRight = null;
        if (PeopleKit.Available)
        {
            // Blender walker: the boxes above go, a body and two legs that swing from the hip take their place.
            for (int c = root.childCount - 1; c >= 0; c--) Object.DestroyImmediate(root.GetChild(c).gameObject);
            PersonPart("Body", root, "Walker_Body", Vector3.zero);
            // Hip joints of the MPFB walker come from People/People.json, written by people_mpfb.py.
            legLeft = PersonPart("LegL", root, "Walker_LegL", PeopleKit.Hip("Walker_LegL")).transform;
            legRight = PersonPart("LegR", root, "Walker_LegR", PeopleKit.Hip("Walker_LegR")).transform;
        }
        root.gameObject.AddComponent<TrafficYield>();   // the street traffic stops for this pedestrian
        var mover = root.gameObject.AddComponent<ScriptedMover>();
        // Diagonally across the street, passing under the plank at x = 0. Within 4 m of the plank's line: further out
        // (it was 7 m) the tail of a vehicle turning at the street's ends swept over the pedestrian (review 2026-12-13).
        mover.From = new Vector3(-4f, -h + 0.05f, 0.9f);
        mover.To = new Vector3(4f, -h + 0.05f, gap - 0.9f);
        mover.Speed = 1.3f;
        var so = new SerializedObject(mover);
        so.FindProperty("bob").floatValue = 0.03f;
        so.FindProperty("legLeft").objectReferenceValue = legLeft;
        so.FindProperty("legRight").objectReferenceValue = legRight;
        so.ApplyModifiedPropertiesWithoutUndo();
        root.position = mover.From;
        root.gameObject.SetActive(false);
        return mover;
    }

    // Bedroom layout (metres, from BedroomOrigin): room 4.2 x 4.6 x 2.7; bed against the back wall (-z); the trainee
    // lies on the right half's pillow, looking towards the foot (+z); window on the right wall (+x); door to the hallway
    // on the front wall (+z, left). Furniture, door, window frame and curtains are the Blender bedroom kit
    // (BedroomKit); the walls, floor, ceiling and hallway are built here around the kit's sizes.
    const float BedroomWidth = 4.2f, BedroomDepth = 4.6f, BedroomHeight = 2.7f;
    const float BedMattressTop = 0.55f;                  // Bed_Double: mattress top
    const float BedHeadboardZ = -1.058f;                 // Bed_Double: headboard back, bed local (foot +z at 1.161)
    static readonly Vector3 TraineePillow = new Vector3(0.40f, 0.682f, -0.73f);  // Bed_Double local: top of the pillow
    // Window opening 1.60 x 1.30 (WindowFrame fits it: marble sill top at the opening's bottom, 0.14 into the room).
    const float WindowWall = 0.1f;
    const float WindowWidth = 1.6f, WindowHeight = 1.3f, WindowSill = 0.9f;
    static readonly Vector3 WindowCentre = new Vector3(BedroomWidth / 2f, WindowSill + WindowHeight / 2f, 0.25f);
    // Curtains: two panels on a rod 0.07 in front of the wall, a 20 cm gap between them. The panels' fabric is 1.86 m
    // long; with the rod as high as the ceiling allows they would still hang onto the sill, so they are shortened to
    // end 1 cm above it.
    const float CurtainX = BedroomWidth / 2f - 0.07f;
    const float CurtainGapZ = 0.25f, CurtainGap = 0.2f; // the gap the morning light comes through (DESIGN 14: nightmare)
    const float CurtainRodY = 2.58f;
    const float CurtainFabric = 1.858f;                  // CurtainPanel_*: from the pivot down to the hem
    // Door opening 0.90 x 2.05 in the front wall (DoorFrame fits it); the leaf opens into the room.
    const float FrontWall = 0.1f;
    const float DoorLeftX = -1.45f, DoorRightX = -0.55f, DoorHeight = 2.05f;
    const float DoorAjar = 30f;                         // degrees: the door stands ajar to the lit hallway (DESIGN 14: wake)
    // Warm light coming in through the curtain gap: from the window, inwards, down and a little towards the bed.
    static readonly Vector3 SunDirection = new Vector3(-1f, -0.6f, -0.45f).normalized;

    /// <summary>
    /// The bedroom (DESIGN 6.4, 12.7, 14): warm morning light through a gap in the curtains, rain on the window, a double
    /// bed with the duvet over both of them, the partner sitting up on her half (user decision 2026-12-23: she is seen
    /// and stays seated; her slippers on the floor by her side), the door to a lit hallway ajar. Static and baked. Anchors for the bedside clock and the chair with the work
    /// clothes. Returns the trainee's spot: on the mattress top under the eye, which is just above the pillow, facing the
    /// foot of the bed.
    /// </summary>
    static Transform BuildBedroom()
    {
        var root = new GameObject("Bedroom").transform;
        root.position = BedroomOrigin;
        var wall = Mat("BedroomWall", new Color(0.86f, 0.8f, 0.7f));
        var floor = Mat("BedroomFloor", new Color(0.5f, 0.36f, 0.24f), 0.3f);
        // A grey overcast morning outside (the same rain as the dream, now harmless), a little darker than the rain
        // streaks so they read against it. The warm light is the sun's beam through the gap, not the sky.
        var sky = Mat("WindowSky", new Color(0.3f, 0.31f, 0.33f));
        Emissive(sky, new Color(0.2f, 0.21f, 0.23f));
        var hallWall = Mat("HallwayWall", new Color(0.88f, 0.8f, 0.66f));
        BedroomKit.Begin();

        const float w = BedroomWidth, d = BedroomDepth, height = BedroomHeight;
        Vector3 o = BedroomOrigin;
        // Floor, ceiling and walls run on into each other's thickness (closed corners), so no lightmap texel at an
        // edge sees past the room: the corners showed bright lines where the boxes only touched. The floor and the
        // ceiling stop at the front wall's outer face, where the hallway's begin.
        float x0 = -w / 2f - 0.1f, x1 = w / 2f + WindowWall, z0 = -d / 2f - 0.1f, z1 = d / 2f + FrontWall;
        Box("Floor", root, o + new Vector3((x0 + x1) / 2f, -0.05f, (z0 + z1) / 2f), new Vector3(x1 - x0, 0.1f, z1 - z0), floor);
        Box("Ceiling", root, o + new Vector3((x0 + x1) / 2f, height + 0.05f, (z0 + z1) / 2f), new Vector3(x1 - x0, 0.1f, z1 - z0), wall);
        // The walls also run 0.1 into the floor and the ceiling, so their top and bottom edges hide inside them.
        Box("WallBack", root, o + new Vector3((x0 + x1) / 2f, height / 2f, -d / 2f - 0.05f), new Vector3(x1 - x0, height + 0.2f, 0.1f), wall);
        Box("WallLeft", root, o + new Vector3(-w / 2f - 0.05f, height / 2f, (z0 + z1) / 2f), new Vector3(0.1f, height + 0.2f, z1 - z0), wall);
        // Right wall with the window opening, thick enough for the window frame. One mesh with a hole, not four boxes:
        // the boxes' meeting edges showed as bright seams in the lightmap.
        {
            float zLo = WindowCentre.z - WindowWidth / 2f, zHi = WindowCentre.z + WindowWidth / 2f;
            float yLo = WindowSill, yHi = WindowSill + WindowHeight;
            var wallRight = new GameObject("WallRight");
            wallRight.transform.SetParent(root, false);
            wallRight.transform.position = o;
            wallRight.AddComponent<MeshFilter>().sharedMesh = WallWithOpening(w / 2f, w / 2f + WindowWall, -d / 2f - 0.08f, d / 2f + FrontWall, -0.1f, height + 0.1f, zLo, zHi, yLo, yHi);
            wallRight.AddComponent<MeshRenderer>().sharedMaterial = wall;
            ConfigureStatic(wallRight, wallRight.name, root);
        }
        // Front wall with the door opening to the hallway. Its ends run into the side walls: where they only touched, the
        // corner beside the chair showed as a bright vertical line in the lightmap (2026-12-24).
        const float inWall = 0.08f;
        float frontZ = d / 2f + FrontWall / 2f;
        Box("WallFrontLeft", root, o + new Vector3((-w / 2f - inWall + DoorLeftX) / 2f, height / 2f, frontZ), new Vector3(DoorLeftX + w / 2f + inWall, height + 0.2f, FrontWall), wall);
        Box("WallFrontRight", root, o + new Vector3((w / 2f + inWall + DoorRightX) / 2f, height / 2f, frontZ), new Vector3(w / 2f + inWall - DoorRightX, height + 0.2f, FrontWall), wall);
        Box("WallFrontLintel", root, o + new Vector3((DoorLeftX + DoorRightX) / 2f, (height + 0.1f + DoorHeight) / 2f, frontZ), new Vector3(DoorRightX - DoorLeftX, height + 0.1f - DoorHeight, FrontWall), wall);
        // Door frame in the opening, turned so its +z (the side the leaf swings to) faces into the room; the leaf hangs
        // on the left jamb and stands ajar into the room.
        var doorFrame = KitPiece("DoorFrame", root, o + new Vector3((DoorLeftX + DoorRightX) / 2f, 0f, frontZ), Quaternion.Euler(0f, 180f, 0f));
        var door = KitPiece("Door_Interior", root, doorFrame.transform.TransformPoint(new Vector3(0.425f, 0.008f, 0f)),
            doorFrame.transform.rotation * Quaternion.Euler(0f, DoorAjar, 0f));
        door.name = "Door";

        // The hallway behind the door: small, warm, lit by its own baked lamp (the partner switched it on).
        const float hallDepth = 1.4f, hallLeft = -w / 2f, hallRight = 0.2f;
        float hallZ = d / 2f + FrontWall + hallDepth / 2f;
        float hallX = (hallLeft + hallRight) / 2f, hallW = hallRight - hallLeft;
        Box("HallFloor", root, o + new Vector3(hallX, -0.05f, hallZ), new Vector3(hallW, 0.1f, hallDepth), floor);
        Box("HallCeiling", root, o + new Vector3(hallX, height + 0.05f, hallZ), new Vector3(hallW, 0.1f, hallDepth), hallWall);
        Box("HallBackWall", root, o + new Vector3(hallX, height / 2f, hallZ + hallDepth / 2f + 0.05f), new Vector3(hallW, height, 0.1f), hallWall);
        Box("HallLeftWall", root, o + new Vector3(hallLeft - 0.05f, height / 2f, hallZ), new Vector3(0.1f, height, hallDepth), hallWall);
        Box("HallRightWall", root, o + new Vector3(hallRight + 0.05f, height / 2f, hallZ), new Vector3(0.1f, height, hallDepth), hallWall);

        // Window on the right wall: the frame from the kit sits in the wall's thickness, its room side (+z) facing in;
        // the overcast sky and the falling rain are outside (BedroomEffects), the drops are on the glass.
        Vector3 sill = o + new Vector3(w / 2f, WindowSill, WindowCentre.z);
        KitPiece("WindowFrame", root, sill, Quaternion.Euler(0f, -90f, 0f));
        // The overcast morning sky, well outside. It casts no shadow, so the sun's light passes it.
        var skyPanel = Box("WindowSky", root, o + WindowCentre + new Vector3(WindowWall + 0.5f, 0f, 0f), new Vector3(0.02f, WindowHeight + 2f, WindowWidth + 3f), sky);
        skyPanel.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Curtains: the rod, and two panels (seen from the room, left +z, right -z) with the gap at the window's
        // centre. Panel x runs along the wall (+z); their inner edges stand CurtainGap apart. An indoor draft only.
        var towardsRoom = Quaternion.Euler(0f, -90f, 0f);
        // Neither the rod nor the panels cast shadows: the blackout plates below stop the sun, and the fabric's
        // shadows of the bounce light left a dark smudge on the ceiling above the window.
        foreach (var r in KitPiece("CurtainRod", root, o + new Vector3(CurtainX, CurtainRodY, CurtainGapZ), towardsRoom).GetComponentsInChildren<MeshRenderer>())
            r.shadowCastingMode = ShadowCastingMode.Off;
        float hemAbove = CurtainRodY - (WindowSill + 0.01f);
        foreach (var (model, name, innerEdge, side) in new[] { ("CurtainPanel_Left", "CurtainLeft", -0.536f, 1f), ("CurtainPanel_Right", "CurtainRight", 0.438f, -1f) })
        {
            // innerEdge: the panel's local x at the gap side; side: +1 for the panel on the +z side of the gap.
            float z = CurtainGapZ + side * CurtainGap / 2f - innerEdge;
            var panel = KitPiece(model, root, o + new Vector3(CurtainX, CurtainRodY, z), towardsRoom);
            panel.name = name;
            panel.transform.localScale = new Vector3(1f, Mathf.Min(1f, hemAbove / CurtainFabric), 1f);
            var renderer = panel.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = BedroomKit.DraftMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Lit by the light probes: a lightmap on the deep folds came out blotchy.
            renderer.receiveGI = ReceiveGI.LightProbes;
        }
        // Thick curtains: in the bake the sun gets in only through the gap. Two shadow-only plates behind the panels
        // close the window except at the gap (the panels themselves cast no shadows).
        foreach (var (name, zA, zB) in new[] { ("CurtainBlackoutBack", WindowCentre.z - WindowWidth / 2f, CurtainGapZ - CurtainGap / 2f),
                                                ("CurtainBlackoutFront", CurtainGapZ + CurtainGap / 2f, WindowCentre.z + WindowWidth / 2f) })
        {
            var plate = Box(name, root, o + new Vector3(w / 2f - 0.005f, WindowCentre.y, (zA + zB) / 2f), new Vector3(0.005f, WindowHeight, zB - zA), wall);
            plate.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        // Bed: headboard against the back wall, foot towards the door; the trainee's half is +x. With the partner, the
        // kit's Bed_Double_Partner (the same frame, mattress and pillows; the duvet over her legs, no thrown-back corner).
        bool partner = PartnerKit.Available;
        float bedZ = -d / 2f - BedHeadboardZ + 0.01f;
        var bed = KitPiece(partner ? PartnerKit.Bed : "Bed_Double", root, o + new Vector3(0f, 0f, bedZ), Quaternion.identity);
        bed.name = "Bed";
        if (partner)
        {
            // She sits up on her half (-x), modelled in the bed's own frame: local position 0, rotation 0. Static and
            // contributing to the bake (her shadow on the duvet and the headboard), lit by the light probes: a lightmap
            // on a figure's many small UV charts comes out blotchy (the curtains' lesson).
            PartnerKit.Begin();
            var figure = new GameObject("Partner");
            figure.transform.SetParent(bed.transform, false);
            figure.AddComponent<MeshFilter>().sharedMesh = PartnerKit.Mesh();
            var figureRenderer = figure.AddComponent<MeshRenderer>();
            figureRenderer.sharedMaterial = PartnerKit.Material();
            ConfigureStatic(figure, figure.name, bed.transform);
            if (!PartnerKit.Lightmapped) figureRenderer.receiveGI = ReceiveGI.LightProbes;
            // Her mouth: where her voice plays from in the bedroom (FilmAudio, Placement.LeftOfBed).
            var mouth = new GameObject("PartnerMouth").transform;
            mouth.SetParent(bed.transform, false);
            mouth.localPosition = PartnerKit.Mouth();
        }
        float nightstandZ = -d / 2f + 0.2f + 0.01f;
        KitPiece("Nightstand", root, o + new Vector3(1.15f, 0f, nightstandZ), Quaternion.identity).name = "NightstandRight";
        KitPiece("Nightstand", root, o + new Vector3(-1.15f, 0f, nightstandZ), Quaternion.identity).name = "NightstandLeft";
        // Wardrobe against the left wall, doors facing into the room, clear of the door's swing.
        KitPiece("Wardrobe_2Door", root, o + new Vector3(-w / 2f + 0.305f + 0.01f, 0f, 0.9f), Quaternion.Euler(0f, 90f, 0f)).name = "Wardrobe";
        // Rug on the free floor between the foot of the bed and the door, clear of the bed's legs, the door's swing
        // and the path the hallway light takes from the door gap.
        KitPiece("Rug", root, o + new Vector3(0.25f, 0f, 0.95f), Quaternion.identity).GetComponent<Renderer>().sharedMaterial = BedroomKit.RugMaterial();
        // A picture on the front wall, right of the door, in view from the bed; its centre at 1.5 m.
        KitPiece("FramedPicture", root, o + new Vector3(1.0f, 1.5f, d / 2f), Quaternion.Euler(0f, 180f, 0f));
        // The ceiling lamp in the middle of the room, off: no light source.
        KitPiece("CeilingLamp", root, o + new Vector3(0f, height, 0f), Quaternion.identity);
        // Her slippers on the floor by her side of the bed, level with her hips, toes turned out from the bed (she has
        // not got up yet). Below the mattress edge, so the bed hides them from the trainee's eye on the other half.
        if (partner)
            KitPiece("Slippers_Pair", root, o + new Vector3(-1.12f, 0f, bedZ - 0.15f), Quaternion.Euler(0f, -70f, 0f)).name = "Slippers";

        var lamp = new GameObject("MorningLight").AddComponent<Light>();
        lamp.transform.SetParent(root, true);
        // A soft fill for the daylight in the room, without shadows: next to the window its shadows of the curtain
        // folds came out as dark blotches on the wall.
        lamp.transform.position = o + new Vector3(0.6f, 1.7f, 0.5f);   // low enough to leave no hot spot on the ceiling
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, 0.82f, 0.62f);
        lamp.intensity = 0.55f;
        lamp.range = 7f;
        lamp.lightmapBakeType = LightmapBakeType.Baked;
        lamp.shadows = LightShadows.None;

        // The warm beam through the curtain gap: a baked spot outside the window, far enough behind the curtains that
        // the gap cuts a narrow warm stripe across the bed and the floor in the lightmap.
        var sun = new GameObject("CurtainGapSun").AddComponent<Light>();
        sun.transform.SetParent(root, true);
        Vector3 gapCentre = o + new Vector3(CurtainX, 1.6f, CurtainGapZ);
        sun.transform.SetPositionAndRotation(gapCentre - SunDirection * 1.6f, Quaternion.LookRotation(SunDirection));
        sun.type = LightType.Spot;
        sun.spotAngle = 45f;
        sun.color = new Color(1f, 0.78f, 0.5f);
        sun.intensity = 12f;
        sun.range = 8f;
        sun.lightmapBakeType = LightmapBakeType.Baked;
        sun.shadows = LightShadows.Soft;
        sun.shadowRadius = 0.02f;

        var hallLamp = new GameObject("HallwayLight").AddComponent<Light>();
        hallLamp.transform.SetParent(root, true);
        hallLamp.transform.position = o + new Vector3(-1.0f, 2.35f, hallZ + 0.2f);
        hallLamp.type = LightType.Point;
        hallLamp.color = new Color(1f, 0.72f, 0.42f);
        hallLamp.intensity = 2.6f;
        hallLamp.range = 4.5f;
        hallLamp.lightmapBakeType = LightmapBakeType.Baked;
        hallLamp.shadows = LightShadows.Soft;

        var probes = new GameObject("BedroomProbes").AddComponent<LightProbeGroup>();
        probes.transform.SetParent(root, true);
        var positions = new List<Vector3>();
        foreach (float x in new[] { -1.6f, 0f, 1.6f })
            foreach (float y in new[] { 0.3f, 1.3f, 2.3f })
                foreach (float z in new[] { -1.8f, 0f, 1.8f })
                    positions.Add(o + new Vector3(x, y, z));
        // Around the trainee sitting against the headboard: the torso and the shoulders were behind the last row of probes
        // and took the blue daylight of the site's (2026-12-24).
        foreach (var local in new[] { new Vector3(0.4f, 0.85f, -0.92f), new Vector3(0.4f, 1.6f, -0.98f), new Vector3(0.85f, 1.1f, -0.95f),
                                      new Vector3(-0.85f, 1.1f, -0.95f), new Vector3(0.4f, 0.95f, -0.3f), new Vector3(0.8f, 0.8f, -0.6f) })
            positions.Add(o + new Vector3(0f, 0f, bedZ) + local);
        // Around the partner (lit by these probes): over her lap, at her head, beside her, between her and the trainee.
        // All in the open air, none inside the bed or her.
        Vector3 bedAt = o + new Vector3(0f, 0f, bedZ);
        foreach (var local in new[] { new Vector3(-0.4f, 0.95f, 0.05f), new Vector3(-0.4f, 1.6f, -0.35f), new Vector3(-0.95f, 1.1f, -0.4f),
                                      new Vector3(-0.05f, 1.15f, -0.25f), new Vector3(-0.45f, 1.25f, 0.35f) })
            positions.Add(bedAt + local);
        probes.probePositions = positions.ToArray();

        // Placement anchors for props from Blender (DESIGN 14: wake). Empty transforms; +z faces the trainee.
        // The trainee's head at the sitting-up spot (DESIGN 6.4, 12.7): on the right half, back against the pillow,
        // about 0.42 m in front of the headboard, the mattress top bedHeadAboveMattress (0.75 m) below.
        Vector3 pillow = bed.transform.TransformPoint(TraineePillow);
        Vector3 head = new Vector3(pillow.x, BedroomOrigin.y + BedMattressTop + settings.bedHeadAboveMattress, pillow.z + 0.15f);
        // Clock: on the right nightstand, at the trainee's right hand, showing 07:47 (the same as the dream's watch).
        var clockAnchor = Anchor("BedsideClockAnchor", root, o + new Vector3(1.12f, 0.54f, nightstandZ - 0.02f), head);
        if (ScenePropKit.Available) BedsideClock(clockAnchor);
        else BedsideClockPlaceholder(clockAnchor);
        // Chair with the work clothes and the helmet: origin on the floor at the seat centre, front towards the bed.
        var chairAnchor = Anchor("WorkClothesChairAnchor", root, o + new Vector3(1.45f, 0f, 1.6f), head);
        if (ScenePropKit.Available) AnchoredProp("BedroomChair_WithClothes", chairAnchor);

        // The trainee on the right half, sitting up, facing the foot of the bed: the spot is on the mattress top under
        // the head (the director puts the head bedHeadAboveMattress above it).
        var spot = new GameObject("BedSpot").transform;
        spot.SetParent(root, true);
        spot.SetPositionAndRotation(new Vector3(head.x, o.y + BedMattressTop, head.z), Quaternion.identity);
        return spot;
    }

    /// <summary>A static, baked piece of the bedroom kit at a world pose under the room.</summary>
    /// <summary>Centre of the pallet stack's footprint on the slab (world x, z): right of the start spot.</summary>
    internal static readonly Vector2 HarnessStackCentre = new Vector2(0.77f, -0.72f);   // 8 cm nearer in x and z (audit 2026-12-09: reach)

    /// <summary>
    /// The harness on its pallet stack (DESIGN 5: beside the start spot at hip height, right-hand side; package 8).
    /// The stack (1.2 m long, 0.8 m deep, top at 0.864 m) is turned so its long +z side faces the trainee: that face
    /// is 0.37 m right of the start spot's line, clear of the walk to the plank (x = 0, 0.4 m wide), and the stack
    /// ends 0.12 m before the slab edge. The harness lies loose on top, its straps hanging over the face towards the
    /// trainee, about 0.8 m from the head: in reach without bending. Static stack; the harness moves (HarnessGrab, W3).
    /// Harness v3 (2026-12-17): the heap (Harness_Resting, named "Harness") lies on the stack as before; the held,
    /// skinned harness (Harness_Held, "HarnessHeld") waits beside it under `near`, its renderer off until it is taken.
    /// </summary>
    static Transform BuildHarness(Transform near, out Transform held)
    {
        held = null;
        if (!HarnessKit.Available) { Debug.LogWarning("[SiteGreybox] Harness kit missing in " + HarnessKit.Folder); return null; }
        HarnessKit.Begin();
        var stack = HarnessKit.Instantiate("PalletStack", near);
        stack.transform.position = new Vector3(HarnessStackCentre.x, 0f, HarnessStackCentre.y);
        stack.transform.rotation = Quaternion.Euler(0f, -90f, 0f) * stack.transform.rotation;
        foreach (var r in stack.GetComponentsInChildren<MeshRenderer>(true)) ConfigureStatic(r.gameObject, r.name, near);
        var harness = HarnessKit.Instantiate(HarnessKit.Resting, stack.transform);
        harness.name = "Harness";
        harness.transform.localPosition = HarnessKit.HarnessOnStack;
        foreach (var t in harness.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);

        var heldModel = HarnessKit.InstantiateHeld(near);
        heldModel.name = "HarnessHeld";
        heldModel.transform.SetPositionAndRotation(harness.transform.position + Vector3.up * 0.9f, stack.transform.rotation);
        foreach (var t in heldModel.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        foreach (var skinned in heldModel.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            // The straps swing up to about 0.3 m off the bind pose: a box that size round it, so it is never culled.
            var b = skinned.localBounds;
            b.Expand(0.6f);
            skinned.localBounds = b;
            skinned.updateWhenOffscreen = false;
            skinned.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            skinned.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            skinned.enabled = false;
        }
        held = heldModel.transform;
        return harness.transform;
    }

    /// <summary>
    /// Taking the harness (slice 3, W3; HarnessGrab): on its own object beside the harness model, which it moves and
    /// hides. The pinch is read from the tracked hands; the hand frames come from the guided actions (BuildGuidedActions
    /// wires that); the slab top and the gap from the start spot; the plank top from the plank. Null without the kit.
    /// </summary>
    static HarnessGrab BuildHarnessGrab(Transform harnessModel, Transform heldModel, GameObject systems, Transform rig, CueTimeline timeline,
        Transform startSpot, PlankMotion plankMotion)
    {
        if (harnessModel == null) return null;
        var go = new GameObject("HarnessGrab");
        go.transform.SetParent(systems.transform, false);
        var grab = go.AddComponent<HarnessGrab>();
        SetRef(grab, "settings", settings);
        SetRef(grab, "timeline", timeline);
        SetRef(grab, "harness", harnessModel);
        SetRef(grab, "heldModel", heldModel);
        SetRef(grab, "rightHand", FindChild(rig, "OVRHandRight").GetComponent<OVRHand>());
        SetRef(grab, "leftHand", FindChild(rig, "OVRHandLeft").GetComponent<OVRHand>());
        SetRef(grab, "startSpot", startSpot);
        SetRef(grab, "plank", plankMotion);
        return grab;
    }

    static GameObject KitPiece(string model, Transform root, Vector3 position, Quaternion rotation)
    {
        var piece = BedroomKit.Instantiate(model, root);
        piece.transform.SetPositionAndRotation(position, rotation);
        foreach (var r in piece.GetComponentsInChildren<MeshRenderer>(true)) ConfigureStatic(r.gameObject, r.name, root);
        return piece;
    }

    /// <summary>
    /// A wall slab across x (inner face at xIn facing -x, outer at xOut) over z0..z1 and y0..y1 with a rectangular
    /// opening hz0..hz1, hy0..hy1. Each face is one grid with shared vertices, so it unwraps to one lightmap chart and
    /// shows no seams. UVs in metres, like the boxes.
    /// </summary>
    static Mesh WallWithOpening(float xIn, float xOut, float z0, float z1, float y0, float y1, float hz0, float hz1, float hy0, float hy1)
    {
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        float[] zs = { z0, hz0, hz1, z1 }, ys = { y0, hy0, hy1, y1 };
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 normal, System.Func<Vector3, Vector2> map)
        {
            int i = v.Count;
            foreach (var p in new[] { a, b, c, e }) { v.Add(p); n.Add(normal); uv.Add(map(p)); }
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;
            tris.AddRange(flip ? new[] { i, i + 2, i + 1, i, i + 3, i + 2 } : new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        foreach (var (x, normal) in new[] { (xIn, Vector3.left), (xOut, Vector3.right) })
        {
            // A 4 x 4 vertex grid; every cell but the middle one (the opening).
            int start = v.Count;
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                {
                    v.Add(new Vector3(x, ys[j], zs[i]));
                    n.Add(normal);
                    uv.Add(new Vector2(zs[i], ys[j]));
                }
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    if (i == 1 && j == 1) continue;
                    int a = start + j * 4 + i, b = a + 1, c = a + 5, e = a + 4;
                    bool flip = Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), normal) < 0f;
                    tris.AddRange(flip ? new[] { a, c, b, a, e, c } : new[] { a, b, c, a, c, e });
                }
        }
        System.Func<Vector3, Vector2> zy = p => new Vector2(p.z, p.y), xy = p => new Vector2(p.x, p.y), xz = p => new Vector2(p.x, p.z);
        // Jambs, facing into the opening.
        Quad(new Vector3(xIn, hy0, hz0), new Vector3(xOut, hy0, hz0), new Vector3(xOut, hy0, hz1), new Vector3(xIn, hy0, hz1), Vector3.up, xz);
        Quad(new Vector3(xIn, hy1, hz0), new Vector3(xOut, hy1, hz0), new Vector3(xOut, hy1, hz1), new Vector3(xIn, hy1, hz1), Vector3.down, xz);
        Quad(new Vector3(xIn, hy0, hz0), new Vector3(xOut, hy0, hz0), new Vector3(xOut, hy1, hz0), new Vector3(xIn, hy1, hz0), Vector3.forward, xy);
        Quad(new Vector3(xIn, hy0, hz1), new Vector3(xOut, hy0, hz1), new Vector3(xOut, hy1, hz1), new Vector3(xIn, hy1, hz1), Vector3.back, xy);
        // Outer rim: top, bottom and both ends (closed, so the bake sees a solid wall).
        Quad(new Vector3(xIn, y1, z0), new Vector3(xOut, y1, z0), new Vector3(xOut, y1, z1), new Vector3(xIn, y1, z1), Vector3.up, xz);
        Quad(new Vector3(xIn, y0, z0), new Vector3(xOut, y0, z0), new Vector3(xOut, y0, z1), new Vector3(xIn, y0, z1), Vector3.down, xz);
        Quad(new Vector3(xIn, y0, z0), new Vector3(xOut, y0, z0), new Vector3(xOut, y1, z0), new Vector3(xIn, y1, z0), Vector3.back, xy);
        Quad(new Vector3(xIn, y0, z1), new Vector3(xOut, y0, z1), new Vector3(xOut, y1, z1), new Vector3(xIn, y1, z1), Vector3.forward, xy);
        var mesh = new Mesh { name = "WallWithOpening" };
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        Unwrapping.GenerateSecondaryUVSet(mesh);
        return mesh;
    }

    static void Emissive(Material material, Color emission)
    {
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emission);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        EditorUtility.SetDirty(material);
    }

    /// <summary>An empty placement anchor, upright, its +z turned towards the given point (yaw only).</summary>
    static Transform Anchor(string name, Transform parent, Vector3 position, Vector3 faceTowards)
    {
        var anchor = new GameObject(name).transform;
        anchor.SetParent(parent, true);
        Vector3 look = faceTowards - position;
        look.y = 0f;
        anchor.SetPositionAndRotation(position, Quaternion.LookRotation(look.normalized, Vector3.up));
        return anchor;
    }

    /// <summary>
    /// The bedroom's moving light and rain (DESIGN 14: wake, nightmare), kept out of the baked Bedroom so they cast and
    /// block nothing in the bake: the sunbeam through the curtain gap, the hallway glow in the door gap and on the floor,
    /// two rain layers and still droplets on the window glass. Alpha-blended quads, a few square metres in total.
    /// </summary>
    static BedroomEffects BuildBedroomEffects()
    {
        var root = new GameObject("BedroomEffects").transform;
        root.position = BedroomOrigin;
        Vector3 o = BedroomOrigin;
        var shaftTexture = EffectTexture("BedroomSunShaft", 32, 64, false, (u, v) =>
        {
            // Across (u): soft edges. Along (v, 0 at the window, 1 where it lands): a short fade-in at the gap, then a
            // slow fade so the shaft is a haze of dust in the air, not a rod.
            float a = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.8f) * Mathf.Clamp01(v / 0.08f) * (1f - 0.55f * v);
            return new Color(a, a, a, a);
        });
        var softTexture = EffectTexture("BedroomSoftGlow", 32, 32, false, (u, v) =>
        {
            float a = Mathf.Sin(Mathf.PI * u) * Mathf.Sqrt(Mathf.Sin(Mathf.PI * v));
            return new Color(a, a, a, a);
        });
        // The sun shaft and the patch where it lands: alpha-blended warm haze (the strength is the alpha, so
        // BedroomEffects fades them by alpha), faint, so nothing behind is washed out.
        var sunShaft = EffectMaterial("BedroomSunShaft", shaftTexture, new Color(1f, 0.86f, 0.62f, 0.2f), false);
        var sunPatch = EffectMaterial("BedroomSunPatch", softTexture, new Color(1f, 0.8f, 0.52f, 0.3f), false);
        var hallGlow = EffectMaterial("BedroomHallwayGlow", softTexture, new Color(1f, 0.75f, 0.42f, 0.45f), false);
        // Rain falling outside: thin slanted grey-blue streaks, low alpha, two depths (BedroomEffects scrolls them).
        var rainOutside = RainOutsideTexture();
        var rainA = EffectMaterial("WindowRainNear", rainOutside, new Color(0.78f, 0.82f, 0.9f, 0.45f), false);
        rainA.SetVector("_BaseMap_ST", new Vector4(2.2f, 1.1f, 0f, 0f));
        var rainB = EffectMaterial("WindowRainFar", rainOutside, new Color(0.7f, 0.74f, 0.82f, 0.3f), false);
        rainB.SetVector("_BaseMap_ST", new Vector4(3.4f, 1.7f, 0.37f, 0f));
        // On the glass: still round drops of uneven size and shape, and a few trails where drops ran down.
        var dropsOnGlass = EffectMaterial("WindowDroplets", GlassDropsTexture(), new Color(0.82f, 0.85f, 0.9f, 0.75f), false);
        dropsOnGlass.SetVector("_BaseMap_ST", new Vector4(2.5f, 2f, 0f, 0f));

        // Sun shaft through the curtain gap and its warm patch where it lands.
        var (shaft, patch) = SunShaft(root, o, sunShaft, sunPatch);

        // Hallway glow: a haze filling the door opening (the door panel hides most of it) and a spill on the floor.
        // The haze sits on the hallway side of the opening, behind the frame; the spill runs from the threshold in.
        float openingZ = BedroomDepth / 2f + FrontWall + 0.01f, thresholdZ = BedroomDepth / 2f;
        var doorway = SheetObject("HallwayDoorGlow", root, hallGlow,
            o + new Vector3(DoorLeftX, 0f, openingZ), o + new Vector3(DoorRightX, 0f, openingZ),
            o + new Vector3(DoorRightX, DoorHeight, openingZ), o + new Vector3(DoorLeftX, DoorHeight, openingZ));
        // On the floor, fanning out from the gap between the door's free edge and the right jamb, left of the rug.
        var spill = SheetObject("HallwayFloorSpill", root, hallGlow,
            o + new Vector3(-1.0f, 0.006f, 1.0f), o + new Vector3(-0.47f, 0.006f, 1.0f),
            o + new Vector3(DoorRightX + 0.02f, 0.006f, thresholdZ), o + new Vector3(DoorRightX - 0.14f, 0.006f, thresholdZ));

        // Rain falling outside the wall, between it and the sky, larger than the window so the slanted view through
        // the gap still sees rain.
        Vector3 wc = o + WindowCentre;
        Vector3 halfZ = new Vector3(0f, 0f, WindowWidth / 2f), halfY = new Vector3(0f, WindowHeight / 2f, 0f);
        Vector3 bigZ = halfZ + new Vector3(0f, 0f, 0.8f), bigY = halfY + new Vector3(0f, 0.6f, 0f);
        Vector3 outNear = Vector3.right * (WindowWall + 0.08f), outFar = Vector3.right * (WindowWall + 0.25f);
        var near = SheetObject("WindowRainNear", root, rainA, wc - bigZ - bigY + outNear, wc + bigZ - bigY + outNear,
            wc + bigZ + bigY + outNear, wc - bigZ + bigY + outNear);
        var far = SheetObject("WindowRainFar", root, rainB, wc - bigZ - bigY + outFar, wc + bigZ - bigY + outFar,
            wc + bigZ + bigY + outFar, wc - bigZ + bigY + outFar);
        // Still drops on the pane (they do not scroll), in front of the falling rain: on the window frame's Glass.
        GlassWithDrops(root, dropsOnGlass);

        var effects = root.gameObject.AddComponent<BedroomEffects>();
        var so = new SerializedObject(effects);
        void Renderers(string field, params GameObject[] objects)
        {
            var prop = so.FindProperty(field);
            prop.arraySize = objects.Length;
            for (int i = 0; i < objects.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = objects[i].GetComponent<Renderer>();
        }
        Renderers("morningGlows", shaft, patch);
        Renderers("hallwayGlows", doorway, spill);
        Renderers("windowRain", near, far);
        so.ApplyModifiedPropertiesWithoutUndo();
        return effects;
    }

    /// <summary>
    /// The window frame's Glass gets the drops material. Not static and casting no shadow, so the baked sun still comes
    /// through the pane. If its UVs do not span the pane (the drops would be one smeared texel), its renderer is
    /// switched off and a sheet with full UVs takes its place just in front of it.
    /// </summary>
    static void GlassWithDrops(Transform effectsRoot, Material drops)
    {
        var frame = GameObject.Find("Bedroom/WindowFrame");
        var glass = frame == null ? null : System.Array.Find(frame.GetComponentsInChildren<Transform>(true), t => t.name == "Glass")?.gameObject;
        if (glass == null) throw new System.InvalidOperationException("WindowFrame has no Glass child");
        var renderer = glass.GetComponent<MeshRenderer>();
        GameObjectUtility.SetStaticEditorFlags(glass, 0);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.sharedMaterial = drops;
        var uv = glass.GetComponent<MeshFilter>().sharedMesh.uv;
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        foreach (var t in uv) { min = Vector2.Min(min, t); max = Vector2.Max(max, t); }
        if (uv.Length > 0 && max.x - min.x > 0.9f && max.y - min.y > 0.9f) return;
        Debug.Log($"[SiteGreybox] Glass UVs span {max - min}; drops go on a sheet in front of it.");
        renderer.enabled = false;
        var b = renderer.bounds;
        Vector3 c = b.center + Vector3.left * 0.003f;
        Vector3 hz = new Vector3(0f, 0f, b.extents.z), hy = new Vector3(0f, b.extents.y, 0f);
        SheetObject("WindowDroplets", effectsRoot, drops, c - hz - hy, c + hz - hy, c + hz + hy, c - hz + hy);
    }

    /// <summary>A two-sided quad through four world corners (counter-clockwise from uv 0,0), not static, no shadows.</summary>
    /// <summary>
    /// The morning sun through the curtain gap as a soft shaft: the gap's window rectangle (0.20 wide) traced along the
    /// sun to where it lands in the room, a little wider at the far end. Each ray is cast against the bedroom (bed,
    /// floor, furniture; temporary colliders), so the shaft ends on the duvet or the floor instead of passing through
    /// them. The shaft is the slab's four faces with soft edges; the patch is a grid draped over the landing points.
    /// </summary>
    static (GameObject shaft, GameObject patch) SunShaft(Transform root, Vector3 o, Material shaftMaterial, Material patchMaterial)
    {
        const int rows = 7, columns = 5;       // rows down the gap's height, columns across its width
        const float spread = 0.06f;            // widening across, per metre of travel
        float yTop = WindowSill + WindowHeight - 0.08f, yBottom = WindowSill + 0.12f;
        float startX = BedroomWidth / 2f - 0.02f;
        var temporary = new List<Collider>();
        var bedroom = GameObject.Find("Bedroom");
        foreach (var filter in bedroom.GetComponentsInChildren<MeshFilter>())
        {
            string n = filter.name;
            if (n.StartsWith("Curtain") || n == "WindowFrame" || n == "Glass" || n == "WindowSky" || filter.GetComponent<Collider>() != null) continue;
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            temporary.Add(collider);
        }
        Physics.SyncTransforms();
        var start = new Vector3[rows, columns];
        var land = new Vector3[rows, columns];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                float across = (c / (columns - 1f) - 0.5f);
                start[r, c] = o + new Vector3(startX, Mathf.Lerp(yTop, yBottom, r / (rows - 1f)), CurtainGapZ + across * CurtainGap);
                Vector3 direction = (SunDirection + new Vector3(0f, 0f, across * 2f * spread)).normalized;
                land[r, c] = Physics.Raycast(start[r, c], direction, out var hit, 8f) ? hit.point - direction * 0.01f
                    : start[r, c] + direction * ((start[r, c].y - o.y) / -direction.y);
            }
        foreach (var collider in temporary) Object.DestroyImmediate(collider);

        // Shaft: three faces down the gap's height (the two sides and the middle), each fading out at the top and the
        // bottom. No faces across the width: seen edge-on from the bed they drew bright lines.
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        Vector3 p = root.position;
        void Face(int count, System.Func<int, (int r, int c)> cell)
        {
            int first = v.Count;
            for (int i = 0; i < count; i++)
            {
                var (r, c) = cell(i);
                float u = i / (count - 1f);
                v.Add(start[r, c] - p); uv.Add(new Vector2(u, 0f));
                v.Add(land[r, c] - p); uv.Add(new Vector2(u, 1f));
            }
            for (int i = 0; i < count - 1; i++)
            {
                int a = first + i * 2;
                tris.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
            }
        }
        Face(rows, i => (i, 0));
        Face(rows, i => (i, columns / 2));
        Face(rows, i => (i, columns - 1));
        var shaft = EffectMesh("MorningSunShaft", root, shaftMaterial, v, uv, tris);

        // Patch: the landing points as a grid, a soft warm oval on the duvet or the floor.
        v = new List<Vector3>(); uv = new List<Vector2>(); tris = new List<int>();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                v.Add(land[r, c] + Vector3.up * 0.005f - p);
                uv.Add(new Vector2(c / (columns - 1f), r / (rows - 1f)));
            }
        for (int r = 0; r < rows - 1; r++)
            for (int c = 0; c < columns - 1; c++)
            {
                int a = r * columns + c;
                tris.AddRange(new[] { a, a + columns, a + columns + 1, a, a + columns + 1, a + 1 });
            }
        var patch = EffectMesh("MorningSunPatch", root, patchMaterial, v, uv, tris);
        return (shaft, patch);
    }

    static GameObject EffectMesh(string name, Transform parent, Material material, List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
    {
        var go = SheetObject(name, parent, material, Vector3.zero, Vector3.right, Vector3.one, Vector3.up);
        var mesh = go.GetComponent<MeshFilter>().sharedMesh;
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return go;
    }

    static GameObject SheetObject(string name, Transform parent, Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = parent.position;
        Vector3 p = parent.position;
        var mesh = new Mesh { name = name };
        mesh.vertices = new[] { a - p, b - p, c - p, d - p };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        Directory.CreateDirectory(EffectsFolder + "/Meshes");
        string path = $"{EffectsFolder}/Meshes/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(go, 0);
        return go;
    }

    /// <summary>URP Unlit (or the given shader), two-sided, no depth write: additive (the colour is light) or alpha-blended.</summary>
    static Material EffectMaterial(string name, Texture2D texture, Color color, bool additive, string shaderName = "Universal Render Pipeline/Unlit")
    {
        Directory.CreateDirectory(EffectsFolder);
        string path = $"{EffectsFolder}/{name}.mat";
        var shader = Shader.Find(shaderName);
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", texture);
        material.SetColor("_BaseColor", color);
        // Lit shaders default to premultiplied alpha, and the fog colour is then added at full strength even where the
        // texture is clear: shade patches glowed in the voices fog (2026-12-24).
        if (material.HasProperty("_BlendModePreserveSpecular"))
        {
            material.SetFloat("_BlendModePreserveSpecular", 0f);
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", additive ? 2f : 0f);
        material.SetFloat("_SrcBlend", (float)(additive ? BlendMode.One : BlendMode.SrcAlpha));
        material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_Cull", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>A small generated effect texture (written once to the effects folder, mipmapped, ASTC on Quest).</summary>
    static Texture2D EffectTexture(string name, int width, int height, bool repeat, System.Func<float, float, Color> pixel)
    {
        Directory.CreateDirectory(EffectsFolder);
        string path = $"{EffectsFolder}/{name}.png";
        if (!File.Exists(path))
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = pixel((x + 0.5f) / width, (y + 0.5f) / height);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
        }
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        if (importer != null && (importer.wrapMode != wrap || !importer.alphaIsTransparency || !importer.GetPlatformTextureSettings("Android").overridden))
        {
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = true;
            importer.wrapMode = wrap;
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 256;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>
    /// Rain falling outside the window: thin streaks, slanted a little by the wind, of uneven length and strength,
    /// tiling in both directions. Seen through the glass, behind the drops on it.
    /// </summary>
    static Texture2D RainOutsideTexture()
    {
        const int W = 128, H = 256;
        var rng = new System.Random(4747);
        var alpha = new float[W * H];
        const float slant = 0.16f;   // sideways pixels per pixel down
        for (int i = 0; i < 70; i++)
        {
            float x = rng.Next(W);
            int y0 = rng.Next(H);
            int length = 18 + rng.Next(40);
            float a = 0.35f + 0.65f * (float)rng.NextDouble();
            for (int k = 0; k < length; k++)
            {
                // Soft ends, one pixel wide, anti-aliased sideways.
                float along = Mathf.Sin(Mathf.PI * (k + 0.5f) / length);
                float fx = x + slant * k;
                int xi = Mathf.FloorToInt(fx);
                float frac = fx - xi;
                int y = ((y0 - k) % H + H) % H;
                for (int side = 0; side < 2; side++)
                {
                    int xx = ((xi + side) % W + W) % W;
                    float v = a * along * (side == 0 ? 1f - frac : frac);
                    alpha[y * W + xx] = Mathf.Max(alpha[y * W + xx], v);
                }
            }
        }
        return EffectTexture("WindowRainOutside", W, H, true, (u, v) =>
        {
            int x = Mathf.Clamp(Mathf.FloorToInt(u * W), 0, W - 1), y = Mathf.Clamp(Mathf.FloorToInt(v * H), 0, H - 1);
            return new Color(1f, 1f, 1f, alpha[y * W + x]);
        });
    }

    /// <summary>
    /// Water on the pane: round drops of uneven size with wobbly outlines, each a faint body, a lighter lower rim and a
    /// soft highlight (no hard points, so nothing reads as a star), and a few trails where a drop ran down, with small
    /// beads left along them. Tiling in both directions.
    /// </summary>
    static Texture2D GlassDropsTexture()
    {
        const int S = 256;
        var rng = new System.Random(747);
        var colour = new Color[S * S];
        for (int i = 0; i < colour.Length; i++) colour[i] = new Color(1f, 1f, 1f, 0f);
        void Put(int x, int y, float shade, float a)
        {
            x = (x % S + S) % S;
            y = (y % S + S) % S;
            if (a > colour[y * S + x].a) colour[y * S + x] = new Color(shade, shade, shade, a);
        }
        void Drop(float cx, float cy, float r, float stretch)
        {
            float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f;
            float w1 = 0.06f + 0.08f * (float)rng.NextDouble(), w2 = 0.04f * (float)rng.NextDouble();
            int ri = Mathf.CeilToInt(r * stretch * 1.25f) + 1;
            for (int dy = -ri; dy <= ri; dy++)
                for (int dx = -ri; dx <= ri; dx++)
                {
                    float ny = dy / stretch;
                    float angle = Mathf.Atan2(ny, dx);
                    float edge = r * (1f + w1 * Mathf.Sin(2f * angle + p1) + w2 * Mathf.Sin(3f * angle + p2));
                    float dist = Mathf.Sqrt(dx * dx + ny * ny) / edge;
                    if (dist > 1.05f) continue;
                    float cover = Mathf.Clamp01((1.05f - dist) / 0.1f);
                    // Lower rim lighter (v grows upwards, so the bottom is dy < 0), the body a little darker than clear
                    // glass, a broad soft highlight up and to the left.
                    float rim = Mathf.SmoothStep(0.6f, 1f, dist) * Mathf.Clamp01(0.45f - 0.55f * dy / (r * stretch));
                    float glow = Mathf.Exp(-Vector2.SqrMagnitude(new Vector2(dx, ny) / r - new Vector2(-0.3f, 0.35f)) / 0.06f);
                    float shade = Mathf.Clamp01(0.55f + 0.45f * rim + 0.45f * glow);
                    float a = cover * Mathf.Clamp01(0.22f + 0.5f * rim + 0.4f * glow);
                    Put(Mathf.RoundToInt(cx) + dx, Mathf.RoundToInt(cy) + dy, shade, a);
                }
        }
        // A few trails: a drop that ran down, leaving a thin wet line with small beads, the drop at its lower end.
        for (int n = 0; n < 6; n++)
        {
            float x = rng.Next(S);
            int top = rng.Next(S), length = 50 + rng.Next(90);
            for (int k = 0; k < length; k++)
            {
                x += ((float)rng.NextDouble() - 0.5f) * 0.5f;
                int y = top - k;
                float a = 0.12f + 0.08f * Mathf.Sin(k * 0.37f);
                Put(Mathf.RoundToInt(x), y, 0.75f, a);
                Put(Mathf.RoundToInt(x) + 1, y, 0.75f, a * 0.5f);
                if (rng.NextDouble() < 0.05) Drop(x, y, 1.4f + (float)rng.NextDouble(), 1f);
            }
            Drop(x, top - length, 3.5f + 1.5f * (float)rng.NextDouble(), 1.25f);
        }
        // Still drops: many small, some medium, a few large.
        for (int n = 0; n < 110; n++)
        {
            float r = 1.6f + 4.2f * (float)System.Math.Pow(rng.NextDouble(), 2.2);
            Drop(rng.Next(S), rng.Next(S), r, 1f + 0.12f * (float)rng.NextDouble());
        }
        return EffectTexture("WindowGlassDrops", S, S, true, (u, v) =>
            colour[Mathf.Clamp(Mathf.FloorToInt(v * S), 0, S - 1) * S + Mathf.Clamp(Mathf.FloorToInt(u * S), 0, S - 1)]);
    }

    /// <summary>
    /// Placeholder bedside clock under its anchor (DESIGN 14: wake): a dark case with red digits at 07:47, the same time
    /// as the dream's wristwatch. Not static and not baked (lit by the bedroom's probes), so the Blender clock can
    /// replace the "ClockPlaceholder" child without a rebake.
    /// </summary>
    static void BedsideClockPlaceholder(Transform anchor)
    {
        var holder = new GameObject("ClockPlaceholder").transform;
        holder.SetParent(anchor, false);
        var body = Mat("ClockCase", new Color(0.08f, 0.08f, 0.09f), 0.5f);
        Box("Case", holder, new Vector3(0f, 0.04f, 0f), new Vector3(0.16f, 0.08f, 0.07f), body, world: false);
        // Readable from the anchor's +z side, where the trainee is.
        var digits = Digits("Digits", holder, new Vector3(0f, 0.042f, 0.0365f), Quaternion.Euler(0f, 180f, 0f), 0.05f,
            new Color(1f, 0.15f, 0.1f));
        foreach (var t in holder.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
    }

    /// <summary>
    /// A Blender prop under a placement anchor, at its origin and facing its +z (the models' front). Not static and not
    /// baked (lit by the bedroom's probes), like the placeholders it replaces.
    /// </summary>
    static GameObject AnchoredProp(string model, Transform anchor)
    {
        var prop = ScenePropKit.Instantiate(model, anchor);
        prop.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var t in prop.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        return prop;
    }

    /// <summary>A dark glass material for the clock's display and the watch face (the quads have full 0-1 UVs).</summary>
    static Material DisplayGlass() => Mat("DisplayGlass", new Color(0.02f, 0.025f, 0.03f), 0.85f);

    /// <summary>
    /// The Blender alarm clock (DESIGN 14: wake) on the right nightstand, its display showing 07:47 in red: the same
    /// time as the dream's wristwatch. The Display quad (11 x 4.5 cm) faces the model's +z, towards the trainee.
    /// </summary>
    static void BedsideClock(Transform anchor)
    {
        var clock = AnchoredProp("AlarmClock", anchor);
        var display = clock.transform.Find("Display");
        if (display == null) throw new System.InvalidOperationException("AlarmClock has no Display child");
        display.GetComponent<Renderer>().sharedMaterial = DisplayGlass();
        // Readable from the display's front (+z): the text mesh faces -z, so it is turned half round.
        var digits = Digits("Digits", clock.transform, display.localPosition + new Vector3(0f, 0f, 0.001f), Quaternion.Euler(0f, 180f, 0f), 0.03f,
            new Color(1f, 0.15f, 0.1f));
        GameObjectUtility.SetStaticEditorFlags(digits.gameObject, 0);
    }

    /// <summary>"07:47" in the legacy font as a TextMesh, the given letter height in metres (centred).</summary>
    static TextMesh Digits(string name, Transform parent, Vector3 localPosition, Quaternion localRotation, float height, Color colour)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetLocalPositionAndRotation(localPosition, localRotation);
        var text = go.AddComponent<TextMesh>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.font = font;
        text.fontSize = 64;
        // TextMesh line height is about characterSize x fontSize / 10.
        text.characterSize = height / 6.4f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = colour;
        text.text = Wristwatch.Time0747;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = font.material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return text;
    }

    /// <summary>
    /// The Istanbul seagull (DESIGN 14: must_cross) standing on the slab edge left of the plank start, looking out over
    /// the gap; flies across the gap towards the OSB. The Blender gulls ("Standing", then "Flying" with Wing_L/Wing_R)
    /// when they are in the project, else a placeholder from primitives under "Model".
    /// </summary>
    static Seagull BuildSeagull()
    {
        var root = new GameObject("Seagull").transform;
        root.SetPositionAndRotation(new Vector3(-1.5f, 0f, -0.16f), Quaternion.Euler(0f, 15f, 0f));   // outside the 2.4 m walk lane
        if (ScenePropKit.Available)
        {
            // Blender gulls: standing until take-off, then the flying one (body origin at its centre of mass, lifted
            // to about where the standing body is), its wings Wing_L and Wing_R flapping at the shoulders.
            var standing = ScenePropKit.Instantiate("Seagull_Standing", root);
            standing.name = "Standing";
            var flying = ScenePropKit.Instantiate("Seagull_Flying", root);
            flying.name = "Flying";
            flying.transform.localPosition = new Vector3(0f, 0.2f, 0f);
            flying.SetActive(false);
            return FinishSeagull(root);
        }
        var model = new GameObject("Model").transform;
        model.SetParent(root, false);
        var white = Mat("GullWhite", new Color(0.9f, 0.9f, 0.88f), 0.2f);
        var grey = Mat("GullGrey", new Color(0.58f, 0.62f, 0.66f), 0.2f);
        var yellow = Mat("GullBeak", new Color(0.92f, 0.72f, 0.15f), 0.3f);
        var pink = Mat("GullLegs", new Color(0.85f, 0.6f, 0.55f), 0.2f);
        Shape(PrimitiveType.Sphere, "Body", model, new Vector3(0f, 0.2f, 0f), new Vector3(0.15f, 0.14f, 0.34f), white, world: false);
        Shape(PrimitiveType.Sphere, "Head", model, new Vector3(0f, 0.3f, 0.15f), new Vector3(0.09f, 0.09f, 0.1f), white, world: false);
        Box("Beak", model, new Vector3(0f, 0.295f, 0.215f), new Vector3(0.022f, 0.022f, 0.06f), yellow, world: false);
        Box("Tail", model, new Vector3(0f, 0.2f, -0.19f), new Vector3(0.09f, 0.02f, 0.1f), grey, world: false);
        Box("LegLeft", model, new Vector3(-0.03f, 0.07f, 0f), new Vector3(0.012f, 0.14f, 0.012f), pink, world: false);
        Box("LegRight", model, new Vector3(0.03f, 0.07f, 0f), new Vector3(0.012f, 0.14f, 0.012f), pink, world: false);
        foreach (var side in new[] { -1f, 1f })
        {
            // The wing's pivot is at the shoulder; the wing itself reaches out sideways from it.
            var wing = new GameObject(side < 0 ? "WingLeft" : "WingRight").transform;
            wing.SetParent(model, false);
            wing.localPosition = new Vector3(side * 0.06f, 0.24f, 0.01f);
            // Folded while standing, as Seagull poses it at run time (75 degrees down on both sides).
            wing.localRotation = Quaternion.Euler(0f, 0f, side < 0 ? 75f : -75f);
            Box("Feathers", wing, new Vector3(side * 0.2f, 0f, 0f), new Vector3(0.4f, 0.012f, 0.15f), grey, world: false);
        }
        return FinishSeagull(root);
    }

    static Seagull FinishSeagull(Transform root)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        var gull = root.gameObject.AddComponent<Seagull>();
        var so = new SerializedObject(gull);
        // Across the gap and out towards the OSB, climbing: never down (the building is only 3 storeys).
        so.FindProperty("control").vector3Value = root.position + new Vector3(-1f, 2.5f, 8f);
        so.FindProperty("end").vector3Value = new Vector3(-14f, 18f, 95f);
        so.ApplyModifiedPropertiesWithoutUndo();
        return gull;
    }

    /// <summary>
    /// The wristwatch (DESIGN 11.3, 14: watch) under the rig, placed on the left wrist at run time: the Blender watch,
    /// else a placeholder. Model frame: +x to the fingers, +y out of the face, +z to the little finger (the strap runs
    /// round the wrist). Digits read along +x.
    /// </summary>
    static Wristwatch BuildWristwatch(Transform rig)
    {
        var root = new GameObject("Wristwatch").transform;
        root.SetParent(rig, false);
        root.localPosition = new Vector3(-0.2f, 1.1f, 0.3f);   // hidden here; the watch shows only on a tracked wrist
        var model = new GameObject("Model").transform;
        model.SetParent(root, false);
        if (GlovesKit.WatchAvailable)
        {
            // The worn watch (slice 3, W2.2; Tools/Blender/gloves.py): the bedside watch's case and face on a strap closed
            // round the glove's cuff, the same frame, its origin on the strap's inner face under the case (an identity
            // pose on the glove's WatchMount). The bedside model (Props/Wristwatch.fbx) stays in the project as it was.
            var worn = GlovesKit.InstantiateWatch(model);
            var face = worn.transform.Find("Face");
            if (face == null) throw new System.InvalidOperationException("Wristwatch_Worn has no Face child");
            face.GetComponent<Renderer>().sharedMaterial = DisplayGlass();
            Digits("Digits", worn.transform, face.localPosition + new Vector3(0f, 0.0004f, 0f), Quaternion.Euler(90f, 0f, 0f), 0.0085f,
                new Color(0.75f, 0.95f, 0.8f));
            foreach (var r in worn.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
            return FinishWristwatch(root, rig);
        }
        if (ScenePropKit.Available)
        {
            // Blender watch: origin at the bottom centre, strap along z, the Face quad (26 x 16 mm) facing +y.
            var prop = ScenePropKit.Instantiate("Wristwatch", model);
            var face = prop.transform.Find("Face");
            if (face == null) throw new System.InvalidOperationException("Wristwatch has no Face child");
            face.GetComponent<Renderer>().sharedMaterial = DisplayGlass();
            Digits("Digits", prop.transform, face.localPosition + new Vector3(0f, 0.0004f, 0f), Quaternion.Euler(90f, 0f, 0f), 0.0085f,
                new Color(0.75f, 0.95f, 0.8f));
            return FinishWristwatch(root, rig);
        }
        var steel = Mat("WatchCase", new Color(0.55f, 0.56f, 0.58f), 0.7f);
        var black = Mat("WatchFace", new Color(0.03f, 0.03f, 0.035f), 0.8f);
        var strap = Mat("WatchStrap", new Color(0.1f, 0.08f, 0.07f), 0.3f);
        Box("Strap", model, new Vector3(0f, -0.004f, 0f), new Vector3(0.022f, 0.006f, 0.085f), strap, world: false);
        Box("Case", model, new Vector3(0f, 0.002f, 0f), new Vector3(0.042f, 0.01f, 0.038f), steel, world: false);
        Box("Face", model, new Vector3(0f, 0.0072f, 0f), new Vector3(0.036f, 0.001f, 0.031f), black, world: false);
        // Lying in the face plane: the text's up becomes +z, it faces +y, reading along +x.
        Digits("Digits", model, new Vector3(0f, 0.0081f, 0f), Quaternion.Euler(90f, 0f, 0f), 0.011f, new Color(0.75f, 0.95f, 0.8f));
        return FinishWristwatch(root, rig);
    }

    static Wristwatch FinishWristwatch(Transform root, Transform rig)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        // Saved hidden: there is no wrist in the editor. At run time it shows only on a tracked left wrist or controller.
        root.Find("Model").gameObject.SetActive(false);
        var watch = root.gameObject.AddComponent<Wristwatch>();
        SetRef(watch, "leftHand", FindChild(rig, "OVRHandLeft").GetComponent<OVRHand>());
        SetRef(watch, "leftSkeleton", FindChild(rig, "OVRHandLeft").GetComponent<OVRSkeleton>());
        SetRef(watch, "leftAnchor", FindChild(rig, "LeftHandAnchor"));
        return watch;
    }

    /// <summary>
    /// Work gloves on the tracked hands for the dream (HandGloves; user decision 2026-12-10). Fists on the controllers
    /// and short sleeves were tried the same day and dropped: they looked cut off from the body.
    /// </summary>
    static HandGloves BuildGloves(Transform rig)
    {
        var go = new GameObject("HandGloves");
        go.transform.SetParent(rig, false);
        var gloves = go.AddComponent<HandGloves>();
        // Wet, dirty grey work gloves.
        SetRef(gloves, "glove", Mat("Glove", new Color(0.36f, 0.35f, 0.31f), 0.45f));
        SetRef(gloves, "leftHand", FindChild(rig, "OVRHandLeft").GetComponent<OVRHand>());
        SetRef(gloves, "rightHand", FindChild(rig, "OVRHandRight").GetComponent<OVRHand>());
        return gloves;
    }

    /// <summary>The `palm` hand moment (DESIGN 11.3): drops on the tracked right palm, ticks on a held controller.</summary>
    static PalmRain BuildPalmRain(Transform rig, ControllerHaptics haptics)
    {
        var go = new GameObject("PalmRain");
        go.transform.SetParent(rig, false);
        var palm = go.AddComponent<PalmRain>();
        SetRef(palm, "settings", settings);
        SetRef(palm, "rightHand", FindChild(rig, "OVRHandRight").GetComponent<OVRHand>());
        SetRef(palm, "rightSkeleton", FindChild(rig, "OVRHandRight").GetComponent<OVRSkeleton>());
        SetRef(palm, "rightAnchor", FindChild(rig, "RightHandAnchor"));
        SetRef(palm, "haptics", haptics);
        SetRef(palm, "dropMaterial", RainMaterial());
        return palm;
    }

    /// <summary>
    /// The guided actions (docs/INTERACTION_PLAN.md, build contract slice 1): the head, the rig and the tracked hands
    /// PalmRain and Wristwatch read, and the three things the gaze beats look at. The targets are empty transforms fixed
    /// in the world (not under the rig, which the film carries): the factory's face towards the trainee, the far slab
    /// where the plank ends, the plank's middle.
    /// </summary>
    static GuidedActions BuildGuidedActions(Transform rig, Transform head, Transform startSpot, Transform surroundings,
        float gap, PalmRain palm, Wristwatch watch, ControllerHands controllerHands, HarnessGrab harnessGrab)
    {
        var go = new GameObject("GuidedActions");
        var guided = go.AddComponent<GuidedActions>();
        SetRef(guided, "settings", settings);
        SetRef(guided, "controllerHands", controllerHands);
        // W3: `harness` is offered only with a harness to take; the harness reads its hands from these actions.
        if (harnessGrab != null)
        {
            SetRef(guided, "harness", harnessGrab);
            SetRef(harnessGrab, "actions", guided);
        }
        SetRef(guided, "head", head);
        SetRef(guided, "rig", rig);
        // The start spot faces along the plank; the rig does not once it is turned to the trainee's own heading.
        SetRef(guided, "stepAxis", startSpot);
        SetRef(guided, "rightHand", FindChild(rig, "OVRHandRight").GetComponent<OVRHand>());
        SetRef(guided, "rightSkeleton", FindChild(rig, "OVRHandRight").GetComponent<OVRSkeleton>());
        SetRef(guided, "leftHand", FindChild(rig, "OVRHandLeft").GetComponent<OVRHand>());
        SetRef(guided, "leftSkeleton", FindChild(rig, "OVRHandLeft").GetComponent<OVRSkeleton>());
        SetRef(guided, "palmRain", palm);
        SetRef(guided, "watch", watch);

        Transform Target(string name, Vector3 position)
        {
            var target = new GameObject(name).transform;
            target.SetParent(go.transform, false);
            target.position = position;
            return target;
        }
        var factory = FindChild(surroundings, "Factory");
        var factoryBounds = factory != null ? factory.GetComponent<Renderer>().bounds : new Bounds(new Vector3(14f, 0f, 84f), new Vector3(46f, 18f, 28f));
        SetRef(guided, "factoryTarget", Target("FactoryTarget",
            new Vector3(factoryBounds.center.x, factoryBounds.center.y, factoryBounds.min.z)));
        float plankTop = settings.plankThickness;
        SetRef(guided, "farSideTarget", Target("FarSideTarget", new Vector3(0f, plankTop, gap / 2f + settings.plankLength / 2f)));
        // One metre onto the plank: from the start spot that is well below the horizon, so "the only thing to help you
        // is a plank" takes a look down (the plank's middle was inside the cone for a level gaze).
        SetRef(guided, "plankTarget", Target("PlankTarget", new Vector3(0f, plankTop, gap / 2f - settings.plankLength / 2f + 1f)));
        return guided;
    }

    /// <summary>
    /// The hint while the voice waits (HintDisplay, build contract slice 2 A3): a dark rounded panel with white text and
    /// a 3D arrow, in the world (not under the rig: it follows the head with a lag), saved hidden. Two targets for the
    /// arrow: the plank's near end on its top (step_on) and the start spot, whose forward runs along the plank (one_more).
    /// </summary>
    static HintDisplay BuildHintDisplay(Transform head, GuidedActions guided, Transform startSpot, float gap)
    {
        var go = new GameObject("HintDisplay");
        var hint = go.AddComponent<HintDisplay>();
        SetRef(hint, "actions", guided);
        SetRef(hint, "settings", settings);
        SetRef(hint, "head", head);
        var plankStart = new GameObject("PlankStartTarget").transform;
        plankStart.SetParent(go.transform, false);
        plankStart.position = new Vector3(0f, settings.plankThickness, gap / 2f - settings.plankLength / 2f);
        SetRef(hint, "plankStart", plankStart);
        SetRef(hint, "plankAxis", startSpot);

        var panel = new GameObject("Panel").transform;
        panel.SetParent(go.transform, false);
        SetRef(hint, "panel", panel);

        var back = new GameObject("Back");
        back.transform.SetParent(panel, false);
        var backFilter = back.AddComponent<MeshFilter>();
        backFilter.sharedMesh = HintDisplay.RoundedPanel(0.78f, 0.135f, 0.035f);
        var backRenderer = back.AddComponent<MeshRenderer>();
        backRenderer.sharedMaterial = EffectMaterial("HintPanel", null, new Color(0.04f, 0.045f, 0.05f, 0.94f), false);
        backRenderer.shadowCastingMode = ShadowCastingMode.Off;
        backRenderer.receiveShadows = false;
        SetRef(hint, "back", backFilter);

        var textObject = new GameObject("Text");
        textObject.transform.SetParent(panel, false);
        // 5 mm in front of the panel, towards the eye (the panel's -z).
        textObject.transform.localPosition = new Vector3(0f, 0f, -0.005f);
        var text = textObject.AddComponent<TextMesh>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.font = font;
        text.fontSize = 64;
        text.characterSize = 0.0088f;   // [test] about 5.7 cm a line at 1.5 m (was 4.5: small on Quest 2, 2026-12-24)
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = Color.white;
        text.text = "";
        var textRenderer = textObject.GetComponent<MeshRenderer>();
        textRenderer.sharedMaterial = font.material;
        textRenderer.shadowCastingMode = ShadowCastingMode.Off;
        textRenderer.receiveShadows = false;
        SetRef(hint, "text", text);

        var arrow = new GameObject("Arrow");
        arrow.transform.SetParent(panel, false);
        arrow.AddComponent<MeshFilter>().sharedMesh = HintDisplay.ArrowMesh();
        var arrowRenderer = arrow.AddComponent<MeshRenderer>();
        arrowRenderer.sharedMaterial = EffectMaterial("HintArrow", null, new Color(1f, 0.82f, 0.25f, 1f), false);
        arrowRenderer.shadowCastingMode = ShadowCastingMode.Off;
        arrowRenderer.receiveShadows = false;
        SetRef(hint, "arrow", arrow.transform);

        foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        panel.gameObject.SetActive(false);
        return hint;
    }

    /// <summary>
    /// Walk mode (WalkControls, build contract slice 2 part B): the thumbstick walk and turn, and eight transparent walls
    /// at the walk limits, in the world (not under the rig), one shared unlit material with a faint grid (cheap on Quest
    /// 2: quads, no lighting, drawn only when near). Each wall's quad is laid out at run time from the limits; the
    /// renderers are saved hidden.
    /// </summary>
    static WalkControls BuildWalkControls(FilmDirector director, RigPlacement placement, ComfortVignette comfort)
    {
        var go = new GameObject("WalkMode");
        var walk = go.AddComponent<WalkControls>();
        SetRef(walk, "settings", settings);
        SetRef(walk, "director", director);
        SetRef(walk, "placement", placement);
        // The smooth turn narrows the comfort vignette (slice 3, W1.3), wired here rather than looked up at run time.
        SetRef(walk, "vignette", comfort);

        // A 25 cm grid: thin bright lines on a faint fill, so the wall reads as a surface, not as a dimmed view.
        var grid = EffectTexture("WalkWallGrid", 64, 64, true, (u, v) =>
        {
            float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
            float a = edge < 0.035f ? 1f : 0.22f;
            return new Color(1f, 1f, 1f, a);
        });
        var material = EffectMaterial("WalkWall", grid, new Color(1f, 0.93f, 0.7f, 1f), false);
        SetRef(walk, "wallMaterial", material);

        var so = new SerializedObject(walk);
        var prop = so.FindProperty("walls");
        var names = System.Enum.GetNames(typeof(WallId));
        prop.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            var wall = new GameObject("Wall" + names[i]);
            wall.transform.SetParent(go.transform, false);
            wall.AddComponent<MeshFilter>();
            var r = wall.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            prop.GetArrayElementAtIndex(i).objectReferenceValue = r;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        return walk;
    }

    /// <summary>
    /// Gloves on the held Touch controllers (ControllerHands, build contract slice 2 A4): a gloved fist for each hand in
    /// the hand frame (+z to the fingers, +y out of the back, the origin at the wrist). Slice 3 (W2.2): the Blender gloves
    /// on their palette; without them the slice 2 primitives in the tracked-hand glove material. The grip pose is
    /// assumed ([test] on the headset): see ControllerHands.
    /// </summary>
    static ControllerHands BuildControllerGloves(Transform rig)
    {
        var go = new GameObject("ControllerGloves");
        go.transform.SetParent(rig, false);
        var hands = go.AddComponent<ControllerHands>();
        var glove = Mat("Glove", new Color(0.36f, 0.35f, 0.31f), 0.45f);
        Transform Glove(string name, bool right)
        {
            // Right hand: the thumb on the -x side (palm down, fingers ahead); the left hand mirrors it.
            float thumbSide = right ? -1f : 1f;
            var root = new GameObject(name).transform;
            root.SetParent(go.transform, false);
            if (GlovesKit.Available)
            {
                // The Blender work gloves closed round the grip (slice 3, W2.1/W2.2; their blend shape "Open" is the relaxed
                // open hand, which ControllerHands shows while the hand holds nothing), in the hand frame itself (identity
                // under the root ControllerHands poses), on the gloves' palette, with their empties SleeveEnd and, on the
                // left glove, WatchMount (ControllerHands keeps their poses as constants; SiteSceneTests checks them).
                GlovesKit.Instantiate(right ? "Glove_Right" : "Glove_Left", root);
            }
            else
            {
                Shape(PrimitiveType.Cube, "Back", root, new Vector3(0f, 0f, 0.05f), new Vector3(0.085f, 0.032f, 0.09f), glove, world: false);
                // The fingers closed round the grip: a roll under the knuckles, on the palm side.
                Shape(PrimitiveType.Capsule, "Fingers", root, new Vector3(-thumbSide * 0.004f, -0.026f, 0.092f), new Vector3(0.036f, 0.04f, 0.036f), glove, world: false)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var thumb = Shape(PrimitiveType.Capsule, "Thumb", root, new Vector3(thumbSide * 0.045f, -0.008f, 0.06f), new Vector3(0.024f, 0.03f, 0.024f), glove, world: false);
                thumb.transform.localRotation = Quaternion.Euler(70f, thumbSide * -20f, 0f);
                // The cuff round the wrist.
                Shape(PrimitiveType.Cylinder, "Cuff", root, new Vector3(0f, 0f, -0.01f), new Vector3(0.075f, 0.025f, 0.06f), glove, world: false)
                    .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            root.gameObject.SetActive(false);   // shown only on a held controller during the dream
            return root;
        }
        SetRef(hands, "leftGlove", Glove("LeftControllerGlove", false));
        SetRef(hands, "rightGlove", Glove("RightControllerGlove", true));
        if (GlovesKit.WakeAvailable)
        {
            // The bare hands of the bedroom, in the same frame; their own wrist is not thickened like a glove's cuff.
            Transform Bare(string name, string model)
            {
                var root = new GameObject(name).transform;
                root.SetParent(go.transform, false);
                GlovesKit.InstantiateBare(model, root);
                root.gameObject.AddComponent<GloveCuff>().Thick = 1f;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.lightProbeUsage = LightProbeUsage.BlendProbes;
                }
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                root.gameObject.SetActive(false);
                return root;
            }
            SetRef(hands, "leftBare", Bare("LeftBareHand", "Hand_Left"));
            SetRef(hands, "rightBare", Bare("RightBareHand", "Hand_Right"));
        }
        SetRef(hands, "leftAnchor", FindChild(rig, "LeftHandAnchor"));
        SetRef(hands, "rightAnchor", FindChild(rig, "RightHandAnchor"));
        SetRef(hands, "leftHand", FindChild(rig, "OVRHandLeft").GetComponent<OVRHand>());
        SetRef(hands, "leftSkeleton", FindChild(rig, "OVRHandLeft").GetComponent<OVRSkeleton>());
        SetRef(hands, "rightHand", FindChild(rig, "OVRHandRight").GetComponent<OVRHand>());
        SetRef(hands, "rightSkeleton", FindChild(rig, "OVRHandRight").GetComponent<OVRSkeleton>());
        return hands;
    }

    /// <summary>One line of text in front of the eyes, drawn over the fade (ViewFader).</summary>
    static TextMesh BuildFaderText(Transform eye)
    {
        var go = new GameObject("FaderText");
        go.transform.SetParent(eye, false);
        go.transform.localPosition = new Vector3(0f, 0f, 0.9f);
        var text = go.AddComponent<TextMesh>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.font = font;
        text.fontSize = 64;
        text.characterSize = 0.0075f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = new Color(0.92f, 0.92f, 0.92f);
        text.text = "";
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = font.material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return text;
    }

    /// <summary>A road with pooled cars driving along the road's local x axis. Not static: the cars move.</summary>
    static StreetTraffic CreateTraffic(string name, Vector3 position, float yaw, float halfLength, float laneOffset,
        int count, Color[] colors, bool detailed, float intervalMin, float intervalMax, int prewarm, bool truck = false,
        List<Vector3[]> routes = null, int oneWay = 0)
    {
        var road = new GameObject(name).transform;
        road.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        var component = road.gameObject.AddComponent<StreetTraffic>();
        var carList = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < count; i++)
        {
            var car = new GameObject($"Car{i}").transform;
            car.SetParent(road, false);
            if (VehicleKit.Available)
            {
                // Blender vehicles (Tools/Blender/vehicles.py): box trucks on the truck lanes, a mix of cars elsewhere.
                var pool = truck ? VehicleKit.Names(VehicleKit.Kind.BoxTruck) : VehicleKit.Cars();
                string model = pool[(i * 7 + name.Length) % pool.Count];
                var body = MovingVehicle(car, model, far: !detailed);
                // The cross streets are 60 m and more away.
                if (name.StartsWith("CrossStreet")) body.GetComponent<MeshFilter>().sharedMesh = VehicleKit.FarthestMesh(model);
                CarShadow(car, body.GetComponent<MeshFilter>().sharedMesh.bounds);
                carList.Add(car);
                continue;
            }
            var m = Mat($"Car{i % colors.Length}", colors[i % colors.Length]);
            if (truck)
            {
                // Lorry: trailer and cab, two boxes.
                var trailer = Mat(i % 2 == 0 ? "TruckWhite" : "TruckBlue", i % 2 == 0 ? new Color(0.85f, 0.86f, 0.88f) : new Color(0.2f, 0.3f, 0.55f));
                Box("Trailer", car, new Vector3(0f, 2.1f, -1.2f), new Vector3(2.5f, 3.2f, 11f), trailer, world: false);
                Box("Cab", car, new Vector3(0f, 1.6f, 5.6f), new Vector3(2.4f, 2.6f, 2.2f), m, world: false);
            }
            else if (detailed)
            {
                Box("Body", car, new Vector3(0f, 0.55f, 0f), new Vector3(1.8f, 0.7f, 4.2f), m, world: false);
                Box("Cabin", car, new Vector3(0f, 1.15f, -0.2f), new Vector3(1.6f, 0.55f, 2.2f), m, world: false);
            }
            else
            {
                // Seen from far away: one box per car keeps the draw calls down.
                Box("Body", car, new Vector3(0f, 0.75f, 0f), new Vector3(1.9f, 1.45f, 4.4f), m, world: false);
            }
            carList.Add(car);
        }
        SetRef(component, "settings", settings);
        SetList(component, "cars", carList);
        SetFloat(component, "halfLength", halfLength);
        SetFloat(component, "laneOffset", laneOffset);
        SetFloat(component, "intervalMin", intervalMin);
        SetFloat(component, "intervalMax", intervalMax);
        SetInt(component, "prewarm", prewarm);
        SetInt(component, "oneWay", oneWay);
        if (routes != null)
        {
            var so = new SerializedObject(component);
            var prop = so.FindProperty("routes");
            prop.arraySize = routes.Count;
            for (int r = 0; r < routes.Count; r++)
            {
                var points = prop.GetArrayElementAtIndex(r).FindPropertyRelative("points");
                points.arraySize = routes[r].Length;
                for (int i = 0; i < routes[r].Length; i++) points.GetArrayElementAtIndex(i).vector3Value = routes[r][i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        return component;
    }

    /// <summary>
    /// In from the far west end of the main road, right into the side street at x = from, back to the cross street at
    /// z = cross, along it to the side street at x = to, out to the main road and right to its far east end.
    /// </summary>
    /// <summary>The side streets left and right of the trainee, whose plank street joins them.</summary>
    static float PlankStreetLeft => -(RowHalf + SideStreetWidth / 2f);
    static float PlankStreetRight => RowHalf + SideStreetWidth / 2f;

    /// <summary>The cars' way under the plank (see the Traffic comment in Build).</summary>
    static Vector3[] PlankRoute(float y, float gap)
    {
        float exit = StreetTraffic.NextNorthboundStreet(PlankStreetRight, sideStreetCentres);
        return LaneRoute(y, new[]
        {
            new Vector2(-MainRoadEnd, MainRoadZ), new Vector2(PlankStreetLeft, MainRoadZ), new Vector2(PlankStreetLeft, gap / 2f),
            new Vector2(PlankStreetRight, gap / 2f), new Vector2(PlankStreetRight, CrossStreets[0]), new Vector2(exit, CrossStreets[0]),
            new Vector2(exit, MainRoadZ), new Vector2(MainRoadEnd, MainRoadZ),
        }, new[] { MainRoadCarLane, 0f, 0f, 0f, SideStreetLane, 0f, MainRoadCarLane });
    }

    static Vector3[] LoopRoute(float y, float from, float to, float cross) => LaneRoute(y, new[]
    {
        new Vector2(-MainRoadEnd, MainRoadZ), new Vector2(from, MainRoadZ), new Vector2(from, cross),
        new Vector2(to, cross), new Vector2(to, MainRoadZ), new Vector2(MainRoadEnd, MainRoadZ),
    }, new[] { MainRoadCarLane, 0f, SideStreetLane, 0f, MainRoadCarLane });

    /// <summary>
    /// A drivable path from road centre lines (x, z points; each leg along x or along z) and each leg's lane offset to
    /// the right of the direction of travel (right-hand traffic). Corners are rounded with a radius up to 5 m.
    /// </summary>
    public static Vector3[] LaneRoute(float y, Vector2[] centre, float[] lanes)
    {
        int legs = centre.Length - 1;
        var lanePoints = new Vector2[centre.Length];
        System.Func<int, Vector2> right = leg =>
        {
            var d = (centre[leg + 1] - centre[leg]).normalized;
            return new Vector2(d.y, -d.x) * lanes[leg];
        };
        lanePoints[0] = centre[0] + right(0);
        lanePoints[legs] = centre[legs] + right(legs - 1);
        for (int i = 1; i < legs; i++)
        {
            // Legs alternate between x and z: the corner takes the coordinate across each leg from its lane.
            var a = centre[i - 1] + right(i - 1);
            var b = centre[i] + right(i);
            bool firstAlongX = Mathf.Abs(centre[i].x - centre[i - 1].x) > Mathf.Abs(centre[i].y - centre[i - 1].y);
            lanePoints[i] = firstAlongX ? new Vector2(b.x, a.y) : new Vector2(a.x, b.y);
        }
        var path = new List<Vector3> { new Vector3(lanePoints[0].x, y, lanePoints[0].y) };
        for (int i = 1; i < legs; i++)
        {
            Vector2 q = lanePoints[i], dIn = (q - lanePoints[i - 1]).normalized, dOut = (lanePoints[i + 1] - q).normalized;
            float r = Mathf.Min(5f, Vector2.Distance(q, lanePoints[i - 1]) / 2f, Vector2.Distance(q, lanePoints[i + 1]) / 2f);
            Vector2 p0 = q - dIn * r, p2 = q + dOut * r;
            for (int k = 0; k <= 6; k++)
            {
                float t = k / 6f;
                var p = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * q + t * t * p2;
                path.Add(new Vector3(p.x, y, p.y));
            }
        }
        path.Add(new Vector3(lanePoints[legs].x, y, lanePoints[legs].y));
        return path.ToArray();
    }

    /// <summary>
    /// The organised industrial zone ahead (scene.md: main direction). Kept readable from the slab: light cladding,
    /// blue roofs, sawtooth roofs, chimneys and a water tower, a main road and an avenue running away from the trainee,
    /// both with traffic. The lit factory from the narration sits straight ahead.
    /// </summary>
    static void BuildIndustrialZone(Transform parent, System.Random rng, float h, Material factoryLit)
    {
        float g = -h;
        var osb = new GameObject("IndustrialZone").transform;
        osb.SetParent(parent, false);
        Material[] cladding =
        {
            Mat("OsbCladdingWhite", new Color(0.82f, 0.83f, 0.84f)),
            Mat("OsbCladdingGrey", new Color(0.66f, 0.68f, 0.7f)),
            Mat("OsbCladdingBlueGrey", new Color(0.6f, 0.66f, 0.74f)),
        };
        var roofBlue = Mat("OsbRoofBlue", new Color(0.22f, 0.36f, 0.6f));
        var roofGrey = Mat("OsbRoofGrey", new Color(0.45f, 0.47f, 0.5f));
        var chimneyRed = Mat("ChimneyRed", new Color(0.7f, 0.18f, 0.15f));
        var chimneyGrey = Mat("OsbChimneyGrey", new Color(0.66f, 0.68f, 0.7f));
        // No roads inside the zone (user feedback 2026-12-07); the main road along x is built with the neighbourhood.

        float[] rows = { 46f, 84f, 124f, 166f, 208f };
        for (int r = 0; r < rows.Length; r++)
        {
            float depth = 26f + (float)rng.NextDouble() * 6f;
            // Row 1 keeps a slot straight ahead for the lit factory; row 0 leaves the sightline to it open (a yard).
            HallRow(osb, rng, g, rows[r], depth, -135f, 135f, cladding, roofBlue, roofGrey, r,
                skipFrom: r <= 1 ? -11f : 0f, skipTo: r <= 1 ? 42f : 0f);
        }

        // The factory from the narration (DESIGN 6 cue `factory`): straight ahead, a lit band of windows facing the trainee.
        var factoryBody = cladding[0];
        // 18 m tall, taller than the trainee's 9 m slab, so it rises above eye level (user feedback 2026-12-06: OSB too low).
        const float factoryHeight = 18f;
        Box("Factory", osb, new Vector3(14f, g + factoryHeight / 2f, 84f), new Vector3(46f, factoryHeight, 28f), factoryBody);
        Box("FactoryRoof", osb, new Vector3(14f, g + factoryHeight + 0.15f, 84f), new Vector3(47f, 0.3f, 29f), roofBlue);
        Box("FactoryWindows", osb, new Vector3(14f, g + 13f, 84f - 14.05f), new Vector3(40f, 3.5f, 0.2f), factoryLit);

        // Landmarks that read as industry from far away.
        Chimney(osb, "Chimney0", new Vector3(34f, g, 128f), 45f, chimneyGrey, chimneyRed);
        Chimney(osb, "Chimney1", new Vector3(-62f, g, 92f), 38f, chimneyGrey, chimneyRed);
        Chimney(osb, "Chimney2", new Vector3(78f, g, 172f), 50f, chimneyGrey, chimneyRed);
        var tank = Mat("WaterTower", new Color(0.75f, 0.77f, 0.8f));
        Shape(PrimitiveType.Cylinder, "WaterTowerPole", osb, new Vector3(-42f, g + 14f, 62f), new Vector3(1.4f, 14f, 1.4f), tank);
        Shape(PrimitiveType.Cylinder, "WaterTowerTank", osb, new Vector3(-42f, g + 30f, 62f), new Vector3(10f, 3f, 10f), tank);
    }

    static void HallRow(Transform parent, System.Random rng, float g, float z, float depth, float xFrom, float xTo,
        Material[] cladding, Material roofBlue, Material roofGrey, int row, float skipFrom, float skipTo)
    {
        float x = xFrom;
        int i = 0;
        while (true)
        {
            float width = 24f + (float)rng.NextDouble() * 22f;
            if (x + width > xTo) break;
            if (skipTo > skipFrom && x < skipTo && x + width > skipFrom) { x = skipTo + 7f; continue; }
            // Halls 11-18 m: most rise above the trainee's eye level (slab 9 m + eyes), so the zone reads from the plank.
            float height = 11f + (float)rng.NextDouble() * 7f;
            float cx = x + width / 2f;
            string name = $"Hall{row}_{(xFrom < 0f && xTo < 0f ? "L" : "R")}{i++}";
            var body = cladding[rng.Next(cladding.Length)];
            if (rng.NextDouble() < 0.2)
            {
                // Office block of a factory: narrower, 20-28 m.
                float officeWidth = Mathf.Min(width, 20f);
                float officeHeight = 20f + (float)rng.NextDouble() * 8f;
                var office = Box(name + "_Office", parent, new Vector3(x + officeWidth / 2f, g + officeHeight / 2f, z), new Vector3(officeWidth, officeHeight, depth * 0.5f), Mat("OsbOfficeBlueGrey", new Color(0.6f, 0.66f, 0.74f)));
                SiteDetails.Halls.Add(new SiteDetails.Hall { Bounds = office.GetComponent<Renderer>().bounds, Office = true });
                Box($"{name}_OfficeRoof", parent, new Vector3(x + officeWidth / 2f, g + officeHeight + 0.15f, z), new Vector3(officeWidth + 0.4f, 0.3f, depth * 0.5f + 0.4f), roofGrey);
                x += officeWidth + 7f;
                continue;
            }
            var hall = Box(name, parent, new Vector3(cx, g + height / 2f, z), new Vector3(width, height, depth), body);
            SiteDetails.Halls.Add(new SiteDetails.Hall { Bounds = hall.GetComponent<Renderer>().bounds });
            if (rng.NextDouble() < 0.4)
            {
                // Sawtooth roof: a flat roof with slanted panels resting on it, low edge on the roof.
                Box($"{name}_Roof", parent, new Vector3(cx, g + height + 0.1f, z), new Vector3(width + 0.4f, 0.2f, depth + 0.4f), roofGrey);
                int teeth = Mathf.Max(2, (int)(width / 5f));
                float step = width / teeth;
                const float pitch = 22f;
                float rise = step * Mathf.Sin(pitch * Mathf.Deg2Rad);
                for (int t = 0; t < teeth; t++)
                {
                    var tooth = Box($"{name}_Tooth{t}", parent, new Vector3(x + step * (t + 0.5f), g + height + 0.2f + rise / 2f, z),
                        // Every other tooth 12 cm shorter: their end faces shared one plane where neighbours overlap
                        // (6 cm until the near clip went to 0.05 m, 2026-12-17).
                        new Vector3(step / Mathf.Cos(pitch * Mathf.Deg2Rad), 0.2f, depth - (t % 2) * 0.12f), roofGrey);
                    tooth.transform.rotation = Quaternion.Euler(0f, 0f, pitch);
                }
            }
            else
            {
                Box($"{name}_Roof", parent, new Vector3(cx, g + height + 0.15f, z), new Vector3(width + 0.6f, 0.3f, depth + 0.6f), roofBlue);
            }
            x += width + 7f;
        }
    }

    static void Chimney(Transform parent, string name, Vector3 basePosition, float height, Material body, Material band)
    {
        Shape(PrimitiveType.Cylinder, name, parent, basePosition + Vector3.up * (height / 2f), new Vector3(2.6f, height / 2f, 2.6f), body);
        Shape(PrimitiveType.Cylinder, name + "_Band", parent, basePosition + Vector3.up * (height - 2f), new Vector3(2.8f, 2f, 2.8f), band);
    }

    /// <summary>
    /// The neighbourhood around the trainee (user's site plan, 2026-12-07): rows of attached 2-5 storey flats along z,
    /// two-lane streets between the rows, two cross streets, and the four-lane main road in front, all with traffic.
    /// The trainee's row is the middle one; its front end is the construction site.
    /// </summary>
    static void BuildNeighbourhood(Transform parent, System.Random rng, float h, float gap, Material asphalt, Material pavement,
        Material concrete, Color[] carColors)
    {
        float g = -h;
        var hood = new GameObject("Neighbourhood").transform;
        hood.SetParent(parent, false);
        Material[] facades =
        {
            Mat("CityBeige", new Color(0.68f, 0.62f, 0.54f)),
            Mat("CityGrey", new Color(0.58f, 0.59f, 0.6f)),
            Mat("CityPink", new Color(0.66f, 0.55f, 0.51f)),
            Mat("CityWhite", new Color(0.76f, 0.75f, 0.71f)),
        };
        var roofTile = Mat("RoofTile", new Color(0.45f, 0.24f, 0.18f));
        var ground = Mat("Ground", new Color(0.33f, 0.33f, 0.31f));
        GroundPlane(parent, g - 0.1f, gap, ground);

        float length = NeighbourhoodFrontZ - NeighbourhoodBackZ;
        float midZ = (NeighbourhoodFrontZ + NeighbourhoodBackZ) / 2f;
        float[] crossStreets = CrossStreets;
        float roadHalf = MainRoadWidth / 2f;
        float mainRoadNearEdge = MainRoadZ - roadHalf;
        // Side-street asphalt runs from the back of the neighbourhood up to the main road, so every junction is open.
        float streetLength = mainRoadNearEdge - NeighbourhoodBackZ;
        float streetMidZ = (mainRoadNearEdge + NeighbourhoodBackZ) / 2f;
        // Sidewalk openings along z: the cross streets (both sidewalks) and the plank street (inner sidewalk of the
        // first side streets only, where it joins them).
        var crossOpenings = new List<Vector2>();
        foreach (float c in crossStreets) crossOpenings.Add(new Vector2(c - 3.5f, c + 3.5f));
        var plankOpening = new Vector2(1.5f, gap - 1.5f);
        var sideStreetXs = new List<float>();
        var sideStreetTags = new List<(float x, string tag)>();

        // Strips across x: the middle row, then street / row / street / row ... on both sides.
        float rowsOuter = RowHalf;
        for (int k = 0; k < 3; k++)
        {
            float streetInner = rowsOuter;
            float streetCentre = streetInner + SideStreetWidth / 2f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * streetCentre;
                string tag = (side > 0 ? "R" : "L") + k;
                sideStreetXs.Add(x);
                sideStreetCentres.Add(x);
                Box($"SideStreet{tag}", hood, new Vector3(x, g - 0.05f, streetMidZ), new Vector3(7f, 0.1f, streetLength), asphalt);
                var innerOpenings = new List<Vector2>(crossOpenings);
                if (k == 0) innerOpenings.Add(plankOpening);
                // Up to the main road's sidewalk, not into it (coplanar overlaps flicker; user feedback 2026-12-07).
                SidewalkAlongZ(hood, $"SideWalk{tag}_Inner", x - side * 4.75f, g + 0.05f, NeighbourhoodBackZ, NeighbourhoodFrontZ, innerOpenings, pavement);
                SidewalkAlongZ(hood, $"SideWalk{tag}_Outer", x + side * 4.75f, g + 0.05f, NeighbourhoodBackZ, NeighbourhoodFrontZ, crossOpenings, pavement);
                sideStreetTags.Add((x, tag));
                float rowInner = streetInner + SideStreetWidth;
                FlatsRow(hood, rng, g, side * (rowInner + FlatsRowDepth / 2f), FlatsRowDepth, NeighbourhoodBackZ, NeighbourhoodFrontZ,
                    crossStreets, facades, roofTile, $"Row{(side > 0 ? "R" : "L")}{k}");
            }
            rowsOuter = streetInner + SideStreetWidth + FlatsRowDepth;
        }
        // The middle row: attached flats behind the trainee's building.
        FlatsRow(hood, rng, g, 0f, RowWidth, NeighbourhoodBackZ, -12f, crossStreets, facades, roofTile, "RowMiddle");

        // Cross streets along x.
        // Cross streets in pieces between the side streets, whose asphalt runs through the junctions (no overlap).
        var crossBreaks = new List<float>(sideStreetCentres);
        crossBreaks.Sort();
        foreach (float z in crossStreets)
        {
            float from = -rowsOuter;
            int part = 0;
            foreach (float sx in crossBreaks)
            {
                float to = sx - 3.5f;
                if (to > from) Box($"CrossStreet{z}_{part++}", hood, new Vector3((from + to) / 2f, g - 0.04f, z), new Vector3(to - from, 0.1f, 7f), asphalt);
                from = sx + 3.5f;
            }
            Box($"CrossStreet{z}_{part}", hood, new Vector3((from + rowsOuter) / 2f, g - 0.04f, z), new Vector3(rowsOuter - from, 0.1f, 7f), asphalt);
        }

        // Neighbourhood traffic on fixed routes (StreetTraffic route mode), all in and out at the far ends of the main
        // road on its near (eastbound) car lane, so every turn off and back onto the main road is a right turn and no
        // car crosses the median. The side streets are one way, alternating from west to east: in (southbound) and
        // out (northbound), except R0, which is southbound too so the plank traffic drives on into the neighbourhood
        // (StreetTraffic.SideStreetIsSouthbound). Each pair: in from the main road, back to a cross street, east along
        // it to the next out street and back to the main road.
        sideStreetTags.Sort((a, b) => a.x.CompareTo(b.x));
        float y = g + 0.02f;
        for (int i = 0; i + 1 < sideStreetTags.Count; i += 2)
        {
            float from = sideStreetTags[i].x, to = StreetTraffic.NextNorthboundStreet(from, sideStreetXs);
            if (float.IsNaN(to)) continue;
            var routes = new List<Vector3[]>();
            foreach (float c in crossStreets) routes.Add(LoopRoute(y, from, to, c));
            // Light traffic (user feedback 2026-12-07: no need for heavy traffic).
            CreateTraffic($"SideStreetTraffic_{sideStreetTags[i].tag}", Vector3.zero, 0f, length / 2f, 0f,
                3, carColors, false, 10f, 18f, 2, routes: routes);
        }
        float outermost = sideStreetTags[sideStreetTags.Count - 1].x;
        foreach (float c in crossStreets)
        {
            CreateTraffic($"CrossStreetTraffic{c}", Vector3.zero, 0f, rowsOuter, SideStreetLane, 2, carColors, false, 15f, 25f, 1,
                routes: new List<Vector3[]> { LoopRoute(y, -outermost, outermost, c) });
        }

        // Main road: sidewalk (open where each side street joins), four lanes with a median, sidewalk on the OSB side.
        // Trucks on the outer lanes.
        sideStreetXs.Sort();
        float sidewalkFrom = -MainRoadLength / 2f;
        int piece = 0;
        float nearWalkDepth = mainRoadNearEdge - NeighbourhoodFrontZ;
        float nearWalkZ = (NeighbourhoodFrontZ + mainRoadNearEdge) / 2f;
        foreach (float sx in sideStreetXs)
        {
            float to = sx - 3.5f;
            Box($"MainSidewalkNear{piece++}", hood, new Vector3((sidewalkFrom + to) / 2f, g + 0.05f, nearWalkZ), new Vector3(to - sidewalkFrom, 0.2f, nearWalkDepth), pavement);
            sidewalkFrom = sx + 3.5f;
        }
        float roadEnd = MainRoadLength / 2f;
        Box($"MainSidewalkNear{piece}", hood, new Vector3((sidewalkFrom + roadEnd) / 2f, g + 0.05f, nearWalkZ), new Vector3(roadEnd - sidewalkFrom, 0.2f, nearWalkDepth), pavement);
        Box("MainRoad", hood, new Vector3(0f, g - 0.03f, MainRoadZ), new Vector3(MainRoadLength, 0.1f, MainRoadWidth), asphalt);
        Box("MainSidewalkFar", hood, new Vector3(0f, g + 0.05f, MainRoadZ + roadHalf + 1.5f), new Vector3(MainRoadLength, 0.2f, 3f), pavement);
        // In pieces, so its low side faces can have a lightmap of more than a texel (LightmapScale): as one long box they
        // got 0.7 texel, and some bakes left the whole side black (2026-12-24). The sidewalks stay whole: the curbs draw
        // from the shared random stream once per sidewalk, and one more piece reshuffles the buildings.
        const int stripPieces = 8;
        float stripLength = MainRoadLength / stripPieces;
        for (int i = 0; i < stripPieces; i++)
        {
            float x = -MainRoadLength / 2f + (i + 0.5f) * stripLength;
            Box($"MainRoadMedian{i}", hood, new Vector3(x, g + 0.15f, MainRoadZ), new Vector3(stripLength, 0.3f, 1f), concrete);
        }
        CreateTraffic("MainRoadCars", new Vector3(0f, g + 0.05f, MainRoadZ), 0f, MainRoadEnd, MainRoadCarLane, 5, carColors, false, 5f, 10f, 3, oneWay: -1);
        // Trucks drive west only, on the far outer lane. The near outer lane (eastbound) is crossed by every car that
        // turns off the main road or comes out of a side street; a truck and a turning car blocked each other there
        // for good (review 2026-12-13). The film's scripted truck drives in the cars' lane for the same reason.
        CreateTraffic("MainRoadTrucks", new Vector3(0f, g + 0.05f, MainRoadZ), 0f, MainRoadEnd, 5.8f, 3, carColors, false, 10f, 18f, 2, truck: true, oneWay: -1);
    }

    /// <summary>A 2.5 m sidewalk along z from zFrom to zTo, left open over each (min, max) range in openings.</summary>
    static void SidewalkAlongZ(Transform parent, string name, float x, float y, float zFrom, float zTo, List<Vector2> openings, Material pavement)
    {
        openings.Sort((a, b) => a.x.CompareTo(b.x));
        float z = zFrom;
        int n = 0;
        foreach (var o in openings)
        {
            if (o.x > z) Box($"{name}{n++}", parent, new Vector3(x, y, (z + o.x) / 2f), new Vector3(2.5f, 0.2f, o.x - z), pavement);
            z = Mathf.Max(z, o.y);
        }
        if (zTo > z) Box($"{name}{n}", parent, new Vector3(x, y, (z + zTo) / 2f), new Vector3(2.5f, 0.2f, zTo - z), pavement);
    }

    /// <summary>
    /// Storeys of one block of flats (user, 2026-12-07): some 2, mostly 3, now and then 4 or 5.
    /// Weights 20 / 50 / 20 / 10 %.
    /// </summary>
    public static int FlatStoreys(System.Random rng)
    {
        double r = rng.NextDouble();
        if (r < 0.2) return 2;
        if (r < 0.7) return 3;
        if (r < 0.9) return 4;
        return 5;
    }

    /// <summary>A row of attached flats along z between zBack and zFront, broken by the cross streets.</summary>
    static void FlatsRow(Transform parent, System.Random rng, float g, float xCentre, float depth, float zBack, float zFront,
        float[] crossStreets, Material[] facades, Material roof, string name)
    {
        int n = 0;
        float z = zFront;
        // Attached blocks must read as separate buildings (user: two buildings' windows looked like one facade):
        // a neighbour never shares the facade colour or the storey count of the block before it. Adjusted after the
        // draws, so the shared random stream (and the rest of the layout) is unchanged.
        int previousFacade = -1, previousStoreys = -1;
        while (z > zBack)
        {
            float length = 10f + (float)rng.NextDouble() * 5f;
            float zEnd = Mathf.Max(zBack, z - length);
            // Leave a 13 m gap (street with sidewalks) at each cross street.
            foreach (float c in crossStreets)
            {
                if (z > c + 6.5f && zEnd < c + 6.5f) zEnd = c + 6.5f;
                if (z <= c + 6.5f && z > c - 6.5f) { z = c - 6.5f; zEnd = -1e9f; break; }
            }
            if (zEnd < -1e8f) { previousFacade = previousStoreys = -1; continue; }
            int storeys = FlatStoreys(rng);
            if (storeys == previousStoreys) storeys = storeys >= 5 ? 4 : storeys + 1;
            float height = storeys * 3f + (float)rng.NextDouble() * 0.8f;
            float zc = (z + zEnd) / 2f;
            float len = z - zEnd - 0.05f;
            int facadeIndex = rng.Next(facades.Length);
            if (facadeIndex == previousFacade) facadeIndex = (facadeIndex + 1) % facades.Length;
            var facade = facades[facadeIndex];
            previousFacade = facadeIndex;
            previousStoreys = storeys;
            var block = Box($"{name}_Flat{n}", parent, new Vector3(xCentre, g + height / 2f, zc), new Vector3(depth, height, len), facade);
            SiteDetails.Flats.Add(new SiteDetails.Flat { Bounds = block.GetComponent<Renderer>().bounds, Storeys = storeys, Facade = facade });
            // Hipped clay-tile roof with a 0.5 m overhang (apartments FACTS: hipped, overhang up to 1 m).
            MeshObject($"{name}_Flat{n}_Roof", parent, SiteDetails.HipRoof(depth + 1f, len + 1f, SiteDetails.RoofPitch),
                new Vector3(xCentre, g + height, zc), roof);
            n++;
            z = zEnd;
        }
    }

    static void SetupEnvironment()
    {
        RenderSettings.skybox = null;
        // Overcast: most light comes from the sky, so a strong gradient ambient; it is also the bake's environment.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.65f, 0.7f);
        RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.54f);
        RenderSettings.ambientGroundColor = new Color(0.28f, 0.28f, 0.27f);
        RenderSettings.subtractiveShadowColor = new Color(0.55f, 0.57f, 0.62f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.56f, 0.59f, 0.62f);
        // Light haze: the industrial zone ahead must stay readable (user feedback 2026-12-06); rain haze comes later.
        RenderSettings.fogStartDistance = 40f;
        RenderSettings.fogEndDistance = 420f;

        // Overcast: one soft directional light. Mixed (Subtractive): its shadows and bounce light are baked into
        // lightmaps for still geometry; moving things get its direct light in real time without shadows. No real-time
        // shadows anywhere (the URP asset has them off; Quest 2 budget). A wide shadow angle gives the soft
        // shadows of a cloudy sky.
        var light = new GameObject("OvercastLight").AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(0.9f, 0.9f, 0.92f);
        light.intensity = 0.75f;
        light.lightmapBakeType = LightmapBakeType.Mixed;
        light.shadows = LightShadows.Soft;
        light.shadowAngle = 12f;
        light.transform.rotation = Quaternion.Euler(55f, 30f, 0f);

        // Light probes for the moving things near the trainee: plank, boots, cars below, the preview worker.
        var probes = new GameObject("LightProbes").AddComponent<LightProbeGroup>();
        var positions = new List<Vector3>();
        float[] heights = { -8.6f, -6f, -3f, -0.5f, 0.6f, 2.2f };
        for (float x = -20f; x <= 20.1f; x += 4f)
            for (float z = -6f; z <= 14.1f; z += 2.5f)
                foreach (float y in heights) positions.Add(new Vector3(x, y, z));
        probes.probePositions = positions.ToArray();
    }

    static void BuildFrame(Transform parent, float zFront, float zBack, int floors, float height, Material slab, Material column, float width)
    {
        float columnX = width / 2f - 0.4f;
        float storey = height / floors;
        float depth = Mathf.Abs(zBack - zFront);
        float zCenter = (zFront + zBack) / 2f;
        for (int i = 0; i < floors; i++)
        {
            float top = -i * storey;
            Box($"Slab{i}", parent, new Vector3(0f, top - 0.125f, zCenter), new Vector3(width, 0.25f, depth), slab);
        }
        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = 0; iz <= 2; iz++)
            {
                // Inside the slab outline at both ends; from the ground up to the underside of the top slab.
                float inward = Mathf.Sign(zBack - zFront) * 0.2f;
                float z = Mathf.Lerp(zFront, zBack, iz / 2f) + (iz == 0 ? inward : iz == 2 ? -inward : 0f);
                const float topSlabUnderside = -0.25f;
                Box($"Column{ix}_{iz}", parent, new Vector3(ix * columnX, (-height + topSlabUnderside) / 2f, z),
                    // 0.42: 1 cm proud of the slab edges, the brick infill and the hoarding, whose faces were flush with
                    // the columns' and z-fought right under the plank (flicker audit 2026-12-10).
                    new Vector3(0.42f, height + topSlabUnderside, 0.42f), column);
            }
        }
    }

    /// <summary>
    /// The ground under the whole neighbourhood (700 m square, top at y), just below the street surfaces. Its centre is a
    /// 4 m grid: the vertigo stretch moves vertices (Vertigo.hlsl, `_VertigoArea` around the plank), and a plane with only
    /// four far corners never moved, so the stretched streets sank under it and the gap below the plank showed this
    /// unlit ground as a black hole (user report 2026-12-10). The outer ring closes on the grid's edge vertices (no
    /// T-junction cracks); it lies beyond the stretch area, so it never moves.
    /// </summary>
    static void GroundPlane(Transform parent, float y, float gap, Material material)
    {
        const float half = 350f, inner = 36f, cell = 4f;
        int n = Mathf.RoundToInt(2f * inner / cell);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        float cz = gap / 2f;   // the plank's centre, as the stretch area's
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
                vertices.Add(new Vector3(-inner + i * cell, y, cz - inner + j * cell));
        int At(int i, int j) => j * (n + 1) + i;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                triangles.AddRange(new[] { At(i, j), At(i, j + 1), At(i + 1, j + 1), At(i, j), At(i + 1, j + 1), At(i + 1, j) });
        // Outer corners, counter-clockwise seen from above: (-,-), (+,-), (+,+), (-,+).
        int c0 = vertices.Count;
        vertices.Add(new Vector3(-half, y, -half));
        vertices.Add(new Vector3(half, y, -half));
        vertices.Add(new Vector3(half, y, half));
        vertices.Add(new Vector3(-half, y, half));
        // Each side: the grid edge (n + 1 vertices, running counter-clockwise) fans to the side's two outer corners.
        var edges = new List<int>[4] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        for (int k = 0; k <= n; k++)
        {
            edges[0].Add(At(k, 0));         // south, west to east
            edges[1].Add(At(n, k));         // east, south to north
            edges[2].Add(At(n - k, n));     // north, east to west
            edges[3].Add(At(0, n - k));     // west, north to south
        }
        for (int side = 0; side < 4; side++)
        {
            int a = c0 + side, b = c0 + (side + 1) % 4;
            var e = edges[side];
            int mid = n / 2;
            for (int k = 0; k < n; k++)
                triangles.AddRange(new[] { e[k], e[k + 1], k < mid ? a : b });   // clockwise seen from above (Unity front face)
            triangles.AddRange(new[] { e[mid], b, a });
        }
        var mesh = new Mesh { name = "GroundPlane" };
        mesh.SetVertices(vertices);
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        foreach (var v in vertices) { uvs.Add(new Vector2(v.x + half, v.z + half)); normals.Add(Vector3.up); }
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        var go = new GameObject("Ground");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        if (ConfigureStatic(go, go.name, parent)) Unwrapping.GenerateSecondaryUVSet(mesh);
    }

    static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, Material material, bool world = true)
        => Shape(PrimitiveType.Cube, name, parent, position, size, material, world);

    static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 size, Material material, bool world = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, !world ? false : true);
        if (world) go.transform.position = position; else go.transform.localPosition = position;
        if (type == PrimitiveType.Cube && SiteLook.Textured)
        {
            // World-scale UVs: the mesh has the size, the transform stays unscaled.
            // Window facades (City*) get whole bays, so no cut window sits at a block's end wall.
            bool facade = material != null && material.name.StartsWith("City");
            // Paving and asphalt take world UVs so the pattern runs on across the joints between pieces.
            bool ground = material != null && (material.name == "Pavement" || material.name == "Asphalt")
                          && go.transform.rotation == Quaternion.identity;
            go.GetComponent<MeshFilter>().sharedMesh = SiteLook.BoxMesh(size, facade, ground ? go.transform.position : (Vector3?)null);
            go.transform.localScale = Vector3.one;
        }
        else
        {
            go.transform.localScale = size;
        }
        go.GetComponent<Renderer>().sharedMaterial = material;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        ConfigureStatic(go, name, parent);
        return go;
    }

    /// <summary>A Blender vehicle at its parent's origin, facing the parent's +z; moving, so lit by light probes.</summary>
    static Material carShadow;
    static Material groundShade;
    static Material buildingShade;

    /// <summary>Soft shade around a building's foot: a rounded rectangle, dark up to 80 % of the way out.</summary>
    internal static Material BuildingShadeMaterial()
    {
        if (buildingShade != null) return buildingShade;
        var texture = EffectTexture("BuildingShade", 64, 64, false, (u, v) =>
        {
            float dx = Mathf.Abs(u - 0.5f) * 2f, dy = Mathf.Abs(v - 0.5f) * 2f;
            float r = Mathf.Pow(Mathf.Pow(dx, 8f) + Mathf.Pow(dy, 8f), 0.125f);
            return new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.78f, 1f, r)));
        });
        buildingShade = EffectMaterial("BuildingShade", texture, new Color(0f, 0f, 0f, 0.6f), false, "WorkingAtHeight/Simple Lit Vertigo");
        return buildingShade;
    }

    /// <summary>Soft round shade for things that stand on the ground (trees, parked cars, lorries), see GroundShade.</summary>
    internal static Material GroundShadeMaterial()
    {
        if (groundShade != null) return groundShade;
        var texture = EffectTexture("GroundShade", 64, 64, false, (u, v) =>
        {
            float d = new Vector2(u * 2f - 1f, v * 2f - 1f).magnitude;
            return new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - d)));
        });
        groundShade = EffectMaterial("GroundShade", texture, new Color(0f, 0f, 0f, 0.85f), false, "WorkingAtHeight/Simple Lit Vertigo");
        return groundShade;
    }

    /// <summary>
    /// A soft dark patch under a moving car (audit 2026-12-09: the traffic floated on the wet street; baked light has
    /// no moving shadows). On the site shader, so the vertigo effect moves it with the car; one quad, no shadow map.
    /// </summary>
    static void CarShadow(Transform car, Bounds body)
    {
        if (carShadow == null)
        {
            var texture = EffectTexture("CarShadow", 32, 64, false, (u, v) =>
            {
                float dx = Mathf.Abs(u - 0.5f) * 2f, dy = Mathf.Abs(v - 0.5f) * 2f;
                float r = Mathf.Pow(Mathf.Pow(dx, 4f) + Mathf.Pow(dy, 4f), 0.25f);
                return new Color(0f, 0f, 0f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, r)));
            });
            carShadow = EffectMaterial("CarShadow", texture, new Color(0f, 0f, 0f, 0.6f), false, "WorkingAtHeight/Simple Lit Vertigo");
        }
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(quad.GetComponent<Collider>());
        quad.name = "Shadow";
        quad.transform.SetParent(car, false);
        quad.transform.localPosition = new Vector3(body.center.x, 0.03f, body.center.z);
        quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        quad.transform.localScale = new Vector3(body.size.x * 1.1f, body.size.z * 1.06f, 1f);
        var renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = carShadow;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(quad, 0);
    }

    /// <summary>
    /// A moving vehicle's renderers under its root: near ones with turning wheels when the model has a wheeled version
    /// (VehicleKit.Wheels: the body plus one child per axle, pivot on the axle, the same material, and a WheelSpin on
    /// the root), else one mesh. Far ones keep the single LOD1 mesh, mainly for cost: every far pooled car (main road,
    /// side and cross streets; the cross streets use LOD2) would add two renderers. They pass 15 m from the eye at the nearest (the side streets
    /// beside the plank) and mostly 30 m and more; the v6 LOD1 rims are flat discs, the v7 ones show their painted
    /// spokes standing still (a 0.6 m wheel is about 2 degrees across at 15 m).
    /// </summary>
    static GameObject MovingVehicle(Transform root, string model, bool far = false)
    {
        if (far || !VehicleKit.HasWheels(model)) return VehicleObject("Body", root, model, far);
        var body = new GameObject("Body");
        body.transform.SetParent(root, false);
        body.AddComponent<MeshFilter>().sharedMesh = VehicleKit.WheeledBody(model);
        var material = VehicleKit.Material(model);
        body.AddComponent<MeshRenderer>().sharedMaterial = material;
        ConfigureStatic(body, "Body", root);
        var axles = VehicleKit.Wheels(model);
        var transforms = new Transform[axles.Count];
        var radii = new float[axles.Count];
        int spokes = 0;
        for (int i = 0; i < axles.Count; i++)
        {
            var go = new GameObject(axles[i].MeshName);
            go.transform.SetParent(root, false);
            go.transform.localPosition = axles[i].Centre;
            go.AddComponent<MeshFilter>().sharedMesh = axles[i].Mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            // Light probes sampled at the vehicle's origin (the body's own sample is its bounds centre, 0.6-1.6 m higher;
            // the difference is small at street level), one point per axle-pair instead of one per wheel mesh.
            renderer.probeAnchor = body.transform;
            ConfigureStatic(go, go.name, root);
            transforms[i] = go.transform;
            radii[i] = axles[i].RollingRadius;
            spokes = Mathf.Max(spokes, axles[i].Spokes);
        }
        root.gameObject.AddComponent<WheelSpin>().Configure(transforms, radii, spokes);
        return body;
    }

    static GameObject VehicleObject(string name, Transform parent, string model, bool far = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = far ? VehicleKit.FarMesh(model) : VehicleKit.Mesh(model);
        go.AddComponent<MeshRenderer>().sharedMaterial = VehicleKit.Material(model);
        ConfigureStatic(go, name, parent);
        return go;
    }

    [System.Serializable]
    class BackdropWrap { public float uForward; public float sign; public float latMin; public float latMax; public float eye; }

    /// <summary>
    /// The far backdrop (Tools/Blender/backdrop.py, D-009): a 360 degree strip of hills, apartment blocks and minarets
    /// rendered in Blender, on an inward-facing cylinder of 300 m radius around the trainee. Inside the far clip and the
    /// fog end, so the scene's fog hazes it like everything else; site shader, so the vertigo stretch moves it with the
    /// ground. Emission only: the bake and the scene lights leave it alone.
    /// </summary>
    static void BuildBackdrop()
    {
        const string texPath = "Assets/Materials/Site/Generated/Backdrop.png";
        const string wrapPath = "Assets/Materials/Site/Generated/Backdrop.json";
        if (!SiteLook.Textured || !File.Exists(texPath) || !File.Exists(wrapPath)) return;
        var wrap = JsonUtility.FromJson<BackdropWrap>(File.ReadAllText(wrapPath));
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        var android = importer.GetPlatformTextureSettings("Android");
        if (importer.maxTextureSize != 4096 || !android.overridden || android.maxTextureSize != 4096)
        {
            importer.maxTextureSize = 4096;
            importer.mipmapEnabled = true;
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            android.overridden = true;
            android.maxTextureSize = 4096;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
        var material = Mat("Backdrop", new Color(0.08f, 0.08f, 0.08f), 0f);
        var strip = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        // The sky in the strip is cut out: alpha clip on the base map, so the skyline is the edge.
        material.SetTexture("_BaseMap", strip);
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        material.EnableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        material.SetTexture("_EmissionMap", strip);
        material.SetColor("_EmissionColor", Color.white);
        material.EnableKeyword("_EMISSION");
        material.SetFloat("_SpecularHighlights", 0f);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        EditorUtility.SetDirty(material);

        const float radius = 300f;
        const int segments = 128;
        float eyeY = wrap.eye - settings.slabHeight;   // the strip was rendered from the trainee's eye
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float a = t * 2f * Mathf.PI;          // from +Z towards +X
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            float u = wrap.uForward + wrap.sign * t;
            foreach (var (lat, vv) in new[] { (wrap.latMin, 0f), (wrap.latMax, 1f) })
            {
                v.Add(dir * radius + Vector3.up * (eyeY + radius * Mathf.Tan(lat * Mathf.Deg2Rad)));
                uv.Add(new Vector2(u, vv));
            }
        }
        for (int i = 0; i < segments; i++)
        {
            int b0 = i * 2, b1 = b0 + 2;
            // Wound to face the centre.
            tris.AddRange(new[] { b0, b0 + 1, b1, b1, b0 + 1, b1 + 1 });
        }
        var mesh = new Mesh { name = "Backdrop" };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        // Normals must point inward; flip the winding if they came out facing away.
        if (Vector3.Dot(mesh.normals[0], -v[0].normalized) < 0f)
        {
            for (int i = 0; i < tris.Count; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
        }
        mesh.RecalculateBounds();
        string meshPath = "Assets/Materials/Site/Generated/BackdropMesh.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);
        var go = new GameObject("Backdrop");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(go, 0);
    }

    const bool CloudSky = true;   // false: the plain fog-coloured sky of before 2026-12-24, if the headset cannot afford the dome

    /// <summary>
    /// The rain clouds: a dome behind the backdrop that multiplies the camera's background colour (Sky Clouds shader),
    /// a little lighter towards the horizon and darker overhead.
    /// </summary>
    static void BuildSky()
    {
        if (!SiteLook.Textured) return;
        const string shaderName = "WorkingAtHeight/Sky Clouds";
        const float radius = 330f;   // behind the 300 m backdrop, inside the 450 m far plane
        const int segments = 32;
        float[] elevations = { -3f, 3f, 8f, 13f, 19f, 27f, 38f, 53f, 70f, 90f };
        var brightness = new AnimationCurve(new Keyframe(-3f, 1.05f), new Keyframe(4f, 1.06f), new Keyframe(14f, 1.02f), new Keyframe(40f, 0.92f), new Keyframe(90f, 0.84f));
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var colours = new List<Color>();
        var tris = new List<int>();
        foreach (float elevation in elevations)
        {
            for (int i = 0; i <= segments; i++)
            {
                float a = i * 2f * Mathf.PI / segments, e = elevation * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
                v.Add(dir * radius);
                // A flat cloud layer seen from below: closer together towards the horizon.
                uv.Add(new Vector2(dir.x, dir.z) / (Mathf.Max(0f, dir.y) + 0.22f));
                colours.Add(new Color(brightness.Evaluate(elevation) * 0.5f, 0f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 16f, elevation))));
            }
        }
        int row = segments + 1;
        for (int e = 0; e < elevations.Length - 1; e++)
            for (int i = 0; i < segments; i++)
            {
                int b = e * row + i;
                tris.AddRange(new[] { b, b + row, b + 1, b + 1, b + row, b + row + 1 });
            }
        var mesh = new Mesh { name = "SkyDome" };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetColors(colours);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        const string meshPath = "Assets/Materials/Site/Generated/SkyDomeMesh.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        const string materialPath = "Assets/Materials/Site/SkyClouds.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find(shaderName));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.shader = Shader.Find(shaderName);
        material.SetTexture("_BaseMap", SiteTextures.Get("clouds"));
        material.SetTextureScale("_BaseMap", new Vector2(0.4f, 0.4f));
        material.SetFloat("_Contrast", 0.22f);   // [test]
        EditorUtility.SetDirty(material);

        var go = new GameObject("SkyClouds");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(go, 0);
    }

    /// <summary>A part of a Blender person at a local position under parent; moving, so lit by light probes.</summary>
    static GameObject PersonPart(string name, Transform parent, string model, Vector3 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.AddComponent<MeshFilter>().sharedMesh = PeopleKit.Mesh(model);
        go.AddComponent<MeshRenderer>().sharedMaterial = PeopleKit.Material();
        ConfigureStatic(go, name, parent);
        return go;
    }

    /// <summary>A renderer for a generated mesh, placed like Shape places a box.</summary>
    static GameObject MeshObject(string name, Transform parent, Mesh mesh, Vector3 position, Material material)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, true);
        go.transform.position = position;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        ConfigureStatic(go, name, parent);
        return go;
    }

    /// <summary>
    /// Static and lightmap flags for a renderer under parent. Returns true if it is lightmapped (needs lightmap UVs).
    /// </summary>
    internal static bool ConfigureStatic(GameObject go, string name, Transform parent)
    {
        // Only the distant surroundings are static. Everything near moves later: the boots follow the head,
        // the plank sways (DESIGN 13.3), everything below the slab stretches in the vertigo effect (DESIGN 12.6).
        // Cars are never under Surroundings: their roads are separate objects.
        bool isStatic = IsUnderSurroundings(parent);
        var flags = isStatic ? StaticEditorFlags.BatchingStatic : 0;
        // Baked lighting: everything that stands still gets lightmaps (the near frames and the street too: the
        // vertigo effect will stretch them, the baked light simply goes along). Plank, boots and cars use light probes.
        float lightmapScale = LightmapScale(name, parent);
        // The inner sidewalks of the two side streets beside the plank meet the plank street's own sidewalks: the same
        // lightmap density on both, or the joint shows as a step in brightness (user feedback 2026-12-10).
        if (lightmapScale > 0f && name.StartsWith("SideWalk") && Mathf.Abs(go.transform.position.x) < RowHalf + 3f)
            lightmapScale = LightmapScale("Sidewalk", GameObject.Find("Street")?.transform);
        if (lightmapScale > 0f)
        {
            flags |= StaticEditorFlags.ContributeGI;
            var so = new SerializedObject(go.GetComponent<MeshRenderer>());
            so.FindProperty("m_ScaleInLightmap").floatValue = lightmapScale;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        GameObjectUtility.SetStaticEditorFlags(go, flags);
        return lightmapScale > 0f;
    }

    /// <summary>Lightmap texel scale for a renderer, or 0 if it moves and is lit by probes instead.</summary>
    static float LightmapScale(string name, Transform parent)
    {
        if (name == "Ground") return 0.1f;   // 0.8 texels/m: coarse, but fine enough under the open frames
        if (name.StartsWith("GroundShades")) return 0f;   // painted shade, black: no light reaches it either way
        // Manhole covers are 0.7 m: at the street's density they get one texel, dark from the road under them.
        if (name.StartsWith("StreetIron")) return 1.5f;
        if (name.StartsWith("MainRoadMedian")) return 1.25f;
        // Leaf cards (alpha clipped) are lit by light probes: a lightmap would bake each card as a solid square.
        if (name.StartsWith("Trees_TreesAtlas")) return 0f;
        for (var t = parent; t != null; t = t.parent)
        {
            if (t.name == "NearBuilding" || t.name == "OppositeBuilding" || t.name == "Street") return 1f;
            if (t.name == "IndustrialZone") return 0.1f;
            if (t.name == "Surroundings") return 0.3f;
            if (t.name == "Bedroom") return 3f;   // 24 texels/m: a sharp stripe of light through the curtain gap
            if (t.GetComponent<StreetTraffic>() != null) return 0f;
        }
        return 0f;
    }

    static bool IsUnderSurroundings(Transform t)
    {
        for (; t != null; t = t.parent)
        {
            if (t.name == "Surroundings" || t.name == "Bedroom") return true;
        }
        return false;
    }

    static Mesh LoadModelMesh(string path)
    {
        if (!SiteLook.Textured || !File.Exists(path)) return null;
        AssetDatabase.ImportAsset(path);
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is Mesh m) return m;
        return null;
    }

    /// <summary>A child with a mesh and its materials (one per sub-mesh, in order), no collider, no shadows.</summary>
    static GameObject MeshPart(string name, Transform parent, Mesh mesh, Vector3 localPosition, params Material[] materials)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        var slots = new Material[mesh.subMeshCount];
        for (int i = 0; i < slots.Length; i++) slots[i] = materials[Mathf.Min(i, materials.Length - 1)];
        renderer.sharedMaterials = slots;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    static Material Mat(string name, Color color, float smoothness = 0.15f) => SiteLook.Mat(name, color, smoothness);

    static PrototypeSettings LoadOrCreateSettings()
    {
        var asset = AssetDatabase.LoadAssetAtPath<PrototypeSettings>(SettingsPath);
        if (asset != null) return asset;
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
        asset = ScriptableObject.CreateInstance<PrototypeSettings>();
        AssetDatabase.CreateAsset(asset, SettingsPath);
        return asset;
    }

    static Transform FindChild(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == name) return t;
        }
        Debug.LogError($"[SiteGreybox] Child {name} not found under {root.name}.");
        return null;
    }

    static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null) { Debug.LogError($"[SiteGreybox] {target.GetType().Name}.{field} not found."); return; }
        prop.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetFloat(Object target, string field, float value)
    {
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null) { Debug.LogError($"[SiteGreybox] {target.GetType().Name}.{field} not found."); return; }
        prop.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetInt(Object target, string field, int value)
    {
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null) { Debug.LogError($"[SiteGreybox] {target.GetType().Name}.{field} not found."); return; }
        prop.intValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetList(Object target, string field, System.Collections.Generic.List<Transform> values)
    {
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        prop.arraySize = values.Count;
        for (int i = 0; i < values.Count; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
