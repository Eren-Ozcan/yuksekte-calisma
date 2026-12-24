// Probe, not a check (run it alone: -testFilter Slice3EyeProbe): what the trainee sees in a real walk-mode (VoiceWaits)
// run on the built Site scene, as pictures from the real eye camera. The fixture is Slice3EarlyFallFilmTests': the
// OVRCameraRig's tracking update is switched off and the test moves the real eye anchor as head tracking would. Both
// controllers are "held" (ControllerHands.ControllerOverride) and posed forward-low each frame from the eye's position
// and heading (0.35 m ahead, 0.45 m below, 0.2 m to each side), so the gloves, the watch and the arms are the real ones.
// The narration is taken off the clock (game time 4x; 1x for the walks and around `kick`). Every wait that is not staged
// ends by the trainer's escape. Frames go to Logs/probe/s3/ (1280 x 960, vertical field of view 90 degrees as the
// editor's eye snapshots), each with a [S3Probe] line in the log. Shot 5 (on the plank before `step_on`) is taken in the
// `harness` hold, before shot 3: in the `step_on` hold the step would complete at s = 0.3.
// Asserts only that the run reaches Idle and that every picture was written.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class Slice3EyeProbe
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float Fast = 4f;
    const float WalkSpeed = 0.5f;
    const float ShotFov = 90f;

    FilmDirector director;
    CueTimeline timeline;
    GuidedActions guided;
    HarnessGrab grab;
    RigPlacement placement;
    WalkControls walk;
    ViewFader fader;
    FeetStandIn feet;
    HintDisplay hint;
    ControllerHands hands;
    Wristwatch watch;
    ArmRig arms;
    Transform eye;
    Camera eyeCamera;
    Behaviour cameraRig;
    InteractionModel savedInteraction;
    bool savedWaitForever;

    // The staged head: plank coordinates, turn and pitch (degrees, + = right / down) or a point to look at.
    float headS = -0.6f, headD, headYaw, headPitch;
    Vector3? lookAt;
    bool kicked;
    string lastCue = "";
    // The right controller moved by the test (reaching for the harness); null: forward-low.
    Vector3? rightAnchorAt;
    HarnessGrab.GrabInput rightInput;
    readonly List<string> shots = new List<string>();
    string folder;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = Fast;
        SceneManager.LoadScene("Site");
        yield return null;
        yield return null;
        director = Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the Site scene");
        director.UserPresent = () => true;
        savedInteraction = director.Settings.interaction;
        savedWaitForever = director.Settings.waitForever;
        director.Settings.interaction = InteractionModel.VoiceWaits;
        director.Settings.waitForever = true;
        timeline = director.Timeline;
        timeline.Narration = null;
        guided = director.Actions;
        grab = director.Harness;
        placement = Object.FindFirstObjectByType<RigPlacement>();
        walk = Object.FindFirstObjectByType<WalkControls>();
        fader = Object.FindFirstObjectByType<ViewFader>();
        feet = Object.FindFirstObjectByType<FeetStandIn>();
        hint = Object.FindFirstObjectByType<HintDisplay>();
        hands = Object.FindFirstObjectByType<ControllerHands>();
        watch = Object.FindFirstObjectByType<Wristwatch>();
        arms = Object.FindFirstObjectByType<ArmRig>();
        Assert.IsNotNull(guided, "guided actions");
        Assert.IsNotNull(grab, "harness");
        Assert.IsNotNull(walk, "WalkControls");
        Assert.IsNotNull(hint, "HintDisplay");
        Assert.IsNotNull(hands, "ControllerHands");
        eye = placement.Head;
        eyeCamera = eye.GetComponent<Camera>();
        Assert.IsNotNull(eyeCamera, "a Camera on the eye anchor");
        for (var t = eye; t != null && cameraRig == null; t = t.parent) cameraRig = t.GetComponent("OVRCameraRig") as Behaviour;
        Assert.IsNotNull(cameraRig, "the eye anchor is under the OVRCameraRig");
        cameraRig.enabled = false;
        eye.localPosition = new Vector3(0f, EyeHeight, 0f);
        eye.localRotation = Quaternion.identity;

        // Both controllers held, no tracked hand: the gloves are the hands, for the film, the actions and the harness.
        hands.ControllerOverride = _ => true;
        hands.TrackedOverride = _ => (false, default);
        if (watch != null) watch.HandOverride = () => (false, default);
        guided.RightHandOverride = () => hands.TryGetFrame(true, out HandFrame f) ? (true, f) : (false, default);
        guided.LeftHandOverride = () => hands.TryGetFrame(false, out HandFrame f) ? (true, f) : (false, default);
        grab.HandOverride = right => hands.TryGetFrame(right, out HandFrame f) ? (true, f) : (false, default);
        grab.InputOverride = right => right ? rightInput : default;
        walk.MoveOverride = () => Vector2.zero;
        walk.TurnOverride = () => Vector2.zero;
        timeline.CueFired += cue =>
        {
            lastCue = cue;
            if (cue == "kick") kicked = true;
        };
        if (director.Current != FilmDirector.Phase.Idle) director.GoIdle();

        folder = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "probe", "s3");
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder, "*.png")) File.Delete(old);
        Debug.Log($"[S3Probe] eye camera `{eyeCamera.name}` fov {eyeCamera.fieldOfView:0.0} (shots at {ShotFov:0}), near {eyeCamera.nearClipPlane:0.000}, " +
                  $"far {eyeCamera.farClipPlane:0}; hint head is the eye: {hint.Head == eye}; actions head is the eye: {guided.Head == eye}; " +
                  $"fall variant {director.Settings.fallVariant}; vertigo {director.Settings.vertigoVariant}; arms {(arms != null)}; watch {(watch != null)}");
    }

    [TearDown]
    public void TearDown()
    {
        if (director != null)
        {
            director.Settings.interaction = savedInteraction;
            director.Settings.waitForever = savedWaitForever;
        }
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    // ---------------------------------------------------------------- staging

    bool OnSite => director.Current == FilmDirector.Phase.Running && !kicked;

    /// <summary>The head (until the kick, while the film runs on the site) and both controllers for this frame.</summary>
    void Pose()
    {
        if (OnSite)
        {
            eye.position = placement.PointAt(headS, headD) + Vector3.up * EyeHeight;
            eye.rotation = lookAt.HasValue
                ? Quaternion.LookRotation(lookAt.Value - eye.position)
                : placement.StartSpot.rotation * Quaternion.Euler(headPitch, headYaw, 0f);
        }
        // From the kick on the eye keeps its local pose: the rig carries it (the drop, the bedroom).
        Vector3 flat = HintDisplay.FlatForward(eye);
        Vector3 right = Vector3.Cross(Vector3.up, flat);
        Vector3 middle = eye.position + flat * 0.35f + Vector3.down * 0.45f;
        Quaternion grip = Quaternion.LookRotation(flat, Vector3.up);
        if (hands.LeftAnchor != null) hands.LeftAnchor.SetPositionAndRotation(middle - right * 0.2f, grip);
        if (hands.RightAnchor != null) hands.RightAnchor.SetPositionAndRotation(rightAnchorAt ?? middle + right * 0.2f, grip);
    }

    IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Pose();
            if (director.Paused) director.ClearInterruptions(0f);
            yield return null;
        }
    }

    IEnumerator Seconds(float seconds)
    {
        float t = 0f;
        while (t < seconds - 1e-4f)
        {
            yield return Frames(1);
            t += Time.deltaTime;
        }
    }

    /// <summary>Runs the clock until the voice waits for this cue; every other wait ends by the trainer's escape.</summary>
    IEnumerator ToTheHoldOf(string cue)
    {
        int frames = 0;
        while (director.Current == FilmDirector.Phase.Running)
        {
            if (frames++ > 40000) Assert.Fail($"the voice never waited for `{cue}`; clock at {timeline.Time:0.00} s");
            yield return Frames(1);
            var held = guided.HeldAction;
            if (held == null) continue;
            if (held.cue == cue) yield break;
            bool escaped = director.TrainerEscape();
            Debug.Log($"[S3Probe] trainer escape for `{held.cue}` at {timeline.Time:0.00} s: {escaped}");
        }
        Debug.LogWarning($"[S3Probe] NOT STAGED: the film left Running ({director.Current}) before the hold for `{cue}`");
    }

    /// <summary>
    /// Runs the clock to this cue (the trainer ends every wait on the way), for a cue that does not hold the voice:
    /// `one_more` no longer waits (user decision 2026-12-22).
    /// </summary>
    IEnumerator ToTheCue(string cue)
    {
        float at = timeline.TimeOf(cue);
        int frames = 0;
        while (director.Current == FilmDirector.Phase.Running && timeline.Time < at)
        {
            if (frames++ > 40000) Assert.Fail($"the clock never reached `{cue}`; clock at {timeline.Time:0.00} s");
            yield return Frames(1);
            var held = guided.HeldAction;
            if (held != null) Debug.Log($"[S3Probe] trainer escape for `{held.cue}` at {timeline.Time:0.00} s: {director.TrainerEscape()}");
        }
        if (director.Current != FilmDirector.Phase.Running)
            Debug.LogWarning($"[S3Probe] NOT STAGED: the film left Running ({director.Current}) before `{cue}`");
    }

    /// <summary>Waits until the voice has held this long (the hint shows at 6 s).</summary>
    IEnumerator HeldFor(float seconds)
    {
        int frames = 0;
        while (guided.HeldAction != null && timeline.HeldFor < seconds)
        {
            if (frames++ > 20000) Assert.Fail("the hold never lasted");
            yield return Frames(1);
        }
    }

    /// <summary>Moves the real head along the ground to (s, d) at walk speed (game time).</summary>
    IEnumerator WalkTo(float s, float d, float speed)
    {
        int frames = 0;
        while (true)
        {
            if (frames++ > 20000) Assert.Fail("walk never arrived");
            Vector2 at = new Vector2(headS, headD), to = new Vector2(s, d);
            Vector2 next = Vector2.MoveTowards(at, to, speed * Time.captureDeltaTime * Time.timeScale);
            headS = next.x;
            headD = next.y;
            yield return Frames(1);
            if (next == to) yield break;
        }
    }

    void Escape(string cue)
    {
        var held = guided.HeldAction;
        if (held != null && held.cue == cue) Debug.Log($"[S3Probe] trainer escape for `{cue}`: {director.TrainerEscape()}");
    }

    // ---------------------------------------------------------------- the run

    [UnityTest, Explicit("Probe: run alone with -testFilter Slice3EyeProbe"), Timeout(1800000)]
    public IEnumerator EyeFrames_WalkModeRun_FromIdleToIdle()
    {
        director.StartRun();
        Assert.IsTrue(director.VoiceWaits, "a VoiceWaits run");
        yield return Frames(2);

        // 1. `palm`: the hint, the hand not opened for 7 s, looking level.
        headS = -0.6f; headD = 0f; headYaw = 0f; headPitch = 0f; lookAt = null;
        yield return ToTheHoldOf("palm");
        yield return HeldFor(7f);
        Shoot("01_palm_hint_level");
        Escape("palm");

        // 2. `harness`: the hint, looking level towards the plank (the harness lies to the right).
        yield return ToTheHoldOf("harness");
        yield return HeldFor(7f);
        Shoot("02_harness_hint_level");

        // 9. On the slab beside the start spot, 0.05 m inside the slab's sideways limit (0.75 m), looking 60 degrees to
        // the right: the slab's side wall showed here until 2026-12-23; now no wall is drawn on the slab.
        Time.timeScale = 1f;
        yield return WalkTo(-0.6f, 0.7f, WalkSpeed);
        headYaw = 60f;
        yield return Seconds(0.5f);
        Shoot("09_slab_side_d07_yaw60_no_wall");
        headYaw = 0f;
        yield return WalkTo(-0.6f, 0f, WalkSpeed);
        yield return Seconds(0.5f);

        // 5. Still before `step_on` (its window not open yet): the head walks onto the plank to s 0.6, d 0.4 for real
        // (0.05 m inside the plank's side wall at 0.45 m since 2026-12-23: it shows faintly).
        var stepOn = guided.Find("step_on");
        yield return WalkTo(0.15f, 0.3f, WalkSpeed);
        yield return WalkTo(0.6f, 0.4f, WalkSpeed);
        yield return Seconds(1.0f);
        Debug.Log($"[S3Probe] shot 5 staging: step_on {stepOn.State}, forward limit {walk.Limits.forward:0.00}, plankSidesTo {walk.Limits.plankSidesTo:0.00}, " +
                  $"early fall dwell {director.EarlyFallDwell:0.00}, early fell {director.EarlyFell}");
        Shoot("05_on_plank_before_step_on_s06_d04");
        yield return WalkTo(0.15f, 0.3f, WalkSpeed);
        yield return WalkTo(-0.6f, 0f, WalkSpeed);
        yield return Seconds(1.0f);
        Time.timeScale = Fast;

        // 3. Take the harness with the right glove (the hooks press the trigger), hold it up 0.5 m in front of the eye.
        if (director.Current == FilmDirector.Phase.Running && guided.HeldAction != null && guided.HeldAction.cue == "harness")
        {
            hands.TryGetFrame(true, out HandFrame atRest);
            rightAnchorAt = hands.RightAnchor.position + (grab.Centre - atRest.PalmCentre);
            yield return Frames(2);
            hands.TryGetFrame(true, out HandFrame reach);
            Debug.Log($"[S3Probe] reach: palm {grab.DistanceTo(reach.PalmCentre):0.000} m from the harness, can take {grab.CanTake}");
            rightInput = new HarnessGrab.GrabInput(false, true);
            yield return Frames(2);
            Debug.Log($"[S3Probe] harness held: {grab.Held}");
            headPitch = 15f;
            yield return Frames(1);
            for (int i = 0; i < 3; i++)
            {
                Vector3 want = eye.position + eye.forward * 0.5f;
                rightAnchorAt = rightAnchorAt.Value + (want - grab.Centre);
                yield return Frames(2);
            }
            lookAt = grab.Centre;
            float looked = 0f;
            while (looked < 1.0f && guided.Find("harness").State == ActionState.Open)
            {
                lookAt = grab.Centre;
                yield return Frames(1);
                looked += Time.deltaTime;
            }
            Debug.Log($"[S3Probe] harness at {Vector3.Distance(eye.position, grab.Centre):0.000} m from the eye, " +
                      $"{Vector3.Angle(eye.forward, grab.Centre - eye.position):0.0} deg off the gaze; action {guided.Find("harness").State}");
            Shoot("03_harness_held_05m_looked_at");
            int guard = 0;
            while (guided.Find("harness").State == ActionState.Open && guard++ < 400)
            {
                lookAt = grab.Centre;
                yield return Frames(1);
            }
            Debug.Log($"[S3Probe] harness action {guided.Find("harness").State}");
            // Back onto the pallets: released within 0.4 m of their top it settles there.
            // Harness v3: the grip (the held harness's D-ring) onto the heap's grip on the pallets.
            rightAnchorAt = rightAnchorAt.Value + (grab.RestGripPosition - grab.GripPosition);
            yield return Frames(2);
            rightInput = default;
            yield return Seconds(0.6f);
            Debug.Log($"[S3Probe] harness after release: {grab.Current}");
            rightAnchorAt = null;
            lookAt = null;
            headPitch = 0f;
            if (guided.HeldAction != null && guided.HeldAction.cue == "harness") Escape("harness");
        }
        else
        {
            Debug.LogWarning("[S3Probe] NOT STAGED: shot 3 (no harness hold)");
            Shoot("03_harness_held_05m_looked_at");
        }

        // 4. `step_on`: the hint, looking 45 degrees down.
        headPitch = 45f;
        yield return ToTheHoldOf("step_on");
        yield return HeldFor(7f);
        Shoot("04_step_on_hint_pitch45");

        // The step: the real head walks onto the plank (done at s 0.3), on to s 0.6; the voice runs on to `one_more`.
        Time.timeScale = 1f;
        headPitch = 30f;
        yield return WalkTo(0.6f, 0f, WalkSpeed);
        Debug.Log($"[S3Probe] step_on {guided.Find("step_on").State} at s {placement.HeadS:0.00}");
        Time.timeScale = Fast;
        yield return ToTheCue("one_more");
        Debug.Log($"[S3Probe] one_more cue at {timeline.Time:0.00} s (no hold since 2026-12-22), forward limit {walk.Limits.forward:0.00}");

        // 6. Mid-plank: walking at 0.5 m/s looking 60 degrees down, a frame in the middle of a step.
        Time.timeScale = 1f;
        headPitch = 60f;
        yield return Seconds(1.0f);
        bool shot6 = false;
        float stepping = 0f;
        int guard6 = 0;
        // To s = 3.3, short of the forward limit 3.5 from `one_more` (2.0 until 2026-12-23; the walk ended at 1.9).
        float walkEnd = 3.3f;
        while (!shot6 && guard6++ < 20000)
        {
            headS = Mathf.MoveTowards(headS, walkEnd, WalkSpeed * Time.captureDeltaTime * Time.timeScale);
            yield return Frames(1);
            stepping = feet.SteppingFoot >= 0 ? stepping + Time.deltaTime : 0f;
            if (headS > 1.35f && stepping >= 0.2f)
            {
                Debug.Log($"[S3Probe] shot 6: foot {feet.SteppingFoot} in the air for {stepping:0.00} s, one_more {guided.Find("one_more").State}");
                Shoot("06_mid_plank_walking_pitch60");
                shot6 = true;
            }
            else if (headS >= walkEnd)
            {
                Debug.LogWarning("[S3Probe] shot 6: no step in the air past s 1.35; shot at the end of the walk");
                Shoot("06_mid_plank_walking_pitch60");
                shot6 = true;
            }
        }
        yield return WalkTo(walkEnd, 0f, WalkSpeed);
        // 10. Far out on the plank (s 3.3, past the gap's middle), standing, looking 60 degrees down: the bend and the
        // boots there.
        yield return Seconds(0.5f);
        Shoot("10_far_on_plank_s33_pitch60");
        headPitch = 0f;
        yield return Seconds(1.0f);

        // 7. The kick: 0.3 s after it (the fall), the eye carried by the rig.
        Time.timeScale = Fast;
        float kickAt = timeline.TimeOf("kick");
        int guard7 = 0;
        while (director.Current == FilmDirector.Phase.Running && timeline.Time < kickAt - 1.5f)
        {
            if (guard7++ > 40000) Assert.Fail("never near `kick`");
            yield return Frames(1);
            var held = guided.HeldAction;
            if (held != null) Debug.Log($"[S3Probe] trainer escape for `{held.cue}`: {director.TrainerEscape()}");
        }
        Time.timeScale = 1f;
        guard7 = 0;
        while (!kicked && guard7++ < 20000) yield return Frames(1);
        float sinceKick = 0f;
        while (sinceKick < 0.3f - 1e-4f)
        {
            yield return Frames(1);
            sinceKick += Time.deltaTime;
        }
        Shoot("07_kick_plus_0_3s");

        // 8. The bedroom after `wake`, eyes open.
        Time.timeScale = Fast;
        int guard8 = 0;
        while (director.Current != FilmDirector.Phase.Bedroom)
        {
            if (guard8++ > 40000) Assert.Fail("no bedroom");
            yield return Frames(1);
        }
        guard8 = 0;
        float inBed = 0f;
        while ((fader.FilmLevel > 0.02f || inBed < 1f) && director.Current == FilmDirector.Phase.Bedroom && guard8++ < 20000)
        {
            yield return Frames(1);
            inBed += Time.deltaTime;
        }
        eye.localRotation = Quaternion.Euler(0f, eye.localEulerAngles.y, 0f);
        yield return Frames(2);
        Shoot("08_bedroom_after_wake");

        // To `end` and Idle.
        int guard9 = 0;
        while (director.Current != FilmDirector.Phase.Idle)
        {
            if (guard9++ > 60000) Assert.Fail($"never back to Idle ({director.Current}, clock {timeline.Time:0.00} s)");
            yield return Frames(1);
        }
        Debug.Log($"[S3Probe] back at Idle; cues ended with `{lastCue}`");
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "the run reached Idle");
        foreach (var name in new[] { "01_palm_hint_level", "02_harness_hint_level", "03_harness_held_05m_looked_at", "04_step_on_hint_pitch45",
                                     "05_on_plank_before_step_on_s06_d04", "06_mid_plank_walking_pitch60", "07_kick_plus_0_3s", "08_bedroom_after_wake",
                                     "09_slab_side_d07_yaw60_no_wall", "10_far_on_plank_s33_pitch60" })
            Assert.IsTrue(File.Exists(Path.Combine(folder, name + ".png")), $"{name}.png written");
    }

    // ---------------------------------------------------------------- pictures and the log

    bool warm;

    void Shoot(string name)
    {
        // The first render in an editor run draws some materials before their shaders are ready (a white yard, a black
        // rectangle under a car): thrown away, like the snapshots' 00_warmup_discard.
        if (!warm)
        {
            warm = true;
            Shoot("00_warmup_discard");
        }
        var rt = new RenderTexture(1280, 960, 24);
        var previous = eyeCamera.targetTexture;
        float fov = eyeCamera.fieldOfView;
        eyeCamera.fieldOfView = ShotFov;
        eyeCamera.targetTexture = rt;
        eyeCamera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        eyeCamera.targetTexture = previous;
        eyeCamera.fieldOfView = fov;
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
        float luminance = 0f;
        var pixels = texture.GetPixels32();
        for (int i = 0; i < pixels.Length; i += 97) luminance += (0.2126f * pixels[i].r + 0.7152f * pixels[i].g + 0.0722f * pixels[i].b) / 255f;
        luminance /= Mathf.Ceil(pixels.Length / 97f);
        Object.Destroy(texture);
        rt.Release();
        Object.Destroy(rt);
        shots.Add(name);
        Log(name, luminance);
    }

    void Log(string name, float luminance)
    {
        var held = guided.HeldAction;
        float pitch = -Mathf.Asin(Mathf.Clamp(eye.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        string hintPart = "hint hidden";
        if (hint.Shown)
        {
            Vector3 toPanel = hint.Panel.position - eye.position;
            hintPart = $"hint \"{hint.ShownText}\" ({hint.ShownCue}), panel {toPanel.magnitude:0.00} m {Vector3.Angle(eye.forward, toPanel):0.0} deg off gaze";
            var arrow = hint.Arrow;
            if (arrow != null && arrow.gameObject.activeInHierarchy)
            {
                Vector3 toArrow = arrow.position - eye.position;
                Vector3 dir = arrow.forward;
                Vector3 view = new Vector3(Vector3.Dot(dir, eye.right), Vector3.Dot(dir, eye.up), Vector3.Dot(dir, eye.forward));
                float atEye = Vector3.Angle(dir, eye.position - arrow.position);
                Vector3 toTarget = hint.TargetPoint - eye.position;
                Vector3 targetView = new Vector3(Vector3.Dot(toTarget.normalized, eye.right), Vector3.Dot(toTarget.normalized, eye.up), Vector3.Dot(toTarget.normalized, eye.forward));
                float alongTarget = Vector3.Angle(dir, hint.TargetPoint - arrow.position);
                hintPart += $"; arrow {Vector3.Angle(eye.forward, toArrow):0.0} deg off gaze, offView {hint.ArrowOffView}, " +
                            $"dir in view (r {view.x:+0.00;-0.00}, u {view.y:+0.00;-0.00}, f {view.z:+0.00;-0.00}), " +
                            $"{atEye:0} deg from pointing at the eye ({(atEye < 45f ? "POINTS AT THE EYE" : "not at the eye")}), " +
                            $"{alongTarget:0} deg off the target; target {toTarget.magnitude:0.00} m, {Vector3.Angle(eye.forward, toTarget):0} deg off gaze, " +
                            $"in view (r {targetView.x:+0.00;-0.00}, u {targetView.y:+0.00;-0.00}, f {targetView.z:+0.00;-0.00})";
            }
            else hintPart += "; no arrow";
        }
        string walls = "";
        foreach (WallId id in System.Enum.GetValues(typeof(WallId))) walls += $" {id} {walk.Opacity(id):0.00}";
        bool leftGlove = hands.LeftGlove != null && hands.LeftGlove.gameObject.activeInHierarchy;
        bool rightGlove = hands.RightGlove != null && hands.RightGlove.gameObject.activeInHierarchy;
        string armPart = arms != null ? $"arms L {arms.Shown(false)} R {arms.Shown(true)}" : "no ArmRig";
        Debug.Log($"[S3Probe] {name}: film {timeline.Time:0.00} s, phase {director.Current}, last cue `{lastCue}`, " +
                  $"held `{(held != null ? held.cue : "-")}` {timeline.HeldFor:0.0} s, HeadS {placement.HeadS:0.00} HeadD {placement.HeadD:0.00}, " +
                  $"eye y {eye.position.y:0.00} pitch {pitch:0} deg, {hintPart}; walls{walls}; fader film {fader.FilmLevel:0.00} level {fader.Level:0.00}; " +
                  $"gloves L {leftGlove} R {rightGlove}, {armPart}, watch {(watch != null && watch.Shown)}, body hidden {feet.Hidden}, " +
                  $"stepping {feet.SteppingFoot}, harness {grab.Current}, early fell {director.EarlyFell}, drop {placement.Drop:0.00}, " +
                  $"mean luminance {luminance:0.000}");
    }
}
