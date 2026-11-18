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
        Debug.Log("[Snapshots] Done: " + Path.GetFullPath(OutputFolder));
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
        if (Only != null && System.Array.FindIndex(Only, o => "22_eye_".StartsWith(o) || o.StartsWith("22_")) < 0) return;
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
                Shoot($"22_eye_body_pitch{pitch:0}", head.position, head.rotation);
                Debug.Log($"[Snapshots] 22_eye_body_pitch{pitch:0}: shoulders {feet.ShoulderPoint(false)} {feet.ShoulderPoint(true)}, " +
                          $"sleeve ends {feet.GetComponent<ArmRig>()?.End(false)} {feet.GetComponent<ArmRig>()?.End(true)}");
            }
            // The watch glance: the left forearm raised across the body, the back of the wrist turned to the eyes.
            Vector3 wristAt = level + new Vector3(-0.10f, -0.33f, 0.30f);
            Vector3 fingers = new Vector3(0.85f, 0.15f, 0.25f).normalized;
            Vector3 eyeThen = level + new Vector3(0f, -0.05f, 0.05f);
            Vector3 dorsal = Vector3.ProjectOnPlane(eyeThen - wristAt, fingers).normalized;
            // The left hand frame on its anchor: fingers along +z, the palm towards +x, so the back of the hand is -x.
            var glance = new Pose(wristAt, Quaternion.LookRotation(fingers, Vector3.Cross(fingers, -dorsal)));
            Stage(35f, glance, rightLow);
            Vector3 at = model != null && model.gameObject.activeSelf ? watch.transform.position : wristAt;
            Shoot("22_eye_watch_glance", head.position, Quaternion.LookRotation(at - head.position));
            Vector3 close = head.position + (at - head.position) * 0.55f;
            var camera = Quaternion.LookRotation(at - head.position);
            Shoot("22_eye_watch_glance_close", close, camera);
        }
        finally
        {
            hands.ControllerOverride = null;
            hands.Dressed = false;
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

    static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;

    /// <summary>
    /// Only these views are rendered when set (Pipeline: -shots 01_start_ahead,audit_05 ...; a name matches by
    /// prefix). Null: every view. The warm-up render always runs.
    /// </summary>
    public static string[] Only;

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
        File.WriteAllBytes(Path.Combine(OutputFolder, name + ".png"), texture.EncodeToPNG());

        camera.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
    }
}
