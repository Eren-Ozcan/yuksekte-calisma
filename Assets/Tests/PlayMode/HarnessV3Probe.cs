// Probe, not a check (run it alone: -testFilter HarnessV3Probe): harness v3 seen from the real eye camera on the built
// Site scene, in a VoiceWaits run held at the `harness` wait (the fixture is Slice3EyeProbe's: the OVRCameraRig's
// tracking update off, the test moves the eye; both controllers "held", the right one placed by the test, so the gloves
// and the arms are the real ones). Frames to Logs/probe/harness_v3/ (1280 x 960, vertical field of view 90 degrees as
// the eye probe, plus a few close side views from a free camera): the heap from the start view, the harness held 0.5 m
// ahead at pitch 0 and 20, a strip of six frames while the hand moves left and right, a turn of the hand, the put back.
// Each frame gets a [HarnessProbe] line (grip, strap tip swing, lowest strap point). Asserts only that frames were written.
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class HarnessV3Probe
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float ShotFov = 90f;

    FilmDirector director;
    CueTimeline timeline;
    GuidedActions guided;
    HarnessGrab grab;
    RigPlacement placement;
    WalkControls walk;
    ControllerHands hands;
    Wristwatch watch;
    Transform eye;
    Camera eyeCamera;
    Behaviour cameraRig;
    InteractionModel savedInteraction;
    bool savedWaitForever;

    float headYaw, headPitch;
    Vector3? lookAt;
    Vector3? rightAnchorAt;
    Quaternion? rightAnchorTurn;
    HarnessGrab.GrabInput rightInput;
    string folder;
    int written;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = 4f;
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
        hands = Object.FindFirstObjectByType<ControllerHands>();
        watch = Object.FindFirstObjectByType<Wristwatch>();
        Assert.IsNotNull(grab, "harness");
        Assert.IsNotNull(grab.HeldModel, "harness v3: the held model is wired (rebuild the scene)");
        eye = placement.Head;
        eyeCamera = eye.GetComponent<Camera>();
        for (var t = eye; t != null && cameraRig == null; t = t.parent) cameraRig = t.GetComponent("OVRCameraRig") as Behaviour;
        cameraRig.enabled = false;
        eye.localPosition = new Vector3(0f, EyeHeight, 0f);
        eye.localRotation = Quaternion.identity;
        hands.ControllerOverride = _ => true;
        hands.TrackedOverride = _ => (false, default);
        if (watch != null) watch.HandOverride = () => (false, default);
        guided.RightHandOverride = () => hands.TryGetFrame(true, out HandFrame f) ? (true, f) : (false, default);
        guided.LeftHandOverride = () => hands.TryGetFrame(false, out HandFrame f) ? (true, f) : (false, default);
        grab.HandOverride = right => hands.TryGetFrame(right, out HandFrame f) ? (true, f) : (false, default);
        grab.InputOverride = right => right ? rightInput : default;
        walk.MoveOverride = () => Vector2.zero;
        walk.TurnOverride = () => Vector2.zero;
        if (director.Current != FilmDirector.Phase.Idle) director.GoIdle();
        folder = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "probe", "harness_v3");
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder, "*.png")) File.Delete(old);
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

    void Pose()
    {
        if (director.Current == FilmDirector.Phase.Running)
        {
            eye.position = placement.PointAt(-0.6f, 0f) + Vector3.up * EyeHeight;
            eye.rotation = lookAt.HasValue
                ? Quaternion.LookRotation(lookAt.Value - eye.position)
                : placement.StartSpot.rotation * Quaternion.Euler(headPitch, headYaw, 0f);
        }
        Vector3 flat = HintDisplay.FlatForward(eye);
        Vector3 right = Vector3.Cross(Vector3.up, flat);
        Vector3 middle = eye.position + flat * 0.35f + Vector3.down * 0.45f;
        Quaternion grip = Quaternion.LookRotation(flat, Vector3.up);
        if (hands.LeftAnchor != null) hands.LeftAnchor.SetPositionAndRotation(middle - right * 0.2f, grip);
        if (hands.RightAnchor != null) hands.RightAnchor.SetPositionAndRotation(rightAnchorAt ?? middle + right * 0.2f, (rightAnchorTurn ?? Quaternion.identity) * grip);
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

    /// <summary>Moves the right controller so the harness's centre comes to the point (three corrections).</summary>
    IEnumerator CentreTo(Vector3 want)
    {
        for (int i = 0; i < 4; i++)
        {
            rightAnchorAt = rightAnchorAt.Value + (want - grab.Centre);
            yield return Frames(2);
        }
    }

    [UnityTest, Explicit("Probe: run alone with -testFilter HarnessV3Probe"), Timeout(1800000)]
    public IEnumerator HarnessFrames_HeldSwingPutBack()
    {
        director.StartRun();
        yield return Frames(2);
        int frames = 0;
        while (director.Current == FilmDirector.Phase.Running)
        {
            if (frames++ > 40000) Assert.Fail("never at the `harness` wait");
            yield return Frames(1);
            var held = guided.HeldAction;
            if (held == null) continue;
            if (held.cue == "harness") break;
            director.TrainerEscape();
        }
        Assert.AreEqual("harness", guided.HeldAction?.cue, "at the `harness` wait");
        Time.timeScale = 1f;
        // The voice must keep waiting while the frames are taken: the actions watch a stand-in head looking away, so
        // `harness` is never done (done, the clock would run on to `must_cross` and the harness would slip).
        var away = new GameObject("ProbeAwayHead").transform;
        away.SetPositionAndRotation(eye.position, Quaternion.LookRotation(Vector3.back));
        guided.Head = away;
        // The hint panel would cover the harness in half the frames: hidden here (it is checked in Slice3EyeProbe).
        var hint = Object.FindFirstObjectByType<HintDisplay>();
        if (hint != null) hint.gameObject.SetActive(false);

        // 1. The heap from the start view: level ahead, then looking at it.
        headYaw = 0f; headPitch = 0f; lookAt = null;
        yield return Frames(3);
        Shoot("01_heap_start_view_level");
        lookAt = grab.Centre;
        yield return Frames(3);
        Shoot("02_heap_looked_at");
        SideShot("02s_heap_side", grab.Centre, 1.1f);

        // 2. Take it with the right glove.
        lookAt = null;
        yield return Frames(1);
        hands.TryGetFrame(true, out HandFrame atRest);
        rightAnchorAt = hands.RightAnchor.position + (grab.Centre + Vector3.up * 0.06f - atRest.PalmCentre);
        yield return Frames(2);
        hands.TryGetFrame(true, out HandFrame reach);
        Debug.Log($"[HarnessProbe] reach: palm {grab.DistanceTo(reach.PalmCentre):0.000} m from the heap");
        rightInput = new HarnessGrab.GrabInput(true, false);
        for (int i = 0; i < 12; i++)
        {
            yield return Frames(1);
            Debug.Log($"[HarnessProbe] after take frame {i}: {grab.Current}, strap speed {(grab.Straps != null ? grab.Straps.MaxSpeed : 0f):0.00} m/s, lowest {(grab.Straps != null ? grab.Straps.Lowest : 0f):0.000}");
        }
        Assert.IsTrue(grab.Held, "taken");
        // The head turns to the harness; the hand is put back where it was (the anchor follows the head), then 1 s.
        {
            Vector3 palmBefore = grab.GripPosition;
            lookAt = grab.GripPosition + Vector3.down * 0.1f;
            for (int i = 0; i < 3; i++)
            {
                yield return Frames(1);
                rightAnchorAt = rightAnchorAt.Value + (palmBefore - grab.GripPosition);
            }
            yield return Seconds(1f);
        }
        Shoot("03_just_taken_off_the_heap");
        SideShot("03s_just_taken_side", grab.GripPosition + Vector3.down * 0.1f, 1.0f);
        // Lifted off the pallets over 0.5 s (to 0.45 m over them), a frame as it comes up.
        Vector3 lift0 = rightAnchorAt.Value;
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            rightAnchorAt = lift0 + Vector3.up * (0.45f * Mathf.SmoothStep(0f, 1f, t / 0.5f));
            lookAt = grab.GripPosition + Vector3.down * 0.3f;
            yield return Frames(1);
        }
        Shoot("03b_lifted_off_the_pallets");

        // A natural hold: the hand 0.35 m under the eye, 0.4 m ahead and a little right, the gaze 35 degrees down.
        {
            headPitch = 35f;
            lookAt = null;
            yield return Frames(2);
            Vector3 flat = HintDisplay.FlatForward(eye);
            Vector3 right = Vector3.Cross(Vector3.up, flat);
            for (int i = 0; i < 3; i++)
            {
                hands.TryGetFrame(true, out HandFrame now);
                Vector3 want = eye.position + flat * 0.4f + right * 0.08f + Vector3.down * 0.35f;
                rightAnchorAt = rightAnchorAt.Value + (want - now.PalmCentre);
                yield return Frames(1);
            }
            yield return Seconds(2f);
            Debug.Log($"[HarnessProbe] natural hold: {grab.LookAngle(eye.position, eye.forward):0.0} deg off the hanging line, " +
                      $"{Vector3.Angle(eye.forward, grab.Centre - eye.position):0.0} deg off the centre (limit 30)");
            Shoot("03c_natural_hold_pitch35");
            SideShot("03cs_natural_hold_side", grab.GripPosition + Vector3.down * 0.35f, 1.1f);
        }

        // 3. Held 0.5 m ahead at pitch 0 and 20.
        foreach (float pitch in new[] { 0f, 20f })
        {
            lookAt = null;
            headPitch = pitch;
            yield return Frames(1);
            yield return CentreTo(eye.position + eye.forward * 0.5f);
            yield return Seconds(2f);
            yield return CentreTo(eye.position + eye.forward * 0.5f);
            yield return Seconds(0.5f);
            Shoot($"04_held_05m_pitch{pitch:00}");
            SideShot($"04s_held_side_pitch{pitch:00}", grab.Centre, 0.9f);
        }

        // 4. Hand left and right (0.25 m each way in 0.3 s), a frame every 0.15 s from the first move: six frames.
        Vector3 middle = rightAnchorAt.Value;
        Vector3 side = Vector3.Cross(Vector3.up, HintDisplay.FlatForward(eye));
        int shot = 0;
        float clock = 0f, next = 0f;
        while (shot < 6)
        {
            float u = clock / 0.3f;
            float x = clock < 0.3f ? Mathf.SmoothStep(0f, 1f, u) * 0.25f
                : clock < 0.9f ? 0.25f - Mathf.SmoothStep(0f, 1f, (clock - 0.3f) / 0.6f) * 0.5f
                : -0.25f;
            rightAnchorAt = middle + side * x;
            yield return Frames(1);
            clock += Time.deltaTime;
            if (clock >= next - 1e-4f)
            {
                Shoot($"05_swing_{shot}_t{clock:0.00}");
                if (shot == 5)
                {
                    // The same frame without the jacket sleeves and the torso: what in the frame is the harness.
                    var hidden = new System.Collections.Generic.List<Renderer>();
                    var arms = Object.FindFirstObjectByType<ArmRig>();
                    var feet = Object.FindFirstObjectByType<FeetStandIn>();
                    foreach (var owner in new Component[] { arms, feet })
                    {
                        if (owner == null) continue;
                        foreach (var r in owner.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
                    }
                    Shoot($"05_swing_{shot}_without_body");
                    foreach (var r in hidden) r.enabled = true;
                }
                next += 0.15f;
                shot++;
            }
        }
        yield return Seconds(2f);
        Shoot("05_swing_settled_after_2s");
        rightAnchorAt = middle;
        yield return Seconds(1.5f);

        // 5. A quick 70 degree turn of the hand about the vertical, a frame 0.2 s after, back after 2 s.
        for (int i = 1; i <= 14; i++)
        {
            rightAnchorTurn = Quaternion.Euler(0f, 70f * i / 14f, 0f);
            yield return Frames(1);
        }
        yield return Seconds(0.2f);
        Shoot("06_turned_hand_plus_0_2s");
        SideShot("06s_turned_side", grab.Centre, 0.9f);
        yield return Seconds(2f);
        Shoot("06_turned_hand_settled");
        rightAnchorTurn = null;
        yield return Seconds(1f);

        // 6. Put back: the grip down onto the heap's grip on the pallets over 0.6 s, let go; frames as it settles.
        headPitch = 0f;
        lookAt = grab.RestPosition;
        Vector3 from = rightAnchorAt.Value;
        Vector3 to = from + (grab.RestGripPosition + Vector3.up * 0.12f - grab.GripPosition);
        for (float t = 0f; t < 0.6f; t += Time.deltaTime)
        {
            rightAnchorAt = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / 0.6f));
            yield return Frames(1);
        }
        yield return Seconds(0.3f);
        Shoot("07_putback_before_release");
        Debug.Log($"[HarnessProbe] put back: grip {grab.DistanceToPalletTop(grab.GripPosition):0.000} m from the pallet top");
        rightInput = default;
        yield return Frames(1);
        Debug.Log($"[HarnessProbe] released: {grab.Current}");
        // The emptied hand goes back to the side and up (out of the view of the pallets).
        Vector3 handAway = rightAnchorAt.Value + Vector3.Cross(Vector3.up, HintDisplay.FlatForward(eye)) * 0.35f + Vector3.up * 0.15f;
        rightAnchorAt = handAway;
        yield return Seconds(0.1f);
        Shoot("07_putback_settling_0_1s");
        yield return Seconds(0.1f);
        Shoot("07_putback_settling_0_2s");
        yield return Seconds(0.2f);
        Shoot("07_putback_rested");
        SideShot("07s_putback_side", grab.Centre, 1.1f);
        Debug.Log($"[HarnessProbe] after put back: {grab.Current}, heap shown {!grab.HeldShown}, strap speed {grab.Straps.MaxSpeed:0.00} m/s");
        yield return Seconds(2.2f);
        Shoot("07_putback_rested_after_2s");
        SideShot("07s_putback_side_after_2s", grab.Centre, 1.1f);
        Debug.Log($"[HarnessProbe] 2 s after the put back: {grab.Current}, strap speed {grab.Straps.MaxSpeed:0.00} m/s, lowest {grab.Straps.Lowest:0.000}");

        // 7. Taken again and put back from higher, hanging upright (0.3 m over the pallets): frames every 0.1 s.
        hands.TryGetFrame(true, out HandFrame palmNow);
        rightAnchorAt = rightAnchorAt.Value + (grab.Centre + Vector3.up * 0.05f - palmNow.PalmCentre);
        rightInput = default;
        yield return Frames(2);
        rightInput = new HarnessGrab.GrabInput(true, false);
        yield return Frames(2);
        Debug.Log($"[HarnessProbe] taken again: {grab.Held}");
        if (grab.Held)
        {
            from = rightAnchorAt.Value;
            to = from + (grab.RestGripPosition + Vector3.up * 0.32f - grab.GripPosition);
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                rightAnchorAt = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / 0.6f));
                yield return Frames(1);
            }
            yield return Seconds(1.5f);
            Shoot("08_high_putback_before_release");
            rightInput = default;
            yield return Frames(1);
            rightAnchorAt = rightAnchorAt.Value + Vector3.Cross(Vector3.up, HintDisplay.FlatForward(eye)) * 0.35f + Vector3.up * 0.15f;
            for (int i = 1; i <= 6; i++)
            {
                yield return Seconds(0.1f);
                Shoot($"08_high_putback_{i * 100}ms");
            }
            yield return Seconds(2f);
            Shoot("08_high_putback_after_2s");
            SideShot("08s_high_putback_side_after_2s", grab.Centre, 1.1f);
            Debug.Log($"[HarnessProbe] high put back: {grab.Current}, strap speed {grab.Straps.MaxSpeed:0.00} m/s, lowest {grab.Straps.Lowest:0.000}");
        }

        // 8. Round 3: dropped high over the pallets, then over the slab beside the trainee: frames every 0.1 s, rested.
        Vector3 flatAhead = HintDisplay.FlatForward(eye);
        Vector3 leftSide = -Vector3.Cross(Vector3.up, flatAhead);
        yield return TakeAgainAndDrop("09_drop_pallets", grab.RestGripPosition + Vector3.up * 0.75f, grab.RestPosition);
        Vector3 plankSpot = new Vector3(eye.position.x, 0f, eye.position.z) + leftSide * 0.55f - flatAhead * 0.15f;
        yield return TakeAgainAndDrop("10_drop_plank", plankSpot + Vector3.up * 1.2f, plankSpot);
        // A slab spot near the trainee: off the plank, off the gap, away from the pallets (asked of the harness itself).
        Vector3 slabSpot = plankSpot;
        for (int a = 0; a < 24; a++)
        {
            Vector3 candidate = new Vector3(eye.position.x, 0f, eye.position.z) + Quaternion.AngleAxis(a * 15f, Vector3.up) * leftSide * 0.8f;
            grab.SurfaceUnder(candidate + Vector3.up * 1.2f, out HarnessGrab.Surface under);
            if (under == HarnessGrab.Surface.Slab && grab.DistanceToPalletTop(candidate + Vector3.up * 1.2f) > 0.7f)
            {
                slabSpot = candidate;
                break;
            }
        }
        yield return TakeAgainAndDrop("11_drop_slab", slabSpot + Vector3.up * 1.2f, slabSpot);
        rightAnchorAt = null;
        lookAt = null;
        Assert.Greater(written, 10, "frames written");
    }

    /// <summary>Puts the right palm on the harness, takes it, carries it to a grip point over 0.8 s, lets go, frames.</summary>
    IEnumerator TakeAgainAndDrop(string label, Vector3 gripAt, Vector3 lookPoint)
    {
        lookAt = grab.Centre;
        hands.TryGetFrame(true, out HandFrame palm);
        rightAnchorAt = rightAnchorAt.Value + (grab.Centre + Vector3.up * 0.05f - palm.PalmCentre);
        rightInput = default;
        yield return Frames(3);
        hands.TryGetFrame(true, out palm);
        rightAnchorAt = rightAnchorAt.Value + (grab.Centre + Vector3.up * 0.05f - palm.PalmCentre);
        yield return Frames(1);
        rightInput = new HarnessGrab.GrabInput(true, false);
        yield return Frames(2);
        if (!grab.Held) { Debug.Log($"[HarnessProbe] {label}: not taken"); yield break; }
        Vector3 from = rightAnchorAt.Value, to = from + (gripAt - grab.GripPosition);
        for (float t = 0f; t < 0.8f; t += Time.deltaTime)
        {
            rightAnchorAt = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / 0.8f));
            lookAt = Vector3.Lerp(grab.Centre, lookPoint, 0.5f);
            yield return Frames(1);
        }
        rightAnchorAt = rightAnchorAt.Value + (gripAt - grab.GripPosition);
        yield return Seconds(1.5f);
        lookAt = Vector3.Lerp(grab.GripPosition, lookPoint, 0.6f);
        yield return Frames(1);
        Shoot($"{label}_before_release");
        Debug.Log($"[HarnessProbe] {label}: grip {grab.DistanceToPalletTop(grab.GripPosition):0.00} m from the pallet top");
        rightInput = default;
        yield return Frames(1);
        Debug.Log($"[HarnessProbe] {label} released: {grab.Current}, lands on {grab.LandsOn}");
        rightAnchorAt = rightAnchorAt.Value + Vector3.Cross(Vector3.up, HintDisplay.FlatForward(eye)) * 0.35f + Vector3.up * 0.2f;
        for (int i = 1; i <= 7; i++)
        {
            yield return Seconds(0.1f);
            Shoot($"{label}_{i * 100}ms");
        }
        yield return Seconds(2f);
        Shoot($"{label}_rested");
        SideShot($"{label}_side_rested", grab.Centre, 1.1f);
        Debug.Log($"[HarnessProbe] {label} rested: {grab.Current}, held shown {grab.HeldShown}, strap speed {grab.Straps.MaxSpeed:0.00} m/s, lowest {grab.Straps.Lowest:0.000}");
    }

    void Shoot(string name) => Render(eyeCamera, name);

    /// <summary>A free camera 0.9-1.1 m to the side of a point, level with it, for the 3D shape.</summary>
    void SideShot(string name, Vector3 at, float distance)
    {
        var go = new GameObject("ProbeSideCamera");
        var camera = go.AddComponent<Camera>();
        camera.CopyFrom(eyeCamera);
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        Vector3 flat = HintDisplay.FlatForward(eye);
        Vector3 right = Vector3.Cross(Vector3.up, flat);
        Vector3 from = at + (right * 0.8f - flat * 0.6f).normalized * distance + Vector3.up * 0.15f;
        go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
        Render(camera, name, 50f);
        Object.Destroy(go);
    }

    void Render(Camera camera, string name, float fov = ShotFov)
    {
        var rt = new RenderTexture(1280, 960, 24);
        var previous = camera.targetTexture;
        float oldFov = camera.fieldOfView;
        camera.fieldOfView = fov;
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        camera.targetTexture = previous;
        camera.fieldOfView = oldFov;
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
        Object.Destroy(texture);
        rt.Release();
        Object.Destroy(rt);
        written++;
        string swing = "";
        var straps = grab.Straps;
        if (straps != null && grab.HeldShown)
        {
            float max = 0f;
            for (int k = 0; k < straps.ChainCount; k++)
            {
                int last = straps.PointCount(k) - 1;
                max = Mathf.Max(max, Vector3.Distance(straps.Point(k, last), straps.RestPoint(k, last)));
            }
            swing = $", tip swing {max * 100f:0.0} cm, lowest strap {straps.Lowest:0.000}, speed {straps.MaxSpeed:0.00} m/s";
        }
        Debug.Log($"[HarnessProbe] {name}: {grab.Current}, held shown {grab.HeldShown}, grip {grab.GripPosition}, centre " +
                  $"{Vector3.Distance(eye.position, grab.Centre):0.00} m from the eye, {Vector3.Angle(eye.forward, grab.Centre - eye.position):0} deg off gaze{swing}");
    }
}
