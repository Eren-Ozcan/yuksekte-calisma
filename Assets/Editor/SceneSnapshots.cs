// Renders the grey-box site from fixed viewpoints to PNG files, so the scene can be checked without a headset.
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod SceneSnapshots.Run -logFile <file>
// Output: Logs/snapshots/*.png (ignored by git).
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SceneSnapshots
{
    const string OutputFolder = "Logs/snapshots";
    const float EyeHeight = 1.65f;

    public static void Run()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutputFolder);
        // Put cars on the roads as they would be a few seconds into play (Start does not run in the editor).
        Random.InitState(3);
        Random.InitState(1234);   // the same traffic in every run, so the car shots are comparable
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();

        // The first render after opening can use shaders that are still compiling; render once and discard it.
        Shoot("00_warmup_discard", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(5f, 0f, 0f));

        // z = -0.6 is the start spot; s = z here because the slab edge is at z = 0.
        Shoot("01_start_ahead", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(5f, 0f, 0f));
        Shoot("02_start_down_at_edge", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(50f, 0f, 0f));
        Shoot("03_s0.5_down", new Vector3(0f, EyeHeight, 0.5f), Quaternion.Euler(70f, 0f, 0f));
        Shoot("04_s1.5_down", new Vector3(0f, EyeHeight, 1.5f), Quaternion.Euler(80f, 10f, 0f));
        Shoot("05_s1.5_side", new Vector3(0f, EyeHeight, 1.5f), Quaternion.Euler(35f, 90f, 0f));
        Shoot("06_behind_city", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(0f, 180f, 0f));
        Shoot("07_overview", new Vector3(14f, 6f, -10f), Quaternion.LookRotation(new Vector3(-14f, -9f, 12f)));
        Shoot("08_osb_ahead_at_s1.5", new Vector3(0f, EyeHeight, 1.5f), Quaternion.Euler(12f, 0f, 0f));
        Shoot("09_city_from_back_edge", new Vector3(0f, EyeHeight, -11f), Quaternion.Euler(25f, 180f, 0f));
        Shoot("10_street_left_from_edge", new Vector3(0f, EyeHeight, -0.2f), Quaternion.Euler(35f, -60f, 0f));
        // Street level (the street is at y = -9), for checking people, shopfronts and shutters up close.
        Shoot("13_street_people_left", new Vector3(-2f, -7.4f, 2f), Quaternion.LookRotation(new Vector3(-10f, -1.2f, 3f)));
        Shoot("14_street_people_right", new Vector3(2f, -7.4f, 2f), Quaternion.LookRotation(new Vector3(10f, -1.2f, 3f)));
        // Orthographic plan and section, to compare with the sketches. Plan: ahead (+z) is up in the image.
        Shoot("11_plan_top", new Vector3(0f, 150f, 30f), Quaternion.Euler(90f, 0f, 0f), orthoSize: 135f);
        // Section seen from the side (from x = 10 looking towards -x): ahead (+z) is to the right.
        // Starting at x = 10 leaves out everything nearer the camera, so the cut runs just beside the plank.
        Shoot("12_section_side", new Vector3(10f, 12f, 45f), Quaternion.Euler(0f, -90f, 0f), orthoSize: 42f);
        FilmMoments();
        WheelFrames();
        Debug.Log("[Snapshots] Done: " + Path.GetFullPath(OutputFolder));
    }

    /// <summary>Only the turning-wheel frames: -executeMethod SceneSnapshots.RunWheels (scene not saved).</summary>
    public static void RunWheels()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutputFolder);
        Random.InitState(1234);
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();
        Shoot("00_warmup_discard", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(5f, 0f, 0f));
        WheelFrames();
    }

    /// <summary>
    /// One plank-street car driven on by three frames at 72 fps and 9 m/s (12.5 cm a frame), its wheels turned by its
    /// own WheelSpin as in play: wheels_0 .. wheels_2, the camera beside the front wheel moving with the car. 23.5
    /// degrees a frame, under half the five-spoke period, so the turn reads one way.
    /// </summary>
    static void WheelFrames()
    {
        WheelSpin target = null;
        foreach (var spin in Object.FindObjectsByType<WheelSpin>(FindObjectsSortMode.None))
            if (spin.gameObject.activeInHierarchy && spin.GetComponentInParent<StreetTraffic>() != null) { target = spin; break; }
        if (target == null) { Debug.LogWarning("[Snapshots] No moving car with WheelSpin for the wheel frames."); return; }
        var car = target.transform;
        Vector3 savedPosition = car.position;
        Quaternion savedRotation = car.rotation;
        target.Advance();
        const float step = 9f / 72f;
        for (int frame = 0; frame < 3; frame++)
        {
            if (frame > 0)
            {
                car.position += car.forward * step;
                target.Advance();
            }
            Vector3 wheel = target.Wheel(0).position;
            Vector3 from = wheel + car.right * 2.2f + car.forward * 0.5f + Vector3.up * 0.35f;
            Shoot($"wheels_{frame}", from, Quaternion.LookRotation(wheel - from));
            Debug.Log($"[Snapshots] wheels_{frame}: {HierarchyPath(car)} front axle at {target.Angle(0):0.0} deg, rear {target.Angle(1):0.0} deg, " +
                      $"rolling radius {target.Radius(0):0.000} m");
        }
        car.SetPositionAndRotation(savedPosition, savedRotation);
        for (int i = 0; i < target.Count; i++) target.Wheel(i).localRotation = Quaternion.identity;
    }

    /// <summary>
    /// Moments of the film that the static views cannot show (DESIGN 14): the intro's distant flash in the fog, the
    /// voices fog around the plank, and the bedroom (its glows at full: the state after `nightmare`). The scene's
    /// fog and flash are set for the shot and restored after.
    /// </summary>
    static void FilmMoments()
    {
        var settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        if (settings == null) { Debug.LogError("[Snapshots] PrototypeSettings missing"); return; }
        float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
        Color fogColour = RenderSettings.fogColor;
        try
        {
            // Intro, at the peak of the distant flash: the haze glows, the surfaces barely change.
            Shader.SetGlobalFloat(SceneEffects.FlashId, settings.lightningStrength * settings.introFlashSurface);
            RenderSettings.fogColor = fogColour + new Color(settings.lightningFogGlow, settings.lightningFogGlow, settings.lightningFogGlow * 1.08f, 0f);
            Shoot("15_intro_flash_ahead", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(5f, 0f, 0f));
            Shader.SetGlobalFloat(SceneEffects.FlashId, 0f);
            RenderSettings.fogColor = fogColour;

            // Voices: the fog fully closed in, seen from the plank at s = 0.5 (the trainee's spot during the voices).
            RenderSettings.fogStartDistance = settings.voicesFogStart;
            RenderSettings.fogEndDistance = settings.voicesFogEnd;
            Shoot("16_voices_fog_ahead", new Vector3(0f, EyeHeight, 0.5f), Quaternion.Euler(8f, 0f, 0f));
            Shoot("16_voices_fog_down", new Vector3(0f, EyeHeight, 0.5f), Quaternion.Euler(55f, 0f, 0f));
            Shoot("16_voices_fog_side", new Vector3(0f, EyeHeight, 0.5f), Quaternion.Euler(30f, 70f, 0f));
            Shoot("16_voices_fog_behind", new Vector3(0f, EyeHeight, 0.5f), Quaternion.Euler(5f, 180f, 0f));
        }
        finally
        {
            Shader.SetGlobalFloat(SceneEffects.FlashId, 0f);
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            RenderSettings.fogColor = fogColour;
        }

        // Bedroom, from the trainee's eye sitting up in bed (DESIGN 6.4, 12.7).
        var bedSpot = GameObject.Find("BedSpot");
        if (bedSpot == null) { Debug.LogError("[Snapshots] BedSpot missing"); return; }
        Vector3 eye = bedSpot.transform.position + Vector3.up * settings.bedHeadAboveMattress;
        // The main check: ahead over the duvet on the legs, with the door, the chair and the curtain gap in view.
        Shoot("17_bedroom_ahead", eye, Quaternion.Euler(16f, 8f, 0f));
        Shoot("17_bedroom_up", eye, Quaternion.Euler(-75f, 0f, 0f));
        Shoot("17_bedroom_window", eye, Quaternion.Euler(-4f, 40f, 0f));
        Shoot("17_bedroom_door", eye, Quaternion.Euler(-2f, -18f, 0f));
        Shoot("17_bedroom_clock", eye, Quaternion.Euler(42f, 110f, 0f));
        // The morning beam from the bed (looking right, towards the window end of the room) and the rain in the gap.
        Shoot("17_bedroom_beam", eye, Quaternion.Euler(18f, 60f, 0f));
        var bedroom = GameObject.Find("Bedroom");
        if (bedroom != null)
        {
            Vector3 room = bedroom.transform.position;
            // Close on the curtain gap (window centre on the right wall's inner face: room origin + (2.1, 1.6, 0.25)).
            Vector3 gap = room + new Vector3(2.1f, 1.6f, 0.25f);
            Vector3 from = gap + new Vector3(-0.9f, -0.05f, -0.55f);
            Shoot("17_bedroom_gap_rain", from, Quaternion.LookRotation(gap - from));
            // The whole room from the corner beside the door, and the door close up from inside the room.
            Vector3 corner = room + new Vector3(-0.3f, 2.1f, 2.15f);   // beside the door, clear of its leaf and the wardrobe
            Shoot("17_bedroom_overview", corner, Quaternion.LookRotation(room + new Vector3(0.3f, 0.4f, -1.2f) - corner));
            Vector3 doorAt = room + new Vector3(-1.0f, 1.1f, 2.3f);
            Vector3 doorFrom = room + new Vector3(0.1f, 1.45f, 0.7f);
            Shoot("17_bedroom_door_close", doorFrom, Quaternion.LookRotation(doorAt - doorFrom));
        }
        var clock = GameObject.Find("AlarmClock") ?? GameObject.Find("ClockPlaceholder");
        if (clock != null)
        {
            Vector3 c = clock.transform.position + Vector3.up * 0.04f;
            Shoot("17_bedroom_clock_close", c + clock.transform.forward * 0.45f + Vector3.up * 0.15f,
                Quaternion.LookRotation(c - (c + clock.transform.forward * 0.45f + Vector3.up * 0.15f)));
        }
        // The chair with the work clothes and the helmet, from the bed and from close by.
        var chair = GameObject.Find("WorkClothesChairAnchor");
        if (chair != null)
        {
            Vector3 c = chair.transform.position + Vector3.up * 0.55f;
            Shoot("17_bedroom_chair", eye, Quaternion.LookRotation(c - eye));
            Vector3 from = c + chair.transform.forward * 1.1f + chair.transform.right * 0.4f + Vector3.up * 0.45f;
            Shoot("17_bedroom_chair_close", from, Quaternion.LookRotation(c - from));
        }

        // The seagull on the slab edge, from the start spot looking left and down, and from close by.
        var gull = GameObject.Find("Seagull");
        if (gull != null)
        {
            Shoot("18_seagull_from_start", new Vector3(0f, EyeHeight, -0.6f), Quaternion.LookRotation(gull.transform.position + Vector3.up * 0.2f - new Vector3(0f, EyeHeight, -0.6f)));
            Vector3 g = gull.transform.position + Vector3.up * 0.2f;
            Shoot("18_seagull_close", g + new Vector3(0.7f, 0.25f, 0.5f), Quaternion.LookRotation(g - (g + new Vector3(0.7f, 0.25f, 0.5f))));
            // Mid-flight, 1.6 s after take-off (wings mid-beat), seen from the start spot and from beside it.
            var seagull = gull.GetComponent<Seagull>();
            if (seagull != null)
            {
                seagull.TakeOff();
                for (int i = 0; i < 16; i++) seagull.Step(0.1f);
                Vector3 bird = gull.transform.position;
                Vector3 eyeAtStart = new Vector3(0f, EyeHeight, -0.6f);
                Shoot("18_seagull_midflight", eyeAtStart, Quaternion.LookRotation(bird - eyeAtStart));
                Vector3 beside = bird + new Vector3(1.6f, 0.4f, -1.2f);
                Shoot("18_seagull_midflight_close", beside, Quaternion.LookRotation(bird - beside));
                seagull.ResetBird();
            }
        }

        // DESIGN 14 slab props from the start spot: down left (helmet, bucket, trowel, wheelbarrow, the plastic sheet on
        // the starters), down right (hazard tape at the plank start, hammer, shovel, mixer), and the tarp behind.
        Vector3 start = new Vector3(0f, EyeHeight, -0.6f);
        Shoot("20_site_props_left", start, Quaternion.Euler(38f, -65f, 0f));
        Shoot("20_site_props_right", start, Quaternion.Euler(38f, 65f, 0f));
        Shoot("20_site_props_behind", start, Quaternion.Euler(12f, 180f, 0f));
        // Model pass 2026-12-23: the helmet close up (SiteDetails puts it at (-1.75, 0, -1.4) on the slab), the street
        // trees from the start spot (neighbourhood curb at z = 13.3, |x| >= 9, bases 8.85 m below the slab) and one at street level.
        Vector3 helmet = new Vector3(-1.75f, 0.1f, -1.4f), helmetFrom = helmet + new Vector3(0.55f, 0.45f, 0.5f);
        Shoot("22_helmet_close", helmetFrom, Quaternion.LookRotation(helmet - helmetFrom));
        Shoot("22_street_trees_from_start", start, Quaternion.Euler(26f, -42f, 0f));
        Vector3 curb = new Vector3(-30f, -5.5f, 13.3f), curbFrom = new Vector3(-9f, -7.4f, 16.5f);   // from the main road along the curb row
        Shoot("22_street_trees_street_level", curbFrom, Quaternion.LookRotation(curb - curbFrom));
        // The harness on its pallet stack (DESIGN 5, package 8): the start view turned right and down, a close one, and
        // the start view at the peak of the `harness` lightning flash.
        var harness = GameObject.Find("Harness");
        if (harness != null)
        {
            Vector3 h = harness.transform.position;
            Shoot("21_harness_start_right", start, Quaternion.Euler(35f, 60f, 0f));
            Vector3 near = h + new Vector3(-0.55f, 0.45f, 0.35f);
            Shoot("21_harness_close", near, Quaternion.LookRotation(h + new Vector3(0f, -0.05f, 0f) - near));
            var flashSettings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
            Shader.SetGlobalFloat(SceneEffects.FlashId, flashSettings != null ? flashSettings.lightningStrength : 1.2f);
            Shoot("21_harness_flash", start, Quaternion.Euler(35f, 60f, 0f));
            Shader.SetGlobalFloat(SceneEffects.FlashId, 0f);
            Debug.Log($"[Snapshots] Harness at {h}, {Vector3.Distance(h, start):0.00} m from the eye at the start spot");
        }
        else Debug.LogWarning("[Snapshots] No Harness in the scene.");
        Shoot("20_site_props_tape_close", new Vector3(0.6f, 1.2f, -0.9f), Quaternion.LookRotation(new Vector3(1.7f, 0.5f, -0.3f) - new Vector3(0.6f, 1.2f, -0.9f)));

        // Vehicles: the nearest full-detail car on the street (scale, facing, pivot on the road, glass), and a wide
        // street view along the main road below the plank.
        MeshRenderer nearestCar = null;
        float best = float.MaxValue;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (r.name != "Body" || !r.gameObject.activeInHierarchy || r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("Vehicle")) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.triangles.Length / 3 < 1500) continue;   // near version only
            float dist = new Vector2(r.transform.position.x, r.transform.position.z - 8f).magnitude;
            if (dist < best) { best = dist; nearestCar = r; }
        }
        if (nearestCar != null)
        {
            var car = nearestCar.transform;
            // What stands within reach of the car at this moment (traffic and parked footprints), for overlap checks.
            var reach = nearestCar.bounds;
            reach.Expand(new Vector3(3f, 0f, 3f));
            Debug.Log($"[Snapshots] 19_car_close target {HierarchyPath(car)} at {car.position} yaw {car.eulerAngles.y:0}, bounds {nearestCar.bounds.min} .. {nearestCar.bounds.max}");
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r != nearestCar && r.name == "Body" && r.gameObject.activeInHierarchy && r.bounds.Intersects(reach))
                    Debug.Log($"[Snapshots]   near it: {HierarchyPath(r.transform)} at {r.transform.position} yaw {r.transform.eulerAngles.y:0}, bounds {r.bounds.min} .. {r.bounds.max}");
            var spots = GameObject.Find("ParkedCarSpots");
            if (spots != null)
                foreach (Transform spot in spots.transform)
                    if (Vector3.Distance(spot.position, car.position) < 8f)
                        Debug.Log($"[Snapshots]   parked footprint at {spot.position} yaw {spot.eulerAngles.y:0} size {spot.localScale}");
            Vector3 c = car.position + Vector3.up * 0.8f;
            Vector3 from = c + car.right * 3.6f + car.forward * 2.2f + Vector3.up * 0.7f;
            Shoot("19_car_close", from, Quaternion.LookRotation(c - from));
            // The rear close up: lights, plate, bumper (vehicles v6 has new rears).
            Vector3 rear = car.position + Vector3.up * 0.7f - car.forward * 1.6f;
            Vector3 rearFrom = rear - car.forward * 2.6f + car.right * 1.0f + Vector3.up * 0.5f;
            Shoot("19_car_rear_close", rearFrom, Quaternion.LookRotation(rear - rearFrom));
        }
        Shoot("19_street_wide", new Vector3(-30f, -4f, 22f), Quaternion.LookRotation(new Vector3(1f, -0.14f, 0f)));

        // The wristwatch, staged as on a left wrist held up to the face (in the headset it follows the tracked hand).
        var watch = GameObject.Find("Wristwatch");
        if (watch != null)
        {
            var t = watch.transform;
            Vector3 savedPosition = t.position;
            Quaternion savedRotation = t.rotation;
            // Saved hidden (no wrist in the editor); shown only for this staged shot.
            var model = t.Find("Model");
            bool wasShown = model != null && model.gameObject.activeSelf;
            if (model != null) model.gameObject.SetActive(true);
            Vector3 eyeAtStart = new Vector3(0f, EyeHeight, -0.6f);
            // Forearm across the body pointing right, back of the wrist turned up towards the eyes.
            Vector3 at = eyeAtStart + new Vector3(-0.05f, -0.28f, 0.3f);
            Vector3 dorsal = (eyeAtStart - at).normalized;
            Vector3 fingers = Vector3.ProjectOnPlane(Vector3.right, dorsal).normalized;
            t.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.Cross(fingers, dorsal), dorsal));
            Shoot("18_watch_on_wrist", eyeAtStart, Quaternion.LookRotation(at - eyeAtStart));
            t.SetPositionAndRotation(savedPosition, savedRotation);
            if (model != null) model.gameObject.SetActive(wasShown);
        }
        BodyViews();
    }

    /// <summary>
    /// The trainee's own body from the eye (slice 3, W2): the gloves on the held controllers, the jacket sleeves from the
    /// shoulders, the torso and the boots on the plank at s = 0.5, the head pitched 45, 70 and 88 degrees down about its neck,
    /// the controllers held forward and low (as in Tools/Blender/gloves.py's previews); and a glance at the watch on the
    /// raised left glove. Staged with ControllerHands.ControllerOverride, the body posed by FeetStandIn.Follow (no
    /// LateUpdate in the editor); everything is put back afterwards.
    /// </summary>
    static void BodyViews()
    {
        if (Only != null && System.Array.FindIndex(Only, o => "22_eye_".StartsWith(o) || o.StartsWith("22_") || o.StartsWith("23_")) < 0) return;
        var feet = Object.FindFirstObjectByType<FeetStandIn>(FindObjectsInactive.Include);
        var hands = Object.FindFirstObjectByType<ControllerHands>(FindObjectsInactive.Include);
        var watch = Object.FindFirstObjectByType<Wristwatch>(FindObjectsInactive.Include);
        if (feet == null || hands == null || watch == null || hands.LeftAnchor == null || hands.RightAnchor == null)
        {
            Debug.LogWarning("[Snapshots] No body, gloves or watch: no 22_eye views.");
            return;
        }
        var head = new SerializedObject(feet).FindProperty("head").objectReferenceValue as Transform;
        if (head == null) { Debug.LogWarning("[Snapshots] FeetStandIn has no head."); return; }

        var rig = new SerializedObject(feet).FindProperty("rig").objectReferenceValue as Transform;

        // What is put back afterwards.
        var saved = new System.Collections.Generic.List<(Transform t, Vector3 p, Quaternion r, Vector3 s, bool on)>();
        void Keep(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                saved.Add((t, t.localPosition, t.localRotation, t.localScale, t.gameObject.activeSelf));
        }
        Keep(feet.transform);
        Keep(hands.transform);
        Keep(watch.transform);
        if (rig != null) saved.Add((rig, rig.localPosition, rig.localRotation, rig.localScale, rig.gameObject.activeSelf));
        foreach (var t in new[] { head, hands.LeftAnchor, hands.RightAnchor }) saved.Add((t, t.localPosition, t.localRotation, t.localScale, t.gameObject.activeSelf));
        try
        {
            hands.ControllerOverride = _ => true;
            hands.Dressed = true;
            watch.Worn = true;
            var model = watch.transform.Find("Model");
            Vector3 level = new Vector3(0f, EyeHeight, 0.5f);
            Vector3 neck = level - new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
            void Stage(float pitch, Pose leftWrist, Pose rightWrist)
            {
                var q = Quaternion.Euler(pitch, 0f, 0f);
                head.SetPositionAndRotation(neck + q * new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward), q);
                foreach (var (anchor, wrist, right) in new[] { (hands.LeftAnchor, leftWrist, false), (hands.RightAnchor, rightWrist, true) })
                {
                    Vector3 offset = new Vector3(hands.WristOffset.x * (right ? 1f : -1f), hands.WristOffset.y, hands.WristOffset.z);
                    anchor.SetPositionAndRotation(wrist.position - wrist.rotation * offset, wrist.rotation);
                }
                hands.Refresh();
                for (int i = 0; i < 20; i++) feet.Follow(1f / 72f);
                if (model != null) model.gameObject.SetActive(watch.Place());
                watch.UpdateFace(head.position);
            }
            // Held forward and low: fingers ahead and 25 degrees down, turned 10 degrees in, rolled 20 degrees palm down.
            var rightLow = new Pose(level + new Vector3(0.20f, -0.45f, 0.35f), Quaternion.Euler(25f, -10f, 20f));
            var leftLow = new Pose(level + new Vector3(-0.20f, -0.45f, 0.35f), Quaternion.Euler(25f, 10f, -20f));
            foreach (float pitch in new[] { 45f, 70f, 88f })
            {
                Stage(pitch, leftLow, rightLow);
                ShootSkinned($"22_eye_body_pitch{pitch:0}", head.position, head.rotation);
                Debug.Log($"[Snapshots] 22_eye_body_pitch{pitch:0}: shoulders {feet.ShoulderPoint(false)} {feet.ShoulderPoint(true)}, " +
                          $"sleeve ends {feet.GetComponent<ArmRig>()?.End(false)} {feet.GetComponent<ArmRig>()?.End(true)}");
            }
            // The same hands closed (both grip buttons squeezed): the fist round the grip; the views above are the open
            // hands that hold nothing (2026-12-24).
            hands.GripOverride = _ => 1f;
            Stage(45f, leftLow, rightLow);
            ShootSkinned("22_eye_body_pitch45_fist", head.position, head.rotation);
            hands.GripOverride = null;
            // The watch glance: the left forearm raised across the body, the back of the wrist turned to the eyes.
            Vector3 wristAt = level + new Vector3(-0.10f, -0.33f, 0.30f);
            Vector3 fingers = new Vector3(0.85f, 0.15f, 0.25f).normalized;
            Vector3 eyeThen = level + new Vector3(0f, -0.05f, 0.05f);
            Vector3 dorsal = Vector3.ProjectOnPlane(eyeThen - wristAt, fingers).normalized;
            // The left hand frame on its anchor: fingers along +z, the palm towards +x, so the back of the hand is -x.
            var glance = new Pose(wristAt, Quaternion.LookRotation(fingers, Vector3.Cross(fingers, -dorsal)));
            Stage(35f, glance, rightLow);
            Vector3 at = model != null && model.gameObject.activeSelf ? watch.transform.position : wristAt;
            ShootSkinned("22_eye_watch_glance", head.position, Quaternion.LookRotation(at - head.position));
            Vector3 close = head.position + (at - head.position) * 0.55f;
            var camera = Quaternion.LookRotation(at - head.position);
            ShootSkinned("22_eye_watch_glance_close", close, camera);
            // Awake, sitting up in bed: pyjamas and bare hands (user feedback 2026-12-24).
            var bedSpot = GameObject.Find("BedSpot");
            if (bedSpot != null && rig != null)
            {
                watch.Worn = false;
                hands.Bare = true;
                feet.SitInBed(bedSpot.transform);
                // The bedroom placement: the head over the bed spot at sitting height, the rig's floor a standing height under it.
                const float sitting = 0.75f;   // PrototypeSettings.bedHeadAboveMattress
                level = bedSpot.transform.position + Vector3.up * sitting;
                rig.SetPositionAndRotation(level + Vector3.down * EyeHeight, bedSpot.transform.rotation);
                neck = level - new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
                Pose Lap(bool right) => new Pose(level + new Vector3(right ? 0.20f : -0.20f, -0.40f, 0.36f), Quaternion.Euler(15f, right ? -12f : 12f, right ? 55f : -55f));
                foreach (float pitch in new[] { 20f, 45f, 70f })
                {
                    Stage(pitch, Lap(false), Lap(true));
                    if (model != null) model.gameObject.SetActive(false);
                    ShootSkinned($"23_wake_pitch{pitch:0}", head.position, head.rotation);
                }
                hands.GripOverride = _ => 1f;
                Stage(45f, Lap(false), Lap(true));
                if (model != null) model.gameObject.SetActive(false);
                ShootSkinned("23_wake_pitch45_fist", head.position, head.rotation);
            }
        }
        finally
        {
            hands.ControllerOverride = null;
            hands.GripOverride = null;
            hands.Dressed = false;
            feet.SitInBed(null);
            watch.Worn = false;
            foreach (var (t, p, r, sc, on) in saved)
            {
                if (t == null) continue;
                t.SetLocalPositionAndRotation(p, r);
                t.localScale = sc;
                if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
            }
        }
    }

    /// <summary>
    /// Extra views for checking placement logic (trees at the curb, parked rows, people on sidewalks), street level and
    /// close plans. Output: Logs/snapshots/audit_*.png.
    /// Run with -executeMethod SceneSnapshots.RunAudit.
    /// </summary>
    public static void RunAudit()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutputFolder);
        Random.InitState(3);
        Random.InitState(1234);   // the same traffic in every run, so the car shots are comparable
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();
        Shoot("00_warmup_discard", new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(5f, 0f, 0f));
        // Main road, near (neighbourhood) sidewalk, looking along it both ways from street level.
        Shoot("audit_01_mainroad_west", new Vector3(-12f, -7.3f, 12.5f), Quaternion.LookRotation(new Vector3(-1f, -0.12f, 0.05f)));
        Shoot("audit_02_mainroad_east", new Vector3(12f, -7.3f, 12.5f), Quaternion.LookRotation(new Vector3(1f, -0.12f, 0.05f)));
        // Far (OSB) side of the main road, looking along the poplars.
        Shoot("audit_03_osb_side_west", new Vector3(-16f, -7.3f, 32f), Quaternion.LookRotation(new Vector3(-1f, -0.1f, -0.1f)));
        Shoot("audit_04_osb_side_east", new Vector3(48f, -7.3f, 32f), Quaternion.LookRotation(new Vector3(1f, -0.1f, -0.1f)));
        // Down a side street from the main road, parked rows on both sides.
        Shoot("audit_05_side_street_left", new Vector3(-10f, -7.3f, 9f), Quaternion.LookRotation(new Vector3(0f, -0.15f, -1f)));
        Shoot("audit_06_side_street_right", new Vector3(10f, -7.3f, 9f), Quaternion.LookRotation(new Vector3(0f, -0.15f, -1f)));
        // Close plans of the plank street and the main road in front of it.
        Shoot("audit_07_plan_near", new Vector3(0f, 80f, 8f), Quaternion.Euler(90f, 0f, 0f), orthoSize: 24f);
        Shoot("audit_08_plan_mainroad_west", new Vector3(-45f, 80f, 20f), Quaternion.Euler(90f, 0f, 0f), orthoSize: 24f);
        Shoot("audit_09_plan_mainroad_east", new Vector3(45f, 80f, 20f), Quaternion.Euler(90f, 0f, 0f), orthoSize: 24f);
        Shoot("audit_10_plan_back_streets", new Vector3(0f, 80f, -30f), Quaternion.Euler(90f, 0f, 0f), orthoSize: 24f);
        Debug.Log("[Snapshots] Audit done: " + Path.GetFullPath(OutputFolder));
    }

    /// <summary>
    /// The vehicles' environment reflection before and after (VehicleReflection), in one process with the same traffic:
    /// each view rendered with the vehicle materials on the plain shader (reflect_before_*) and on the vehicle shader
    /// (reflect_after_*), plus one pair with the vertigo stretch at 1.6. A mask render per view (vehicles unlit magenta)
    /// tells which pixels are vehicles: the log gives the share of the frame they cover (the pixels that pay for the
    /// term) and how many changed pixels lie outside them (should be 0: no other material changed). Writes
    /// reflect_sheet.png (rows in the logged order, before left) and logs the cost. Scene and materials are not saved.
    /// Run with -executeMethod SceneSnapshots.RunReflectionCompare.
    /// </summary>
    public static void RunReflectionCompare()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutputFolder);
        Random.InitState(1234);   // the same traffic as Run
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();
        var vehicleShader = Shader.Find(VehicleReflection.ShaderName);
        var plainShader = Shader.Find(VehicleReflection.PlainShaderName);
        var materials = new System.Collections.Generic.HashSet<Material>();
        var renderers = new System.Collections.Generic.List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bool uses = false;
            foreach (var m in r.sharedMaterials)
                if (m != null && m.shader == vehicleShader) { materials.Add(m); uses = true; }
            if (uses) renderers.Add(r);
        }
        if (materials.Count == 0) { Debug.LogError("[Snapshots] No material on " + VehicleReflection.ShaderName + ": build the scene with VehicleKit.EnvironmentReflection on."); return; }
        Debug.Log($"[Snapshots] reflect: {materials.Count} vehicle materials, {renderers.Count} renderers");

        Vector3 start = new Vector3(0f, EyeHeight, -0.6f), plank = new Vector3(0f, EyeHeight, 0.5f);
        var views = new System.Collections.Generic.List<(string name, Vector3 position, Quaternion rotation, float vertigo)>
        {
            // The plank-down views with the staged v7 silver sedan under the plank (traffic is not repeatable).
            ("02_start_down_at_edge_staged", start, Quaternion.Euler(50f, 0f, 0f), 0f),
            ("03_s0.5_down_staged", plank, Quaternion.Euler(70f, 0f, 0f), 0f),
            ("04_s1.5_down_staged", new Vector3(0f, EyeHeight, 1.5f), Quaternion.Euler(80f, 10f, 0f), 0f),
        };
        // The nearest full-detail car on the street (as 19_car_close in Run): from the street and from the plank.
        MeshRenderer nearestCar = null;
        float best = float.MaxValue;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (r.name != "Body" || !r.gameObject.activeInHierarchy || r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("Vehicle")) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.triangles.Length / 3 < 1500) continue;
            float dist = new Vector2(r.transform.position.x, r.transform.position.z - 8f).magnitude;
            if (dist < best) { best = dist; nearestCar = r; }
        }
        if (nearestCar != null)
        {
            var car = nearestCar.transform;
            Vector3 c = car.position + Vector3.up * 0.8f;
            Vector3 from = c + car.right * 3.6f + car.forward * 2.2f + Vector3.up * 0.7f;
            views.Add(("19_car_close", from, Quaternion.LookRotation(c - from), 0f));
            views.Add(("19_car_from_plank", plank, Quaternion.LookRotation(car.position - plank), 0f));
            Debug.Log($"[Snapshots] reflect: nearest car {HierarchyPath(car)} ({nearestCar.sharedMaterial.name}) at {car.position}");
        }
        // Fixed staging, independent of where the traffic happens to be: one car of each look (v7 silver, black and
        // white sedans, the v6 palette hatchback) placed in turn in the plank street under the plank (x 4, z 3, heading
        // east, like the traffic there), seen from the street and from the plank. Traffic within 8 m is hidden meanwhile.
        Vector3 spotPosition = new Vector3(4f, -9f, 3f);
        Quaternion spotRotation = Quaternion.Euler(0f, 90f, 0f);
        var stageModels = new System.Collections.Generic.List<string> { "Sedan_silver", "Sedan_black", "Sedan_white" };
        var hatchbacks = VehicleKit.Names(VehicleKit.Kind.Hatchback);
        string hatch = hatchbacks.Find(n => n.Contains("red")) ?? (hatchbacks.Count > 0 ? hatchbacks[0] : null);
        if (hatch != null) stageModels.Add(hatch);
        var staged = new System.Collections.Generic.List<(string name, GameObject car)>();
        foreach (var model in stageModels)
        {
            if (!File.Exists($"{VehicleKit.Folder}/{model}.fbx")) { Debug.Log("[Snapshots] reflect: no model " + model); continue; }
            var go = new GameObject("ReflectStage_" + model);
            go.AddComponent<MeshFilter>().sharedMesh = VehicleKit.Mesh(model);
            var material = VehicleKit.Material(model);
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.SetPositionAndRotation(spotPosition, spotRotation);
            go.SetActive(false);
            materials.Add(material);
            renderers.Add(go.GetComponent<MeshRenderer>());
            staged.Add((model, go));
        }
        var nearSpot = new System.Collections.Generic.List<Renderer>();
        foreach (var r in renderers)
            if (r.enabled && r.GetComponentInParent<StreetTraffic>(true) != null && Vector3.Distance(r.bounds.center, spotPosition) < 8f) nearSpot.Add(r);
        views.Add(("19_street_wide", new Vector3(-30f, -4f, 22f), Quaternion.LookRotation(new Vector3(1f, -0.14f, 0f)), 0f));
        views.Add(("03_s0.5_down_vertigo1.6_staged", plank, Quaternion.Euler(70f, 0f, 0f), 1.6f));
        int stagedFrom = views.Count;
        {
            Vector3 c = spotPosition + Vector3.up * 0.8f;
            Vector3 right = spotRotation * Vector3.right, forward = spotRotation * Vector3.forward;
            Vector3 from = c + right * 3.6f + forward * 2.2f + Vector3.up * 0.7f;
            foreach (var st in staged)
            {
                views.Add(($"19_stage_{st.name}_close", from, Quaternion.LookRotation(c - from), 0f));
                views.Add(($"19_stage_{st.name}_from_plank", plank, Quaternion.LookRotation(spotPosition + Vector3.up * 0.7f - plank), 0f));
            }
        }

        int vertigoId = Shader.PropertyToID("_VertigoScale");
        float vertigoWas = Shader.GetGlobalFloat(vertigoId);
        // Mask on the plain vertigo shader, so it follows the vertigo stretch like the vehicles.
        var mask = new Material(plainShader) { name = "ReflectMask" };
        mask.SetColor("_BaseColor", Color.magenta);
        mask.EnableKeyword("_EMISSION");
        mask.SetColor("_EmissionColor", Color.magenta);
        bool asyncWas = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;   // no placeholder shader in the first render of a state
        var savedMaterials = new System.Collections.Generic.List<Material[]>();
        foreach (var r in renderers) savedMaterials.Add(r.sharedMaterials);
        const int W = 1280, H = 960;
        var sheet = new Texture2D(W, H / 2 * views.Count, TextureFormat.RGB24, false);
        try
        {
            foreach (var m in materials) m.shader = plainShader;
            Grab(plank, Quaternion.Euler(70f, 0f, 0f));   // warm-up, both states
            foreach (var m in materials) m.shader = vehicleShader;
            Grab(plank, Quaternion.Euler(70f, 0f, 0f));
            for (int v = 0; v < views.Count; v++)
            {
                var (name, position, rotation, vertigo) = views[v];
                Shader.SetGlobalFloat(vertigoId, vertigo);
                int stageIndex = v >= stagedFrom ? (v - stagedFrom) / 2 : name.EndsWith("_staged") ? 0 : -1;
                for (int i = 0; i < staged.Count; i++) staged[i].car.SetActive(i == stageIndex);
                foreach (var r in nearSpot) r.enabled = stageIndex < 0;
                foreach (var m in materials) m.shader = plainShader;
                var before = Grab(position, rotation);
                foreach (var m in materials) m.shader = vehicleShader;
                var after = Grab(position, rotation);
                for (int i = 0; i < renderers.Count; i++)
                {
                    var masked = new Material[savedMaterials[i].Length];
                    for (int k = 0; k < masked.Length; k++) masked[k] = mask;
                    renderers[i].sharedMaterials = masked;
                }
                var masks = Grab(position, rotation);
                for (int i = 0; i < renderers.Count; i++) renderers[i].sharedMaterials = savedMaterials[i];

                int vehicle = 0, changed = 0, outside = 0, maxOutside = 0, outsideAtEdge = 0;
                double lumBefore = 0, lumAfter = 0;
                for (int i = 0; i < before.Length; i++)
                {
                    bool isVehicle = MaxDiff(before[i], masks[i]) > 8;
                    int d = MaxDiff(before[i], after[i]);
                    if (isVehicle)
                    {
                        vehicle++;
                        lumBefore += Luma(before[i]);
                        lumAfter += Luma(after[i]);
                    }
                    if (d > 2) { changed++; if (!isVehicle) { outside++; maxOutside = Mathf.Max(maxOutside, d); if (NearMask(before, masks, i, W, H)) outsideAtEdge++; } }
                }
                Save($"reflect_before_{name}", before, W, H);
                Save($"reflect_after_{name}", after, W, H);
                for (int y = 0; y < H / 2; y++)
                    for (int x = 0; x < W / 2; x++)
                    {
                        int row = (views.Count - 1 - v) * (H / 2) + y;   // first view at the top
                        sheet.SetPixel(x, row, Half(before, x, y, W));
                        sheet.SetPixel(W / 2 + x, row, Half(after, x, y, W));
                    }
                Debug.Log($"[Snapshots] reflect {v + 1}. {name}: vehicles cover {vehicle * 100f / before.Length:0.00} % of the frame; " +
                          $"{changed} pixels changed, {outside} of them outside the vehicles (max step {maxOutside}/255, {outsideAtEdge} within 2 px of a vehicle pixel); " +
                          $"mean vehicle luma {(vehicle > 0 ? lumBefore / vehicle : 0):0.0} -> {(vehicle > 0 ? lumAfter / vehicle : 0):0.0} /255");
            }
        }
        finally
        {
            Shader.SetGlobalFloat(vertigoId, vertigoWas);
            ShaderUtil.allowAsyncCompilation = asyncWas;
            foreach (var r in nearSpot) if (r != null) r.enabled = true;
            foreach (var st in staged) if (st.car != null) Object.DestroyImmediate(st.car);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(VehicleReflection.CubemapPath);
            foreach (var m in materials) { m.shader = vehicleShader; m.SetTexture(VehicleReflection.CubeProperty, cube); }
            for (int i = 0; i < renderers.Count; i++) if (renderers[i] != null) renderers[i].sharedMaterials = savedMaterials[i];
            Object.DestroyImmediate(mask);
        }
        sheet.Apply();
        File.WriteAllBytes(Path.Combine(OutputFolder, "reflect_sheet.png"), sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);
        VehicleReflection.LogCost();
        Debug.Log("[Snapshots] reflect done: " + Path.GetFullPath(OutputFolder));
    }

    /// <summary>
    /// Palette materials whose `_SpecularHighlights` is 1: URP's SimpleLit validation reads 1 as "no specular" and strips
    /// `_SPECULAR_COLOR` and `_GLOSSINESS_FROM_BASE_ALPHA`, so they have had no highlight although the kit code means one
    /// (the vehicles were fixed on 2026-12-18, VehicleReflection.Apply). For the lead's decision: each view rendered as
    /// now (spec_before_*) and with copies of those materials set as the vehicles are (value 0, the keywords on, the
    /// smoothness from the base alpha at full strength; spec_after_*), plus spec_sheet.png (before left). Changed pixels
    /// and their mean luma are logged per view. Scene and materials are not saved (the copies live only in memory).
    /// Run with -executeMethod SceneSnapshots.RunSpecularCompare.
    /// </summary>
    public static void RunSpecularCompare()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(OutputFolder);
        Random.InitState(1234);
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();
        var plain = Shader.Find("WorkingAtHeight/Simple Lit Vertigo");
        string[] palettes = { "PropsPalette", "ScenePropsPalette", "ScenePropsWind", "HarnessAtlas", "GlovesPalette", "BedroomPalette", "PeoplePalette", "BedroomRug" };
        var copies = new System.Collections.Generic.Dictionary<Material, Material>();
        var renderers = new System.Collections.Generic.List<Renderer>();
        var users = new System.Collections.Generic.Dictionary<string, Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bool uses = false;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader != plain || System.Array.IndexOf(palettes, m.name) < 0) continue;
                if (!m.HasProperty("_SpecularHighlights") || m.GetFloat("_SpecularHighlights") < 0.5f) continue;
                if (!copies.ContainsKey(m))
                {
                    var c = new Material(m) { name = m.name + "_SpecFix" };
                    c.SetFloat("_SpecularHighlights", 0f);
                    c.EnableKeyword("_SPECULAR_COLOR");
                    bool fromAlpha = m.GetFloat("_SmoothnessSource") > 0.5f;
                    if (fromAlpha)
                    {
                        c.EnableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
                        var b = c.GetColor("_BaseColor");
                        c.SetColor("_BaseColor", new Color(b.r, b.g, b.b, 1f));
                    }
                    copies[m] = c;
                    Debug.Log($"[Snapshots] spec: {m.name}: smoothness from {(fromAlpha ? "the base alpha" : $"_Smoothness {m.GetFloat("_Smoothness"):0.00}")}, " +
                              $"specular colour {m.GetColor("_SpecColor")}, keywords now [{string.Join(",", m.shaderKeywords)}]");
                }
                uses = true;
                if (r.gameObject.activeInHierarchy && r.enabled && (!users.ContainsKey(m.name) || r.bounds.size.magnitude > users[m.name].bounds.size.magnitude))
                    users[m.name] = r;
            }
            if (uses) renderers.Add(r);
        }
        if (copies.Count == 0) { Debug.LogError("[Snapshots] spec: no palette material with _SpecularHighlights 1"); return; }

        Vector3 start = new Vector3(0f, EyeHeight, -0.6f);
        var views = new System.Collections.Generic.List<(string name, Vector3 position, Quaternion rotation)>
        {
            ("20_site_props_left", start, Quaternion.Euler(38f, -65f, 0f)),
            ("20_site_props_right", start, Quaternion.Euler(38f, 65f, 0f)),
            ("20_site_props_behind", start, Quaternion.Euler(12f, 180f, 0f)),
            ("13_street_people_left", new Vector3(-2f, -7.4f, 2f), Quaternion.LookRotation(new Vector3(-10f, -1.2f, 3f))),
            ("14_street_people_right", new Vector3(2f, -7.4f, 2f), Quaternion.LookRotation(new Vector3(10f, -1.2f, 3f))),
        };
        var harness = GameObject.Find("Harness");
        if (harness != null)
        {
            Vector3 h = harness.transform.position, near = h + new Vector3(-0.55f, 0.45f, 0.35f);
            views.Add(("21_harness_close", near, Quaternion.LookRotation(h + new Vector3(0f, -0.05f, 0f) - near)));
        }
        var settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        var bedSpot = GameObject.Find("BedSpot");
        if (bedSpot != null && settings != null)
        {
            Vector3 eye = bedSpot.transform.position + Vector3.up * settings.bedHeadAboveMattress;
            views.Add(("17_bedroom_ahead", eye, Quaternion.Euler(16f, 8f, 0f)));
            views.Add(("17_bedroom_window", eye, Quaternion.Euler(-4f, 40f, 0f)));
        }
        // A close look at the biggest visible renderer of each material (gloves and sleeves stay hidden in the editor:
        // none, unless a kit shows them).
        foreach (var kv in users)
        {
            var b = kv.Value.bounds;
            float d = Mathf.Clamp(b.size.magnitude * 0.9f, 0.6f, 6f);
            Vector3 from = b.center + new Vector3(-0.6f, 0.55f, -0.6f).normalized * d;
            views.Add(($"close_{kv.Key}_{kv.Value.name}", from, Quaternion.LookRotation(b.center - from)));
            Debug.Log($"[Snapshots] spec: close view of {kv.Key} on {HierarchyPath(kv.Value.transform)}");
        }

        var saved = new System.Collections.Generic.List<Material[]>();
        foreach (var r in renderers) saved.Add(r.sharedMaterials);
        var fixedSets = new System.Collections.Generic.List<Material[]>();
        foreach (var set in saved)
        {
            var f = new Material[set.Length];
            for (int k = 0; k < set.Length; k++) f[k] = set[k] != null && copies.TryGetValue(set[k], out var c) ? c : set[k];
            fixedSets.Add(f);
        }
        bool asyncWas = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        const int W = 1280, H = 960;
        var sheet = new Texture2D(W, H / 2 * views.Count, TextureFormat.RGB24, false);
        try
        {
            Grab(start, Quaternion.Euler(38f, -65f, 0f));
            for (int i = 0; i < renderers.Count; i++) renderers[i].sharedMaterials = fixedSets[i];
            Grab(start, Quaternion.Euler(38f, -65f, 0f));
            for (int v = 0; v < views.Count; v++)
            {
                var (name, position, rotation) = views[v];
                for (int i = 0; i < renderers.Count; i++) renderers[i].sharedMaterials = saved[i];
                var before = Grab(position, rotation);
                for (int i = 0; i < renderers.Count; i++) renderers[i].sharedMaterials = fixedSets[i];
                var after = Grab(position, rotation);
                int changed = 0, maxStep = 0;
                double lumBefore = 0, lumAfter = 0;
                for (int i = 0; i < before.Length; i++)
                {
                    int d = MaxDiff(before[i], after[i]);
                    if (d <= 2) continue;
                    changed++;
                    maxStep = Mathf.Max(maxStep, d);
                    lumBefore += Luma(before[i]);
                    lumAfter += Luma(after[i]);
                }
                Save($"spec_before_{name}", before, W, H);
                Save($"spec_after_{name}", after, W, H);
                for (int y = 0; y < H / 2; y++)
                    for (int x = 0; x < W / 2; x++)
                    {
                        int row = (views.Count - 1 - v) * (H / 2) + y;
                        sheet.SetPixel(x, row, Half(before, x, y, W));
                        sheet.SetPixel(W / 2 + x, row, Half(after, x, y, W));
                    }
                Debug.Log($"[Snapshots] spec {v + 1}. {name}: {changed * 100f / before.Length:0.00} % of the pixels changed (max step {maxStep}/255), " +
                          $"mean luma of those {(changed > 0 ? lumBefore / changed : 0):0.0} -> {(changed > 0 ? lumAfter / changed : 0):0.0} /255");
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncWas;
            for (int i = 0; i < renderers.Count; i++) if (renderers[i] != null) renderers[i].sharedMaterials = saved[i];
            foreach (var c in copies.Values) Object.DestroyImmediate(c);
        }
        sheet.Apply();
        File.WriteAllBytes(Path.Combine(OutputFolder, "spec_sheet.png"), sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);
        Debug.Log("[Snapshots] spec done: " + Path.GetFullPath(OutputFolder));
    }

    /// <summary>True when a vehicle pixel (mask differs from before) lies within 2 px of pixel i.</summary>
    static bool NearMask(Color32[] before, Color32[] masks, int i, int width, int height)
    {
        int x = i % width, y = i / width;
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int j = ny * width + nx;
                if (MaxDiff(before[j], masks[j]) > 8) return true;
            }
        return false;
    }

    static int MaxDiff(Color32 a, Color32 b) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
    static float Luma(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    static Color Half(Color32[] p, int x, int y, int width)
    {
        Color sum = (Color)p[(2 * y) * width + 2 * x] + (Color)p[(2 * y) * width + 2 * x + 1]
                  + (Color)p[(2 * y + 1) * width + 2 * x] + (Color)p[(2 * y + 1) * width + 2 * x + 1];
        return sum * 0.25f;
    }

    /// <summary>The same camera as Shoot (90 degrees, 1280 x 960, fog-coloured background), returned as pixels.</summary>
    static Color32[] Grab(Vector3 position, Quaternion rotation)
    {
        var go = new GameObject("SnapshotCamera");
        var camera = go.AddComponent<Camera>();
        go.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = 90f;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 450f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = RenderSettings.fogColor;
        var rt = new RenderTexture(1280, 960, 24);
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        var pixels = texture.GetPixels32();
        camera.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
        return pixels;
    }

    static void Save(string name, Color32[] pixels, int width, int height)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.SetPixels32(pixels);
        texture.Apply();
        File.WriteAllBytes(Path.Combine(OutputFolder, name + ".png"), texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
    }

    static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;

    /// <summary>
    /// Only these views are rendered when set (Pipeline: -shots 01_start_ahead,audit_05 ...; a name matches by
    /// prefix). Null: every view. The warm-up render always runs.
    /// </summary>
    public static string[] Only;

    // Where Shoot writes; null: OutputFolder.
    static string folder;

    /// <summary>
    /// The partner sitting up in her half of the bed, from the trainee's eye (user decision 2026-12-23):
    /// -executeMethod SceneSnapshots.RunPartner, or Pipeline.Scene -partnerShots. Output: Logs/wife-integration
    /// (Logs/wife-integration/lightmap when run with -partnerLightmap). With the probes, look_left and look_down_left
    /// again with her atlas at 1024 on Android, to choose its size; the importer is put back to 2048 after.
    /// </summary>
    public static void RunPartner()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        folder = PartnerKit.Lightmapped ? "Logs/wife-integration/lightmap" : "Logs/wife-integration";
        Directory.CreateDirectory(folder);
        try
        {
            var settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
            var bedSpot = GameObject.Find("BedSpot");
            var bedroom = GameObject.Find("Bedroom");
            var bed = bedroom != null ? bedroom.transform.Find("Bed") : null;
            var mouth = bed != null ? bed.Find("PartnerMouth") : null;
            if (settings == null || bedSpot == null || mouth == null) { Debug.LogError("[Snapshots] partner views: settings, BedSpot or PartnerMouth missing"); return; }
            Vector3 eye = bedSpot.transform.position + Vector3.up * settings.bedHeadAboveMattress;
            Vector3 face = mouth.position + Vector3.up * 0.06f;
            Vector3 lap = bed.TransformPoint(new Vector3(-0.30f, 0.70f, 0.0f));
            Shoot("00_warmup_discard", eye, Quaternion.Euler(5f, 0f, 0f));
            Shoot("wife_01_eyes_opening", eye, Quaternion.Euler(16f, 8f, 0f));
            Shoot("wife_02_glance_left", eye, Quaternion.Euler(5f, -35f, 0f));
            Shoot("wife_03_look_left", eye, Quaternion.LookRotation(face - Vector3.up * 0.12f - eye));
            Shoot("wife_04_look_down_left", eye, Quaternion.LookRotation(lap - eye));
            Vector3 room = bedroom.transform.position;
            Vector3 corner = room + new Vector3(-0.3f, 2.1f, 2.15f);
            Shoot("wife_05_overview", corner, Quaternion.LookRotation(room + new Vector3(0.3f, 0.4f, -1.2f) - corner));
            // From the foot of the bed on her side, a little above: the duvet over her legs and her slippers.
            Vector3 foot = bed.TransformPoint(new Vector3(-1.2f, 1.5f, 1.4f));
            Shoot("wife_06_from_her_side", foot, Quaternion.LookRotation(bed.TransformPoint(new Vector3(-0.55f, 0.55f, -0.3f)) - foot));
            Debug.Log($"[Snapshots] partner: eye {eye:F3}, mouth {mouth.position:F3}, eye to mouth {Vector3.Distance(eye, mouth.position):F3} m");
            if (PartnerKit.Lightmapped) return;

            // The atlas at 1024 on the Quest, for comparison.
            var importer = (TextureImporter)AssetImporter.GetAtPath(PartnerKit.AtlasAsset);
            var android = importer.GetPlatformTextureSettings("Android");
            int kept = android.maxTextureSize;
            try
            {
                android.maxTextureSize = 1024;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
                Shoot("00_warmup_discard", eye, Quaternion.Euler(5f, 0f, 0f));
                Shoot("wife_03_look_left_atlas1024", eye, Quaternion.LookRotation(face - Vector3.up * 0.12f - eye));
                Shoot("wife_04_look_down_left_atlas1024", eye, Quaternion.LookRotation(lap - eye));
                Shoot("wife_07_face_close_atlas1024", eye, Quaternion.LookRotation(face - eye));
            }
            finally
            {
                android.maxTextureSize = kept;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
            Shoot("00_warmup_discard", eye, Quaternion.Euler(5f, 0f, 0f));
            Shoot("wife_07_face_close", eye, Quaternion.LookRotation(face - eye));
        }
        finally
        {
            folder = null;
        }
    }

    /// <summary>
    /// Shoot with every enabled skinned mesh drawn from a CPU bake of its current bones and blend shapes: a batch-mode
    /// editor method runs no player loop, so a SkinnedMeshRenderer is drawn as it was last skinned (BodyProbe: the glove
    /// cuffs drew unturned; the gloves' open and closed hands drew the same, 2026-12-24).
    /// </summary>
    static void ShootSkinned(string name, Vector3 position, Quaternion rotation)
    {
        if (Only != null && !name.StartsWith("00_") && System.Array.FindIndex(Only, o => name.StartsWith(o)) < 0) return;
        var baked = new System.Collections.Generic.List<(SkinnedMeshRenderer skin, GameObject copy, Mesh mesh)>();
        foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!skin.enabled || skin.sharedMesh == null) continue;
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            var copy = new GameObject("SnapshotBaked");
            copy.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
            copy.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = copy.AddComponent<MeshRenderer>();
            r.sharedMaterials = skin.sharedMaterials;
            r.shadowCastingMode = skin.shadowCastingMode;
            r.receiveShadows = skin.receiveShadows;
            r.lightProbeUsage = skin.lightProbeUsage;
            skin.enabled = false;
            baked.Add((skin, copy, mesh));
        }
        try { Shoot(name, position, rotation); }
        finally
        {
            foreach (var (skin, copy, mesh) in baked)
            {
                skin.enabled = true;
                Object.DestroyImmediate(copy);
                Object.DestroyImmediate(mesh);
            }
        }
    }

    static void Shoot(string name, Vector3 position, Quaternion rotation, float orthoSize = 0f)
    {
        if (Only != null && !name.StartsWith("00_") && System.Array.FindIndex(Only, o => name.StartsWith(o)) < 0) return;
        var go = new GameObject("SnapshotCamera");
        var camera = go.AddComponent<Camera>();
        go.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = 90f;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 450f;
        if (orthoSize > 0f)
        {
            camera.orthographic = true;
            camera.orthographicSize = orthoSize;
        }
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = RenderSettings.fogColor;

        var rt = new RenderTexture(1280, 960, 24);
        camera.targetTexture = rt;
        camera.Render();

        RenderTexture.active = rt;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(folder ?? OutputFolder, name + ".png"), texture.EncodeToPNG());

        camera.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
    }
}
