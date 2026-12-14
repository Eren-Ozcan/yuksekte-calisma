// Edit mode acceptance checks of slice 3 (docs/INTERACTION_PLAN.md, "Build contract, slice 3"), written from the
// contract's text by a separate agent that did not write the code and did not read the build agents' tests:
// - Slice3AcceptanceTests: W1 (hint panel in view, the arrow, smooth turn) and W3 (take, look at and put back the
//   harness) on a stand-in film (the Slice2WalkTests fixture plus a stand-in pallet stack and harness);
// - Slice3AcceptanceStepTests: W2.4 (steps in walk mode) on a stand-in body (the FilmLogicTests body);
// - Slice3AcceptanceSceneTests: W2.1-W2.3 and the render budget on Assets/Scenes/Site.unity (opened, never saved);
// - Slice3AcceptanceSettingsTests: the contract's numbers in the .cs defaults and the shipped settings asset.
// W4 (the early fall) needs FilmDirector's own frame loop and is in the play mode suite (Slice3AcceptanceFilmTests).
// Expected values are the contract's numbers written out here, never read back from the settings or the code under
// test. A test tagged Category("Slice3Gap") fails on purpose: it marks a gap between the contract and the behaviour.
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class Slice3AcceptanceTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float StartS = -0.6f, StepOnS = 0.3f;

    // W1.1
    const float PanelInView = 30f, Settle = 1f;
    // W1.2
    const float NearAngle = 25f, ArrowAim = 10f, OffViewInside = 25f, OffViewDirection = 20f;
    // W1.3
    const float TurnDeadZone = 0.15f, FullRate = 90f, FullRateTolerance = 10f, MaxFrameStep = 3f;
    // W3
    const float Reach = 0.2f /* 0.15 until harness v3, 2026-12-17 */, LookAngle = 30f, LookHold = 1.5f, HarnessHoldAt = 41.1f, SettleWithin = 0.35f;
    const float GoneAfter = 2f;

    /// <summary>The stand-in harness's mesh box in its own space: x +-0.15, y 0 to 0.1 (the pivot on its underside), z +-0.1.</summary>
    static readonly Vector3 HarnessHalf = new Vector3(0.15f, 0.05f, 0.1f);
    static readonly Vector3 HarnessBoxCentre = new Vector3(0f, 0.05f, 0f);

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    CueTable table;
    CueTimeline timeline;
    GuidedActions guided;
    ComfortVignette vignette;
    RigPlacement placement;
    ViewFader fader;
    FilmDirector director;
    WalkControls walk;
    HintDisplay hint;
    PlankMotion plank;
    HarnessGrab grab;
    Transform rig, head, startSpot, plankStart, factory, farSide, plankTarget, stack, harness;
    Vector3 restPosition;
    Quaternion restRotation;

    // The simulated trainee: tracked hands for the guided actions, hands and triggers for the harness.
    bool rightTracked, leftTracked;
    HandFrame rightFrame, leftFrame;
    bool grabRightPresent, grabLeftPresent;
    HandFrame grabRight, grabLeft;
    HarnessGrab.GrabInput inputRight, inputLeft;

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);
        rightTracked = leftTracked = grabRightPresent = grabLeftPresent = false;
        inputRight = inputLeft = default;

        // The plank frame: the start spot 0.6 m before the slab edge at the origin, facing +z (s = z, d = x).
        startSpot = Spot("StartSpot", new Vector3(0f, 0f, StartS));
        plankStart = Spot("PlankStart", Vector3.zero);
        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, EyeHeight, -0.3f);

        Vector3 eyes = new Vector3(0f, EyeHeight, StartS);
        factory = Spot("FactoryTarget", eyes + Quaternion.Euler(-10f, -110f, 0f) * Vector3.forward * 100f);
        farSide = Spot("FarSideTarget", eyes + Quaternion.Euler(10f, 110f, 0f) * Vector3.forward * 7f);
        plankTarget = Spot("PlankTarget", new Vector3(0f, 0f, 0.4f));

        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        created.Add(plankObject);
        plankObject.name = "Plank";
        plankObject.transform.SetPositionAndRotation(new Vector3(0f, -0.015f, 3f), Quaternion.identity);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;
        plank.Load = head;
        plank.ResetPlank();

        // The pallet stack on the trainee's right ("Sağındaki"), 1 m by 0.8 m, 0.5 m high; the harness lies on it.
        stack = Spot("PalletStack", new Vector3(0.9f, 0f, -0.9f));
        var pallets = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        pallets.name = "Pallets";
        pallets.SetParent(stack, false);
        pallets.localPosition = new Vector3(0f, 0.25f, 0f);
        pallets.localScale = new Vector3(1f, 0.5f, 0.8f);
        harness = new GameObject("Harness").transform;
        harness.SetParent(stack, false);
        harness.localPosition = new Vector3(0f, 0.5f, 0f);
        harness.localRotation = Quaternion.Euler(0f, 20f, 0f);
        var strap = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        strap.name = "Strap";
        strap.SetParent(harness, false);
        strap.localPosition = HarnessBoxCentre;
        strap.localScale = HarnessHalf * 2f;
        restPosition = harness.position;
        restRotation = harness.rotation;

        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;
        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.FactoryTarget = factory;
        guided.FarSideTarget = farSide;
        guided.PlankTarget = plankTarget;
        guided.Settings = settings;
        guided.RightHandOverride = () => (rightTracked, rightFrame);
        guided.LeftHandOverride = () => (leftTracked, leftFrame);
        vignette = Make<ComfortVignette>("Vignette");
        SetPrivate(vignette, "settings", settings);
        placement = Make<RigPlacement>("Placement");
        SetPrivate(placement, "settings", settings);
        SetPrivate(placement, "rig", rig);
        SetPrivate(placement, "startSpot", startSpot);
        SetPrivate(placement, "head", head);
        SetPrivate(placement, "vignette", vignette);
        fader = Make<ViewFader>("Fader");

        grab = Make<HarnessGrab>("HarnessGrab");
        grab.Settings = settings;
        grab.Timeline = timeline;
        grab.Target = harness;
        grab.Actions = guided;
        grab.StartSpot = startSpot;
        grab.Plank = plank;
        grab.HandOverride = right => right ? (grabRightPresent, grabRight) : (grabLeftPresent, grabLeft);
        grab.InputOverride = right => right ? inputRight : inputLeft;
        guided.Harness = grab;

        director = Make<FilmDirector>("Director");
        SetPrivate(director, "settings", settings);
        SetPrivate(director, "timeline", timeline);
        SetPrivate(director, "placement", placement);
        SetPrivate(director, "head", head);
        SetPrivate(director, "fader", fader);
        SetPrivate(director, "plank", plank);
        director.Actions = guided;
        director.Harness = grab;
        walk = Make<WalkControls>("WalkControls");
        walk.Settings = settings;
        walk.Director = director;
        walk.Placement = placement;
        walk.Vignette = vignette;
        hint = Make<HintDisplay>("HintDisplay");
        hint.Actions = guided;
        hint.Settings = settings;
        hint.Head = head;
        hint.PlankStart = plankStart;
        hint.PlankAxis = startSpot;
        director.GoIdle();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created)
        {
            if (o != null) Object.DestroyImmediate(o);
        }
        created.Clear();
    }

    // ---- The stand-in film ----

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    Transform Spot(string name, Vector3 at)
    {
        var go = new GameObject(name);
        created.Add(go);
        go.transform.position = at;
        return go.transform;
    }

    static void SetPrivate(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }

    float Cue(string name) => table.TimeOf(name);

    GuidedAction Get(string cue)
    {
        var action = guided.Find(cue);
        Assert.IsNotNull(action, $"the table has an action that opens at `{cue}`");
        return action;
    }

    static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

    float HeadYaw() => Vector3.SignedAngle(Vector3.forward, Level(head.forward), Vector3.up);

    /// <summary>Unit vector at the given yaw (right positive) and pitch (up positive), degrees.</summary>
    static Vector3 Direction(float yawDegrees, float pitchUp) => Quaternion.Euler(-pitchUp, yawDegrees, 0f) * Vector3.forward;

    void StartRun()
    {
        director.StartRun();
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
        Assert.IsTrue(director.WalkMode, "VoiceWaits is walk mode");
        head.rotation = Quaternion.identity;
    }

    /// <summary>One whole frame: sticks, clock, harness, detection, hint.</summary>
    void Frame(Vector2 move, Vector2 turn)
    {
        walk.Step(Dt, move, turn);
        timeline.Tick(Dt);
        grab.Step(Dt);
        guided.Step(Dt);
        hint.Step(Dt);
    }

    void Frame() => Frame(Vector2.zero, Vector2.zero);

    void RunFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++) Frame();
    }

    /// <summary>The clock moved on to the given film time; every wait on the way is ended by the trainer.</summary>
    void ClockTo(float filmTime)
    {
        int guard = 0;
        while (timeline.Time < filmTime - 1e-4f)
        {
            if (guard++ > 100) Assert.Fail($"the clock never reached {filmTime:0.00} s: it stands at {timeline.Time:0.00} s");
            timeline.AdvanceTo(filmTime);
            if (!timeline.Holding) continue;
            Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait at {timeline.Time:0.00} s");
            timeline.Tick(0f);
        }
    }

    /// <summary>From the cue on, frames until the voice has waited this long for that action (its hint is up).</summary>
    void WaitInHoldOf(string cue, float heldFor)
    {
        ClockTo(Cue(cue) + 0.05f);
        int frames = 0;
        while (!(timeline.Holding && guided.HeldAction != null && guided.HeldAction.cue == cue && timeline.HeldFor >= heldFor))
        {
            if (frames++ > 30000) Assert.Fail($"the voice never waited {heldFor:0.0} s for `{cue}` (clock {timeline.Time:0.00} s)");
            Frame();
            Assert.AreEqual(ActionState.Open, Get(cue).State, $"test: `{cue}` stays open while the voice waits for it");
        }
    }

    static HandFrame Hand(bool right, Vector3 wrist, Quaternion pose)
    {
        float thumbSide = right ? 1f : -1f;
        return HandFrame.From(wrist, wrist + pose * new Vector3(0.03f * thumbSide, 0f, 0.09f),
                              wrist + pose * new Vector3(-0.035f * thumbSide, 0f, 0.08f), right);
    }

    /// <summary>A hand whose palm centre is at the given point, in the given pose.</summary>
    static HandFrame HandWithPalmAt(bool right, Vector3 palm, Quaternion pose)
    {
        var frame = Hand(right, palm, pose);
        return Hand(right, palm + (palm - frame.PalmCentre), pose);
    }

    /// <summary>The hand's own frame (origin the wrist), for the grab offset.</summary>
    static Matrix4x4 HandMatrix(HandFrame f) => Matrix4x4.TRS(f.Wrist, Quaternion.LookRotation(f.Forward, f.PalmNormal), Vector3.one);

    // ---- W1.1: the hint panel stays in view ----

    [Test]
    public void W1_1_HintPanelCentre_StaysWithin30DegreesOfTheHeadForward_ForPitchMinus80To50_AndYaw0_90_180_After1s()
    {
        // W1.1, test 1. The voice waits for `step_on` (only walking onto the plank does it), so the hint stays up whatever
        // the head does. Each pose is held 1 s (the lag settled) and measured.
        StartRun();
        WaitInHoldOf("step_on", 6.5f);
        Assert.IsTrue(hint.Shown, "the hint shows");
        var failures = new List<string>();
        foreach (float yaw in new[] { 0f, 90f, 180f })
        foreach (float pitch in new[] { -80f, -60f, -30f, 0f, 30f, 50f })
        {
            head.rotation = Quaternion.Euler(-pitch, yaw, 0f);
            for (int i = 0; i < Mathf.RoundToInt(Settle / Dt); i++) Frame();
            Assert.IsTrue(hint.Shown, "test: the hint is still up");
            float angle = Vector3.Angle(head.forward, hint.Panel.position - head.position);
            if (angle >= PanelInView) failures.Add($"yaw {yaw}, pitch {pitch}: {angle:0.0} degrees");
        }
        Assert.IsEmpty(failures, "W1.1: the panel's centre more than 30 degrees from the head's forward 1 s after: " + string.Join("; ", failures));
    }

    // ---- W1.2: the arrow ----

    [TestCase(0f)]
    [TestCase(10f)]
    [TestCase(20f)]
    public void W1_2_TargetWithin25Degrees_TheArrowPointsAtItWithin10Degrees_StepOnMark(float offDegrees)
    {
        // W1.2, test 2 (first half). The `step_on` target is the s = 0.3 mark on the rest line (A3, walk mode), 1.9 m
        // from the eyes on the start spot: further than the panel, so the 3D rule applies.
        StartRun();
        Vector3 mark = new Vector3(0f, plankStart.position.y, StepOnS);
        WaitInHoldOf("step_on", 6.2f);
        Vector3 toMark = mark - head.position;
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(offDegrees, Vector3.Cross(toMark, Vector3.up).normalized) * toMark);
        Assert.AreEqual(offDegrees, Vector3.Angle(head.forward, toMark), 0.1f, "test: the head this far above the mark");
        RunFor(Settle);
        Assert.IsTrue(hint.Shown, "the hint shows");
        Assert.IsTrue(hint.Arrow.gameObject.activeInHierarchy, "the arrow shows");
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): its way on the view plane, at most 30 degrees into the depth.
        AssertFarNearModeArrow(hint.Arrow, mark, $"W1.2: target {offDegrees} degrees off the gaze");
    }

    /// <summary>
    /// Build note D: a target beyond the panel in near mode. The arrow's direction on the view plane within ArrowAim of
    /// the target's as seen from the arrow, and it tilts at most 30 degrees (+1) into the depth.
    /// </summary>
    void AssertFarNearModeArrow(Transform arrow, Vector3 target, string which)
    {
        float onPlane = Vector3.Angle(Vector3.ProjectOnPlane(arrow.forward, head.forward), Vector3.ProjectOnPlane(target - arrow.position, head.forward));
        Assert.Less(onPlane, ArrowAim, $"{which}: on the view plane the arrow is {onPlane:0.0} degrees off the target's way from the arrow");
        float tilt = Mathf.Asin(Mathf.Clamp(Vector3.Dot(arrow.forward, head.forward), -1f, 1f)) * Mathf.Rad2Deg;
        Assert.LessOrEqual(Mathf.Abs(tilt), 31f, $"{which}: the arrow tilts {tilt:0.0} degrees into the depth (at most 30)");
    }

    [TestCase("near, 22 degrees", 22f, 0f, true)]
    [TestCase("behind", 160f, 0f, false)]
    [TestCase("far left", -100f, 5f, false)]
    [TestCase("far down", 0f, -70f, false)]
    public void W1_2_FactoryTarget_ArrowRules(string which, float yawOff, float pitchOff, bool near)
    {
        // W1.2, test 2. The factory target is put where the case needs it, relative to a head that looks 30 degrees to
        // the right and level; 22 degrees is outside the factory's own look (20 degrees), so the look does not do it.
        StartRun();
        ClockTo(Cue("factory") + 0.05f);
        head.rotation = Quaternion.Euler(0f, 30f, 0f);
        factory.position = head.position + head.rotation * Direction(yawOff, pitchOff) * 60f;
        WaitInHoldOf("factory", 6.2f);
        RunFor(Settle);
        Assert.IsTrue(hint.Shown, $"{which}: the hint shows");
        Assert.AreEqual(ActionState.Open, Get("factory").State, $"{which}: test: not done by the look");
        Transform arrow = hint.Arrow;
        Assert.IsTrue(arrow.gameObject.activeInHierarchy, $"{which}: the arrow shows");
        if (near)
        {
            // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe)
            AssertFarNearModeArrow(arrow, factory.position, $"{which}: W1.2: within 25 degrees");
            return;
        }
        float inside = Vector3.Angle(head.forward, arrow.position - head.position);
        Assert.Less(inside, OffViewInside, $"{which}: W1.2: the arrow sits {inside:0.0} degrees from the head's forward");
        Vector3 targetOnPlane = Vector3.ProjectOnPlane(factory.position - head.position, head.forward);
        Vector3 arrowOnPlane = Vector3.ProjectOnPlane(arrow.forward, head.forward);
        Assert.Greater(arrowOnPlane.magnitude, 0.2f, $"{which}: the arrow points along the view plane, not into it");
        float side = Vector3.Angle(arrowOnPlane, targetOnPlane);
        Assert.Less(side, OffViewDirection, $"{which}: W1.2: on the view plane the arrow is {side:0.0} degrees off the target's way");
    }

    [TestCase("palm")]
    [TestCase("watch")]
    public void W1_2_BuildNoteC_ATargetNearerThanThePanel_NeverGetsAnArrowPointingBackAtTheEye(string cue)
    {
        // Build note C: palm, watch (and harness) are nearer than the 1.5 m panel; even with the target within 25 degrees
        // of the gaze the arrow takes the off-view direction (projected on the view plane), never towards the eye.
        StartRun();
        ClockTo(Cue(cue) + 0.05f);
        Vector3 target;
        if (cue == "palm")
        {
            // Tracked, palm down: not the open palm.
            rightTracked = true;
            rightFrame = Hand(true, head.position + new Vector3(0.25f, -0.35f, 0.3f), Quaternion.AngleAxis(180f, Vector3.forward));
            target = rightFrame.PalmCentre;
        }
        else
        {
            // Hanging low beside the body: 0.67 m from the eyes, too far to be looked at as the watch.
            leftTracked = true;
            leftFrame = Hand(false, head.position + new Vector3(-0.25f, -0.6f, 0.15f), Quaternion.identity);
            target = leftFrame.Wrist;
        }
        Vector3 toTarget = target - head.position;
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(12f, Vector3.Cross(toTarget, Vector3.up).normalized) * toTarget);
        WaitInHoldOf(cue, 6.2f);
        RunFor(Settle);
        Assert.IsTrue(hint.Shown, $"`{cue}`: the hint shows");
        Transform arrow = hint.Arrow;
        float towardsEye = Vector3.Dot(arrow.forward, (head.position - arrow.position).normalized);
        Assert.LessOrEqual(towardsEye, 1e-3f, $"`{cue}`: build note C: the arrow points back towards the eye (cosine {towardsEye:0.00})");
        float side = Vector3.Angle(Vector3.ProjectOnPlane(arrow.forward, head.forward), Vector3.ProjectOnPlane(target - head.position, head.forward));
        Assert.Less(side, OffViewDirection, $"`{cue}`: on the view plane the arrow is {side:0.0} degrees off the target's way");
        float inside = Vector3.Angle(head.forward, arrow.position - head.position);
        Assert.Less(inside, OffViewInside, $"`{cue}`: the arrow is in the view ({inside:0.0} degrees from the head's forward)");
    }

    // ---- W1.3: smooth turn ----

    void Turn(float x, int frames, List<float> steps = null)
    {
        for (int i = 0; i < frames; i++)
        {
            float before = HeadYaw();
            Frame(Vector2.zero, new Vector2(x, 0f));
            steps?.Add(Mathf.Abs(Mathf.DeltaAngle(before, HeadYaw())));
        }
    }

    [Test]
    public void W1_3_SmoothTurnIsTheDefault_NoTurnInsideTheDeadZone()
    {
        Assert.IsTrue(settings.smoothTurn, "W1.3: smoothTurn true by default (.cs default)");
        StartRun();
        float start = HeadYaw();
        Turn(TurnDeadZone - 0.01f, 72);
        Turn(-(TurnDeadZone - 0.01f), 72);
        Turn(0.1f, 72);
        Assert.AreEqual(0f, Mathf.DeltaAngle(start, HeadYaw()), 0.01f, "W1.3: no turn inside the 0.15 dead zone");
        Turn(TurnDeadZone + 0.1f, 72);
        Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(start, HeadYaw())), 0.5f, "outside it, it turns");
    }

    [Test]
    public void W1_3_FullDeflectionHeld1s_Turns90PlusMinus10_HalfTurnsLess_NoFrameStepOver3Degrees_AboutTheHead()
    {
        StartRun();
        Vector3 at = head.position;
        var steps = new List<float>();
        float start = HeadYaw();
        Turn(1f, 72, steps);
        float full = Mathf.DeltaAngle(start, HeadYaw());
        Assert.AreEqual(FullRate, full, FullRateTolerance, "W1.3: full deflection held 1 s from rest turns 90 +- 10 degrees");
        Turn(0f, 36, steps);
        Turn(-1f, 36, steps);
        Turn(1f, 36, steps);
        Turn(0f, 36, steps);
        Assert.Less(steps.Max(), MaxFrameStep, $"W1.3: the largest frame-to-frame turn step at 72 fps is {steps.Max():0.00} degrees");

        float halfStart = HeadYaw();
        Turn(0.5f, 72);
        float half = Mathf.DeltaAngle(halfStart, HeadYaw());
        Assert.Greater(half, 0.5f, "half deflection turns");
        Assert.Less(half, full - 1f, $"W1.3: half deflection turns less than full ({half:0.0} against {full:0.0} degrees)");
        Turn(0f, 36);
        Assert.AreEqual(0f, Level(head.position - at).magnitude, 1e-3f, "turning about the head's vertical axis: the head stays put");
    }

    [Test]
    public void W1_3_TheVignetteIsNarrowerWhileTurningThanAtRest()
    {
        StartRun();
        Turn(0f, 36);
        float rest = vignette.TargetFov;
        Turn(1f, 36);
        float turning = vignette.TargetFov;
        Assert.Less(turning, rest - 1f, $"W1.3: the vignette narrower while turning ({turning:0.0} degrees) than at rest ({rest:0.0})");
        Turn(0f, 36);
        Assert.AreEqual(rest, vignette.TargetFov, 0.5f, "open again once the turn has stopped");
    }

    [Test]
    public void W1_3_TheVignetteNarrowsInProportionToTheTurnRate()
    {
        // W1.3: "The comfort vignette narrows while turning, in proportion to the turn rate".
        StartRun();
        Turn(0f, 36);
        float rest = vignette.TargetFov;
        Turn(0.5f, 36);
        float half = vignette.TargetFov;
        Turn(1f, 36);
        float full = vignette.TargetFov;
        Assert.Less(half, rest - 0.5f, "a half-rate turn narrows it");
        Assert.Less(full, half - 0.5f, $"a full-rate turn narrows it further (rest {rest:0.0}, half {half:0.0}, full {full:0.0})");
    }

    [Test]
    public void W1_3_SnapTurnStillWorksWithSmoothTurnFalse()
    {
        settings.smoothTurn = false;
        StartRun();
        float start = HeadYaw();
        Turn(1f, 20);
        Assert.AreEqual(30f, Mathf.DeltaAngle(start, HeadYaw()), 0.01f, "one flick: 30 degrees, once");
        Turn(0f, 2);
        Turn(-1f, 5);
        Assert.AreEqual(0f, Mathf.DeltaAngle(start, HeadYaw()), 0.01f, "a flick back");
    }

    // ---- W3: the harness ----

    /// <summary>A world point this far from the harness's mesh box, off its +x face (or -x for the left hand), mid-height.</summary>
    Vector3 NearHarness(float gap, bool right = true) =>
        harness.TransformPoint(HarnessBoxCentre + new Vector3((HarnessHalf.x + gap) * (right ? 1f : -1f), 0f, 0f));

    void SetGrabHand(bool right, Vector3 palm, Quaternion pose)
    {
        if (right) { grabRightPresent = true; grabRight = HandWithPalmAt(true, palm, pose); }
        else { grabLeftPresent = true; grabLeft = HandWithPalmAt(false, palm, pose); }
    }

    void SetInput(bool right, HarnessGrab.GrabInput input)
    {
        if (right) inputRight = input; else inputLeft = input;
    }

    static HarnessGrab.GrabInput HandTrigger => new HarnessGrab.GrabInput(true, false);

    /// <summary>A fresh press: let go for a frame, then press and keep it pressed.</summary>
    void Press(bool right, HarnessGrab.GrabInput input)
    {
        SetInput(right, default);
        Frame();
        SetInput(right, input);
        Frame();
    }

    void Release(bool right)
    {
        SetInput(right, default);
        Frame();
    }

    /// <summary>Moves the hand (palm centre and pose) to a new place over some frames, the trigger kept as it is.</summary>
    void MoveGrabHand(bool right, Vector3 palm, Quaternion pose, int frames)
    {
        HandFrame from = right ? grabRight : grabLeft;
        Quaternion fromPose = Quaternion.LookRotation(from.Forward, from.PalmNormal) * Quaternion.Inverse(Quaternion.LookRotation(Vector3.forward, Vector3.up));
        Vector3 fromPalm = from.PalmCentre;
        for (int i = 1; i <= frames; i++)
        {
            float u = i / (float)frames;
            SetGrabHand(right, Vector3.Lerp(fromPalm, palm, u), Quaternion.Slerp(fromPose, pose, u));
            Frame();
        }
    }

    /// <summary>Takes the harness with the right hand trigger, the palm 5 cm from its box, inside the window.</summary>
    void TakeWithRight()
    {
        SetGrabHand(true, NearHarness(0.05f), Quaternion.identity);
        Press(true, HandTrigger);
        Assert.IsTrue(grab.Held, "test: the harness is taken");
    }

    bool HarnessDrawn() => harness.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled && r.gameObject.activeInHierarchy);

    void AssertAtRest(string what)
    {
        Assert.Less(Vector3.Distance(harness.position, restPosition), 1e-3f, $"{what}: back at its rest position ({Vector3.Distance(harness.position, restPosition) * 1000f:0.0} mm off)");
        Assert.Less(Quaternion.Angle(harness.rotation, restRotation), 0.5f, $"{what}: back at its rest rotation");
    }

    [Test]
    public void W3_Grab_OnlyWithin0point2m_AndOnlyInTheWindowHarnessToNobody()
    {
        StartRun();
        Assert.IsTrue(grab.Allowed, "a VoiceWaits run allows taking the harness");

        ClockTo(Cue("harness") - 0.3f);
        SetGrabHand(true, NearHarness(0.05f), Quaternion.identity);
        Press(true, HandTrigger);
        Assert.IsFalse(grab.Held, "W3: before the `harness` cue no grab, even in reach");
        Release(true);

        ClockTo(Cue("harness") + 0.3f);
        SetGrabHand(true, NearHarness(Reach + 0.01f), Quaternion.identity);
        Press(true, HandTrigger);
        Assert.IsFalse(grab.Held, "W3: the palm 0.21 m from the harness: out of reach, no grab");
        Press(true, new HarnessGrab.GrabInput(false, true));
        Assert.IsFalse(grab.Held, "W3: nor with the index trigger");
        Release(true);

        SetGrabHand(true, NearHarness(Reach - 0.01f), Quaternion.identity);
        Press(true, HandTrigger);
        Assert.IsTrue(grab.Held, "W3: the palm 0.19 m from the harness: the hand trigger takes it");
        Assert.IsTrue(grab.HeldInRight, "in the right hand");
        Release(true);
        RunFor(0.6f);
        AssertAtRest("let go next to the pallets");

        SetGrabHand(true, NearHarness(Reach - 0.01f), Quaternion.identity);
        Press(true, new HarnessGrab.GrabInput(false, true));
        Assert.IsTrue(grab.Held, "W3: the index trigger takes it too");
        Release(true);
        RunFor(0.6f);

        grabRightPresent = false;
        SetGrabHand(false, NearHarness(Reach - 0.02f, false), Quaternion.identity);
        Press(false, new HarnessGrab.GrabInput(false, false, 0.9f));
        Assert.IsTrue(grab.Held, "W3: a tracked hand's pinch over 0.8 that close takes it");
        Assert.IsFalse(grab.HeldInRight, "in the left hand");
        Release(false);
        RunFor(0.6f);
        SetGrabHand(false, NearHarness(Reach - 0.02f, false), Quaternion.identity);
        Press(false, new HarnessGrab.GrabInput(false, false, 0.7f));
        Assert.IsFalse(grab.Held, "W3: a pinch of 0.7 does not");
        Release(false);
        grabLeftPresent = false;

        ClockTo(Cue("nobody") + 0.3f);
        AssertAtRest("test: still on the pallets");
        SetGrabHand(true, NearHarness(0.05f), Quaternion.identity);
        Press(true, HandTrigger);
        Assert.IsFalse(grab.Held, "W3: after `nobody` the window is over: no grab");
    }

    [Test]
    public void W3_Held_KeepsItsGrabOffsetToTheHand_ThroughATurnOfTheHand()
    {
        StartRun();
        ClockTo(Cue("harness") + 0.3f);
        SetGrabHand(true, NearHarness(0.05f), Quaternion.Euler(0f, 0f, 30f));
        Press(true, HandTrigger);
        Assert.IsTrue(grab.Held, "test: taken");
        Matrix4x4 toHand = HandMatrix(grabRight).inverse;
        Vector3 offset = toHand.MultiplyPoint3x4(harness.position);
        Quaternion offsetRotation = Quaternion.Inverse(Quaternion.LookRotation(grabRight.Forward, grabRight.PalmNormal)) * harness.rotation;

        Vector3 palm = grabRight.PalmCentre;
        float worstPosition = 0f, worstAngle = 0f;
        for (int i = 1; i <= 72; i++)
        {
            float u = i / 72f;
            SetGrabHand(true, palm + new Vector3(-0.2f, 0.5f, 0.1f) * u, Quaternion.Euler(70f * u, 120f * u, 30f - 70f * u));
            Frame();
            Assert.IsTrue(grab.Held, $"frame {i}: still held");
            Vector3 now = HandMatrix(grabRight).inverse.MultiplyPoint3x4(harness.position);
            Quaternion nowRotation = Quaternion.Inverse(Quaternion.LookRotation(grabRight.Forward, grabRight.PalmNormal)) * harness.rotation;
            worstPosition = Mathf.Max(worstPosition, Vector3.Distance(now, offset));
            worstAngle = Mathf.Max(worstAngle, Quaternion.Angle(nowRotation, offsetRotation));
        }
        Assert.Less(worstPosition, 1e-3f, $"W3: the harness keeps its offset to the hand through the turn ({worstPosition * 1000f:0.0} mm at worst)");
        Assert.Less(worstAngle, 0.5f, $"W3: and its rotation relative to the hand ({worstAngle:0.00} degrees at worst)");
    }

    [Test]
    public void W3_ReleasedNearThePallet_IsBackAtItsRestPoseWithin0point35s()
    {
        StartRun();
        ClockTo(Cue("harness") + 0.3f);
        TakeWithRight();
        // Lifted 0.25 m and turned, then let go: its pivot well within 0.4 m of the pallet top.
        MoveGrabHand(true, grabRight.PalmCentre + new Vector3(0f, 0.25f, 0.05f), Quaternion.Euler(30f, 40f, 20f), 24);
        Assert.Greater(Vector3.Distance(harness.position, restPosition), 0.2f, "test: lifted off the pallets");
        SetInput(true, default);
        int frames = Mathf.FloorToInt(SettleWithin / Dt);
        for (int i = 0; i < frames; i++) Frame();
        AssertAtRest($"W3: {frames * Dt:0.000} s after it was let go near the pallets");
        RunFor(0.5f);
        AssertAtRest("and stays there");
    }

    [Test]
    public void W3_ReleasedOverTheSlab_FallsStraightDown_AndLiesFlatOnTheSlab()
    {
        StartRun();
        ClockTo(Cue("harness") + 0.3f);
        TakeWithRight();
        MoveGrabHand(true, new Vector3(-0.4f, 1.2f, -1.3f), Quaternion.Euler(50f, 10f, 60f), 40);
        Vector3 releasedAt = harness.position;
        SetInput(true, default);
        RunFor(2.5f);
        Bounds b = harness.GetComponentInChildren<Renderer>().bounds;
        Assert.AreEqual(0f, b.min.y, 0.01f, $"W3: let go over the slab it lies on the slab (its lowest point at {b.min.y:0.000} m)");
        Assert.Less(Level(harness.position - releasedAt).magnitude, 0.01f, "W3: straight down");
        Assert.Less(Vector3.Angle(harness.up, restRotation * Vector3.up), 1f, "W3: lying flat");
        Assert.IsFalse(grab.Held, "not held");
    }

    [Test]
    public void W3_StillHeldAtMustCross_ItSlipsFromTheHandAndFalls()
    {
        StartRun();
        ClockTo(Cue("harness") + 0.3f);
        TakeWithRight();
        MoveGrabHand(true, new Vector3(0.3f, 1.2f, -1.2f), Quaternion.identity, 30);
        Vector3 heldAt = harness.position;
        // The trainer ends the wait at 41.1 s; the clock goes on to `must_cross` with the harness in the hand.
        ClockTo(Cue("harness") + 10.0f);
        Frame();
        Assert.IsTrue(grab.Held, "test: still held just before `must_cross`");
        ClockTo(Cue("must_cross") + 0.05f);
        Frame();
        Frame();
        Assert.IsFalse(grab.Held, "W3: still held at `must_cross`: it slips from the hand");
        RunFor(2f);
        Bounds b = harness.GetComponentInChildren<Renderer>().bounds;
        Assert.AreEqual(0f, b.min.y, 0.01f, "W3: it falls to the slab under it");
        Assert.Less(Level(harness.position - heldAt).magnitude, 0.01f, "straight down");
    }

    [Test]
    public void W3_TheVoiceHoldsAt41point1s_TheActionIsDoneAfter1point5sHeldAndLookedAt_NotWhenHeldWithoutLooking()
    {
        StartRun();
        ClockTo(Cue("harness") + 0.05f);
        int frames = 0;
        while (!timeline.Holding)
        {
            if (frames++ > 20 * 72) Assert.Fail($"the voice never waited for `harness` (clock {timeline.Time:0.00} s)");
            Frame();
        }
        Assert.AreEqual("harness", guided.HeldAction?.cue, "W3: the voice waits for the harness");
        Assert.AreEqual(HarnessHoldAt, timeline.Time, 0.02f, "W3: at the end of the harness lines, 41.1 s");
        RunFor(10f);
        Assert.IsTrue(timeline.Holding, "W3: it holds until done (10 s on)");
        Assert.AreEqual(HarnessHoldAt, timeline.Time, 0.02f, "still at 41.1 s");
        Assert.IsTrue(hint.Shown, "with its hint");
        Assert.AreEqual("Sağındaki emniyet kemerini al ve incele", hint.ShownText, "W3: the hint text");

        // Taken and brought up in front of the face, while the head looks well away from it (40 degrees off).
        TakeWithRight();
        Vector3 inFront = head.position + new Vector3(0.1f, -0.15f, 0.4f);
        MoveGrabHand(true, inFront, Quaternion.Euler(-60f, 0f, 0f), 20);
        void LookOff(float degrees)
        {
            Vector3 to = grab.Centre - head.position;
            head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(degrees, Vector3.Cross(to, Vector3.up).normalized) * to);
        }
        for (int i = 0; i < Mathf.RoundToInt(3f / Dt); i++)
        {
            LookOff(-40f);
            Frame();
        }
        Assert.IsTrue(grab.Held, "test: still held");
        Assert.AreEqual(ActionState.Open, Get("harness").State, "W3: held 3 s without looking (40 degrees off): not done");
        Assert.IsTrue(timeline.Holding, "the voice still waits");

        // Now looked at, 25 degrees off (inside the 30).
        int lookFrames = 0;
        while (Get("harness").State == ActionState.Open)
        {
            if (lookFrames > Mathf.CeilToInt(LookHold / Dt) + 3) break;
            LookOff(25f);
            Frame();
            lookFrames++;
        }
        float lookedFor = lookFrames * Dt;
        Assert.AreEqual(ActionState.Done, Get("harness").State, $"W3: held and looked at for {lookedFor:0.00} s: done");
        Assert.GreaterOrEqual(lookedFor, LookHold - Dt - 1e-4f, $"W3: done after {lookedFor:0.000} s held and looked at, not before 1.5 s");
        Assert.LessOrEqual(lookedFor, LookHold + 2f * Dt + 1e-4f, $"W3: done after {lookedFor:0.000} s, at 1.5 s");
        Frame();
        Assert.IsFalse(timeline.Holding, "the voice goes on");
        Assert.IsFalse(hint.Shown, "the hint goes");
    }

    [Test]
    public void W3_Restart_PutsItBackOnThePallet_AfterItLayOnTheSlab_AndAfterItWasGoneInTheStreet()
    {
        StartRun();
        ClockTo(Cue("harness") + 0.3f);
        TakeWithRight();
        MoveGrabHand(true, new Vector3(-0.4f, 1.2f, -1.3f), Quaternion.Euler(50f, 10f, 60f), 40);
        SetInput(true, default);
        RunFor(2.5f);
        Assert.Greater(Vector3.Distance(harness.position, restPosition), 0.5f, "test: it lies on the slab");
        director.GoIdle();
        AssertAtRest("W3: restart (Idle) after it lay on the slab");
        Assert.IsTrue(HarnessDrawn(), "and it is shown");

        StartRun();
        ClockTo(Cue("harness") + 0.3f);
        TakeWithRight();
        // Over the gap, beside the plank: s = 2, d = 0.9.
        MoveGrabHand(true, new Vector3(0.9f, 1.2f, 2f), Quaternion.identity, 40);
        SetInput(true, default);
        RunFor(GoneAfter + 0.2f);
        Assert.IsFalse(HarnessDrawn(), "W3: dropped over the gap, it is gone 2 s after");
        director.GoIdle();
        AssertAtRest("W3: restart (Idle) after it was gone in the street");
        Assert.IsTrue(HarnessDrawn(), "W3: it is shown again on the pallet");
    }
}

/// <summary>
/// W2.4 on a stand-in body (FilmLogicTests' body: boots, legs, hips, torso; the plank as built) in walk mode (the
/// VoiceWaits default with the settings wired), stepped by hand with Follow(dt). The plank frame: the start spot at
/// z = -0.6 facing +z, s = z, d = x; the plank's top at 0.08 m.
/// </summary>
public class Slice3AcceptanceStepTests
{
    const float Dt = 1f / 72f;
    const float PlankTop = 0.08f;
    /// <summary>Neck pivot height above the surface for a 1.65 m eye height.</summary>
    const float NeckHeight = 1.575f;
    const float MaxPlantedSlide = 0.005f;

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    FeetStandIn feet;
    Transform head;

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        Assert.AreEqual(InteractionModel.VoiceWaits, settings.interaction, "test: walk mode");
        var rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        var startSpot = new GameObject("StartSpot").transform;
        created.Add(startSpot.gameObject);
        startSpot.position = new Vector3(0f, 0f, -0.6f);

        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        created.Add(plankObject);
        plankObject.transform.position = new Vector3(0f, 0.04f, 3f);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        var plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;
        plank.Load = head;
        plank.ResetPlank();

        var placementObject = new GameObject("Placement");
        created.Add(placementObject);
        var placement = placementObject.AddComponent<RigPlacement>();
        Set(placement, "settings", settings);
        Set(placement, "rig", rig);
        Set(placement, "startSpot", startSpot);
        Set(placement, "head", head);

        var feetObject = new GameObject("FeetStandIn");
        created.Add(feetObject);
        feet = feetObject.AddComponent<FeetStandIn>();
        foreach (var (name, at) in new[] { ("BootLeft", new Vector3(-0.11f, 0f, 0.02f)), ("BootRight", new Vector3(0.11f, 0f, 0.02f)),
                                           ("LegLeft", Vector3.zero), ("LegRight", Vector3.zero), ("Hips", Vector3.zero), ("Torso", Vector3.zero) })
        {
            var part = new GameObject(name).transform;
            part.SetParent(feet.transform, false);
            part.localPosition = at;
        }
        Set(feet, "head", head);
        Set(feet, "rig", rig);
        Set(feet, "plank", plank.transform);
        Set(feet, "placement", placement);
        feet.Settings = settings;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created)
        {
            if (o != null) Object.DestroyImmediate(o);
        }
        created.Clear();
    }

    static void Set(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }

    static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>The eyes where a head turning about its neck pivot has them.</summary>
    void Pose(Vector3 neck, Quaternion rotation) =>
        head.SetPositionAndRotation(neck + rotation * new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward), rotation);

    class Track
    {
        public readonly List<Vector3> left = new List<Vector3>(), right = new List<Vector3>();
        public readonly List<int> stepping = new List<int>();
    }

    void Record(Track t)
    {
        t.left.Add(feet.LeftBoot.position);
        t.right.Add(feet.RightBoot.position);
        t.stepping.Add(feet.SteppingFoot);
    }

    /// <summary>Holds the neck at a place for a while, posing the body each frame.</summary>
    void Stand(Vector3 neck, Quaternion rotation, float seconds, Track t = null)
    {
        for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
        {
            Pose(neck, rotation);
            feet.Follow(Dt);
            if (t != null) Record(t);
        }
    }

    /// <summary>Moves the neck at a steady speed from one place to another, posing the body each frame.</summary>
    void Move(Vector3 from, Vector3 to, Quaternion rotation, float speed, Track t)
    {
        int frames = Mathf.CeilToInt(Vector3.Distance(from, to) / (speed * Dt));
        for (int i = 1; i <= frames; i++)
        {
            Pose(Vector3.Lerp(from, to, i / (float)frames), rotation);
            feet.Follow(Dt);
            Record(t);
        }
    }

    /// <summary>The onsets of the steps in a track: the boot (0 left, 1 right) each time one lifts.</summary>
    static List<int> Onsets(Track t, int from = 0)
    {
        var onsets = new List<int>();
        for (int i = Mathf.Max(1, from); i < t.stepping.Count; i++)
        {
            if (t.stepping[i] >= 0 && t.stepping[i] != t.stepping[i - 1]) onsets.Add(t.stepping[i]);
        }
        return onsets;
    }

    [Test]
    public void W2_4_WalkingAlongThePlankAt0point5mPerSecond_MakesAlternatingSteps_ThePlantedBootDoesNotSlide()
    {
        Vector3 start = new Vector3(0f, PlankTop + NeckHeight, 0.3f);
        Stand(start, Quaternion.identity, 1.5f);
        var walkTrack = new Track();
        Record(walkTrack);
        Move(start, start + Vector3.forward * 2f, Quaternion.identity, 0.5f, walkTrack);
        int walkEnd = walkTrack.stepping.Count;
        Stand(start + Vector3.forward * 2f, Quaternion.identity, 2f, walkTrack);

        var onsets = Onsets(walkTrack);
        Assert.GreaterOrEqual(onsets.Count, 3, $"W2.4: walking 2 m makes steps ({onsets.Count} seen)");
        var walkOnsets = new List<int>();
        for (int i = 1; i < walkEnd; i++)
        {
            if (walkTrack.stepping[i] >= 0 && walkTrack.stepping[i] != walkTrack.stepping[i - 1]) walkOnsets.Add(walkTrack.stepping[i]);
        }
        for (int i = 1; i < walkOnsets.Count; i++)
            Assert.AreNotEqual(walkOnsets[i - 1], walkOnsets[i], $"W2.4: the steps alternate (onsets {string.Join(",", walkOnsets)})");

        var slides = new List<string>();
        for (int i = 1; i < walkTrack.stepping.Count; i++)
        {
            float l = Vector3.Distance(walkTrack.left[i], walkTrack.left[i - 1]);
            float r = Vector3.Distance(walkTrack.right[i], walkTrack.right[i - 1]);
            if (Mathf.Min(l, r) >= MaxPlantedSlide) slides.Add($"frame {i}: both boots moved ({l * 1000f:0.0}, {r * 1000f:0.0} mm)");
            bool leftPlanted = walkTrack.stepping[i] != 0 && walkTrack.stepping[i - 1] != 0;
            bool rightPlanted = walkTrack.stepping[i] != 1 && walkTrack.stepping[i - 1] != 1;
            if (leftPlanted && l >= MaxPlantedSlide) slides.Add($"frame {i}: planted left boot slid {l * 1000f:0.0} mm");
            if (rightPlanted && r >= MaxPlantedSlide) slides.Add($"frame {i}: planted right boot slid {r * 1000f:0.0} mm");
        }
        Assert.IsEmpty(slides, "W2.4: the planted boot does not slide (under 5 mm per frame): " + string.Join("; ", slides.Take(8)));

        Vector3 body = Level(start + Vector3.forward * 2f);
        Vector3 middle = Level((feet.LeftBoot.position + feet.RightBoot.position) * 0.5f);
        Assert.Less(Vector3.Distance(middle, body), 0.25f, "W2.4: stopping brings both boots under the body");
    }

    [TestCase("forward on the plank", 0.6f, 0f, 0f, 1f)]
    [TestCase("sideways on the slab", -1.0f, 0f, 1f, 0f)]
    public void W2_4_ALeanOf0point15m_MakesNoStep(string which, float s, float d, float dx, float dz)
    {
        // The plank as built runs 0.6 m onto the slab (to s = -0.6); behind that the boots stand on the slab (y = 0).
        float surface = s > -0.6f ? PlankTop : 0f;
        Vector3 neck = new Vector3(d, surface + NeckHeight, s);
        Stand(neck, Quaternion.identity, 2f);
        var t = new Track();
        Record(t);
        Vector3 leaned = neck + new Vector3(dx, 0f, dz) * 0.15f;
        // Eased over 0.5 s, looking down while leaning; held 1 s; back.
        Move(neck, leaned, Quaternion.Euler(40f, 0f, 0f), 0.3f, t);
        Stand(leaned, Quaternion.Euler(60f, 0f, 0f), 1f, t);
        Move(leaned, neck, Quaternion.Euler(20f, 0f, 0f), 0.3f, t);
        Stand(neck, Quaternion.identity, 1f, t);
        Assert.IsEmpty(Onsets(t), $"{which}: W2.4: a lean of 0.15 m makes no step");
        Assert.Less(Vector3.Distance(t.left[0], t.left[t.left.Count - 1]), 0.002f, $"{which}: the left boot stays");
        Assert.Less(Vector3.Distance(t.right[0], t.right[t.right.Count - 1]), 0.002f, $"{which}: the right boot stays");
    }

    [Test]
    public void W2_4_WalkingSideways0point4m_MakesAtLeastOneStep()
    {
        Vector3 neck = new Vector3(0f, NeckHeight, -1.0f);
        Stand(neck, Quaternion.identity, 2f);
        var t = new Track();
        Record(t);
        Vector3 to = neck + Vector3.right * 0.4f;
        Move(neck, to, Quaternion.identity, 0.5f, t);
        Stand(to, Quaternion.identity, 2f, t);
        Assert.GreaterOrEqual(Onsets(t).Count, 1, "W2.4: walking sideways 0.4 m makes at least one step");
        Vector3 middle = Level((feet.LeftBoot.position + feet.RightBoot.position) * 0.5f);
        Assert.Less(Vector3.Distance(middle, Level(to)), 0.25f, "the boots end under the body");
    }
}

/// <summary>
/// W2.1-W2.3 and the render budget on the scene itself (Assets/Scenes/Site.unity, opened, never saved): the glove
/// models, the watch on the left glove's WatchMount, the arms to the gloves' SleeveEnd, the shoulders under a nodding
/// head. The hands are driven by ControllerHands' hooks (both controllers held, no tracked hands) and the body is posed
/// by hand (FeetStandIn.Follow, ArmRig.Pose, Wristwatch.Place), one 72 Hz frame at a time.
/// </summary>
public class Slice3AcceptanceSceneTests
{
    const string SitePath = "Assets/Scenes/Site.unity";
    const float Dt = 1f / 72f;
    // Stretch 15 % since the headset verdict of 2026-12-16 (was 10 %).
    const float UpperArm = 0.30f, Forearm = 0.192f, Stretch = 0.15f;
    const float Reach = UpperArm + Forearm;
    const float NeckHeight = 1.575f;

    FeetStandIn feet;
    ArmRig arms;
    ControllerHands hands;
    Wristwatch watch;
    HandGloves handGloves;
    Transform head;

    [OneTimeSetUp]
    public void OpenScene()
    {
        EditorSceneManager.OpenScene(SitePath, OpenSceneMode.Single);
        feet = Object.FindFirstObjectByType<FeetStandIn>(FindObjectsInactive.Include);
        arms = Object.FindFirstObjectByType<ArmRig>(FindObjectsInactive.Include);
        hands = Object.FindFirstObjectByType<ControllerHands>(FindObjectsInactive.Include);
        handGloves = Object.FindFirstObjectByType<HandGloves>(FindObjectsInactive.Include);
        var director = Object.FindFirstObjectByType<FilmDirector>(FindObjectsInactive.Include);
        Assert.IsNotNull(feet, "FeetStandIn in the scene");
        Assert.IsNotNull(arms, "W2.3: ArmRig in the scene");
        Assert.IsNotNull(hands, "ControllerHands in the scene");
        Assert.IsNotNull(director, "FilmDirector in the scene");
        watch = new SerializedObject(director).FindProperty("watch").objectReferenceValue as Wristwatch;
        Assert.IsNotNull(watch, "FilmDirector.watch");
        head = new SerializedObject(feet).FindProperty("head").objectReferenceValue as Transform;
        Assert.IsNotNull(head, "FeetStandIn.head");
    }

    [OneTimeTearDown]
    public void CloseScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

    [TearDown]
    public void TearDown()
    {
        if (hands != null)
        {
            hands.ControllerOverride = null;
            hands.TrackedOverride = null;
            hands.Dressed = false;
        }
        if (watch != null) watch.HandOverride = null;
        if (feet != null) feet.Hidden = false;
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == name) return t;
        }
        return null;
    }

    static bool AnyDrawn(Transform root) =>
        root != null && root.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled && r.gameObject.activeInHierarchy);

    /// <summary>Both controllers held (or only those given), no tracked hand, the dream on.</summary>
    void HoldControllers(bool left = true, bool right = true)
    {
        hands.Dressed = true;
        hands.TrackedOverride = r => (false, default(HandFrame));
        hands.ControllerOverride = r => r ? right : left;
        watch.HandOverride = () => (false, default(HandFrame));
        watch.Worn = true;
    }

    void Frame()
    {
        hands.Refresh();
        feet.Follow(Dt);
        arms.Pose(feet);
        watch.Place();
    }

    void StandStill(Vector3 neck, Quaternion rotation, float seconds)
    {
        for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
        {
            head.SetPositionAndRotation(neck + rotation * new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward), rotation);
            Frame();
        }
    }

    /// <summary>Hands resting in front of the body, below the eyes.</summary>
    void HandsInFront()
    {
        hands.LeftAnchor.SetPositionAndRotation(head.position + new Vector3(-0.2f, -0.45f, 0.3f), Quaternion.identity);
        hands.RightAnchor.SetPositionAndRotation(head.position + new Vector3(0.2f, -0.45f, 0.3f), Quaternion.identity);
    }

    static Vector3 Standing => new Vector3(0f, NeckHeight, -0.6f);

    // ---- W2.1 / W2.2: the glove models ----

    [Test]
    public void W2_GloveModels_AreTheFbxOnes_UnderBothGloveRoots_WithTheGloveMaterial_TheLeftHasAWatchMount()
    {
        // "With the glove material": the gloves' own material (W2.1 allows one shared small texture or the palette), so
        // any material made for the gloves counts here; whether it should be the tracked hands' material (slice 2, A4:
        // "the same glove material as the hand gloves") is reported as an ambiguity, not asserted.
        var trackedGlove = typeof(HandGloves).GetField("glove", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(handGloves) as Material;
        Assert.IsNotNull(trackedGlove, "the tracked hands' glove material (HandGloves)");
        foreach (bool right in new[] { false, true })
        {
            Transform root = right ? hands.RightGlove : hands.LeftGlove;
            string side = right ? "right" : "left";
            Assert.IsNotNull(root, $"the {side} glove root");
            string expected = right ? "Glove_Right.fbx" : "Glove_Left.fbx";
            var meshes = new List<(Mesh mesh, Renderer renderer)>();
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true)) meshes.Add((f.sharedMesh, f.GetComponent<Renderer>()));
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) meshes.Add((s.sharedMesh, s));
            var fromFbx = meshes.Where(m => m.mesh != null && AssetDatabase.GetAssetPath(m.mesh).EndsWith(expected, System.StringComparison.OrdinalIgnoreCase)).ToList();
            Assert.IsNotEmpty(fromFbx, $"W2.2: the {side} glove root shows the mesh of {expected} (found: " +
                string.Join(", ", meshes.Select(m => m.mesh == null ? "null" : AssetDatabase.GetAssetPath(m.mesh) + ":" + m.mesh.name)) + ")");
            foreach (var m in fromFbx)
            {
                Assert.IsNotNull(m.renderer, $"{side}: the glove mesh has a renderer");
                var materials = m.renderer.sharedMaterials.Where(x => x != null).ToArray();
                Assert.IsNotEmpty(materials, $"{side}: the glove model has a material");
                Assert.IsTrue(materials.All(x => x == trackedGlove || x.name.IndexOf("Glove", System.StringComparison.OrdinalIgnoreCase) >= 0),
                    $"W2.2: the {side} glove model wears a glove material (has: {string.Join(", ", materials.Select(x => x.name))})");
                TestContext.WriteLine($"[Slice3Acceptance] {side} glove materials: {string.Join(", ", materials.Select(x => x.name))}; tracked hands: {trackedGlove.name}");
            }
            var builtIn = meshes.Where(m => m.mesh != null && AssetDatabase.GetAssetPath(m.mesh).StartsWith("Library/unity default resources")).ToList();
            Assert.IsEmpty(builtIn, $"W2.2: no primitive glove parts left under the {side} glove root");
        }
        Assert.IsNotNull(FindDeep(hands.LeftGlove, "WatchMount"), "W2.1: the left glove carries a WatchMount");
    }

    [Test]
    public void W2_ControllerCase_TheWatchStaysWithin5mmOfTheLeftGlovesWatchMount_OverAMovingGlovePath()
    {
        HoldControllers();
        Transform mount = FindDeep(hands.LeftGlove, "WatchMount");
        Assert.IsNotNull(mount, "the left glove's WatchMount");
        Transform model = watch.transform.Find("Model") ?? watch.transform;
        StandStill(Standing, Quaternion.identity, 0.5f);
        Vector3 centre = head.position + new Vector3(-0.2f, -0.35f, 0.35f);
        float worst = 0f;
        Vector3 firstMount = mount.position;
        float mountTravel = 0f;
        for (int i = 0; i < 144; i++)
        {
            float a = i * 2f * Mathf.PI / 72f;
            hands.LeftAnchor.SetPositionAndRotation(centre + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.5f * Mathf.Sin(2f * a)) * 0.15f,
                Quaternion.Euler(40f * Mathf.Sin(a), 60f * Mathf.Cos(a), 70f * Mathf.Sin(0.5f * a)));
            hands.RightAnchor.SetPositionAndRotation(head.position + new Vector3(0.2f, -0.45f, 0.3f), Quaternion.identity);
            Frame();
            Assert.IsTrue(AnyDrawn(hands.LeftGlove), $"frame {i}: the left glove shows");
            // Showing the Model is the watch's frame loop (the scene saves it hidden); placing it is what is measured.
            Assert.IsTrue(watch.Place(), $"frame {i}: the watch is placed on the held left controller");
            worst = Mathf.Max(worst, Vector3.Distance(model.position, mount.position));
            mountTravel = Mathf.Max(mountTravel, Vector3.Distance(mount.position, firstMount));
        }
        Assert.Greater(mountTravel, 0.1f, "test: the glove moved along its path");
        Assert.Less(worst, 0.005f, $"W2.2: the watch is up to {worst * 1000f:0.0} mm from the left glove's WatchMount");
    }

    // ---- W2.3: the arms ----

    void ReachTo(bool right, Vector3 direction, float distance)
    {
        Transform anchor = right ? hands.RightAnchor : hands.LeftAnchor;
        Transform sleeveEnd = FindDeep(right ? hands.RightGlove : hands.LeftGlove, "SleeveEnd");
        Assert.IsNotNull(sleeveEnd, $"the {(right ? "right" : "left")} glove's SleeveEnd");
        for (int k = 0; k < 3; k++)
        {
            Vector3 desired = feet.ShoulderPoint(right) + direction.normalized * distance;
            Frame();
            anchor.position += desired - sleeveEnd.position;
            Frame();
        }
    }

    static float Length(Transform segment) => Vector3.Distance(segment.position, segment.TransformPoint(Vector3.up));

    [TestCase(true, 0.85f)]
    [TestCase(true, 0.95f)]
    [TestCase(false, 0.85f)]
    [TestCase(false, 0.95f)]
    public void W2_3_InReach_TheForearmsEndMeetsTheGlovesSleeveEndWithin1cm(bool right, float partOfReach)
    {
        HoldControllers();
        HandsInFront();
        StandStill(Standing, Quaternion.identity, 1f);
        float x = right ? 1f : -1f;
        ReachTo(right, new Vector3(0.3f * x, -0.5f, 0.8f), partOfReach * Reach);
        Transform sleeveEnd = FindDeep(right ? hands.RightGlove : hands.LeftGlove, "SleeveEnd");
        Vector3 shoulder = feet.ShoulderPoint(right);
        Assert.AreEqual(partOfReach * Reach, Vector3.Distance(shoulder, sleeveEnd.position), 0.005f, "test: the SleeveEnd this far from the shoulder");
        Assert.IsTrue(arms.Shown(right), "the arm shows with its glove");
        Assert.Less(Vector3.Distance(arms.End(right), sleeveEnd.position), 0.01f, "W2.3: the forearm's end meets the glove's SleeveEnd within 1 cm");
        Transform upper = arms.UpperArm(right), fore = arms.Forearm(right);
        Assert.IsNotNull(upper, "the upper arm segment");
        Assert.IsNotNull(fore, "the forearm segment");
        // The drawn sleeves: unit-length meshes along +y from their near joint (W2.1), stretched.
        Assert.Less(Vector3.Distance(upper.position, shoulder), 0.01f, "the upper arm starts at the shoulder");
        Assert.Less(Vector3.Distance(fore.TransformPoint(Vector3.up), sleeveEnd.position), 0.01f,
            "W2.3: the drawn forearm ends at the glove's SleeveEnd within 1 cm");
        Assert.Less(Vector3.Distance(upper.TransformPoint(Vector3.up), fore.position), 0.01f, "the two segments meet at the elbow");
        Assert.LessOrEqual(Length(upper), UpperArm * (1f + Stretch) + 1e-3f, "not stretched in reach");
        Assert.LessOrEqual(Length(fore), Forearm * (1f + Stretch) + 1e-3f, "not stretched in reach");
    }

    // Changed with the headset verdict of 2026-12-16 ("the sleeve end hangs open away from the glove"): at 115 % of the
    // reach the sleeve now still meets the glove (the shoulder comes forward, the hem slides back along the cuff, the
    // bones stretch up to 15 %); it ends short only beyond ArmRig.ReachLimit, here 5 cm past it.
    [TestCase(true)]
    [TestCase(false)]
    public void W2_3_At115PercentOfReach_TheSleeveMeetsTheGlove_BeyondTheReachLimitItEndsShort_NoSegmentOver15Percent(bool right)
    {
        HoldControllers();
        HandsInFront();
        StandStill(Standing, Quaternion.identity, 1f);
        float x = right ? 1f : -1f;
        Transform sleeveEnd = FindDeep(right ? hands.RightGlove : hands.LeftGlove, "SleeveEnd");
        Transform upper = arms.UpperArm(right), fore = arms.Forearm(right);
        ReachTo(right, new Vector3(0.3f * x, -0.3f, 0.9f), 1.15f * Reach);
        Vector3 shoulder = feet.ShoulderPoint(right);
        Assert.AreEqual(1.15f * Reach, Vector3.Distance(shoulder, sleeveEnd.position), 0.005f, "test: the SleeveEnd at 115 % of the reach");
        Vector3 drawnEnd = fore.TransformPoint(Vector3.up);
        Vector3 cuffAxis = (right ? hands.RightGlove : hands.LeftGlove).forward;   // the glove root's +z: to the fingers
        Vector3 back = sleeveEnd.position - cuffAxis * feet.Settings.armCuffSlide;
        float gap = DistanceToSegment(drawnEnd, back, sleeveEnd.position);
        Assert.Less(gap, 0.005f, $"at 115 % the sleeve's end is {gap * 100f:0.0} cm off the glove's cuff");
        Assert.LessOrEqual(Length(upper), UpperArm * (1f + Stretch) + 1e-3f, $"the upper arm is drawn {Length(upper):0.000} m long (at most 15 % more)");
        Assert.LessOrEqual(Length(fore), Forearm * (1f + Stretch) + 1e-3f, $"the forearm is drawn {Length(fore):0.000} m long (at most 15 % more)");

        float beyond = ArmRig.ReachLimit(feet.Settings) + 0.05f;
        ReachTo(right, new Vector3(0.3f * x, -0.3f, 0.9f), beyond);
        drawnEnd = fore.TransformPoint(Vector3.up);
        Assert.Greater(Vector3.Distance(drawnEnd, sleeveEnd.position), 0.01f, "beyond the reach limit the sleeve ends short of the glove");
        Assert.Less(Vector3.Distance(shoulder, drawnEnd), Vector3.Distance(shoulder, sleeveEnd.position) - 0.01f, "short: between the shoulder and the glove");
        Assert.LessOrEqual(Length(upper), UpperArm * (1f + Stretch) + 1e-3f, "beyond: the upper arm at most 15 % longer");
        Assert.LessOrEqual(Length(fore), Forearm * (1f + Stretch) + 1e-3f, "beyond: the forearm at most 15 % longer");
    }

    static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(p, a + ab * t);
    }

    [Test]
    public void W2_3_TheArmsAreHiddenWhenTheGlovesAreHidden_AndAfterTheKick()
    {
        HoldControllers();
        HandsInFront();
        StandStill(Standing, Quaternion.identity, 0.5f);
        Assert.IsTrue(AnyDrawn(arms.UpperArm(true)) && AnyDrawn(arms.Forearm(true)), "test: with both controllers held the right arm shows");
        Assert.IsTrue(AnyDrawn(arms.UpperArm(false)) && AnyDrawn(arms.Forearm(false)), "test: and the left");

        HoldControllers(left: true, right: false);
        HandsInFront();
        StandStill(Standing, Quaternion.identity, 0.2f);
        Assert.IsFalse(AnyDrawn(hands.RightGlove), "test: the right glove hides without its controller");
        Assert.IsFalse(AnyDrawn(arms.UpperArm(true)) || AnyDrawn(arms.Forearm(true)), "W2.3: the right arm hides with its glove");
        Assert.IsFalse(arms.Shown(true), "ArmRig says so too");
        Assert.IsTrue(AnyDrawn(arms.UpperArm(false)) && AnyDrawn(arms.Forearm(false)), "the left arm still shows with its glove");

        HoldControllers();
        hands.Dressed = false;
        StandStill(Standing, Quaternion.identity, 0.2f);
        Assert.IsFalse(AnyDrawn(hands.LeftGlove) || AnyDrawn(hands.RightGlove), "test: outside the dream the gloves hide");
        foreach (bool right in new[] { false, true })
            Assert.IsFalse(AnyDrawn(arms.UpperArm(right)) || AnyDrawn(arms.Forearm(right)), $"W2.3: the {(right ? "right" : "left")} arm hides with the gloves");

        HoldControllers();
        StandStill(Standing, Quaternion.identity, 0.2f);
        feet.Hidden = true;
        StandStill(Standing, Quaternion.identity, 0.2f);
        foreach (bool right in new[] { false, true })
            Assert.IsFalse(AnyDrawn(arms.UpperArm(right)) || AnyDrawn(arms.Forearm(right)), $"W2.3: after the kick (legs and torso hidden) the {(right ? "right" : "left")} arm is hidden");
    }

    [Test]
    public void W2_3_BuildNoteB_TheShouldersStayPutWhenTheHeadNods()
    {
        HoldControllers();
        HandsInFront();
        StandStill(Standing, Quaternion.identity, 1.5f);
        Vector3 left = feet.ShoulderPoint(false), right = feet.ShoulderPoint(true);
        Assert.AreEqual(0.38f, Vector3.Distance(left, right), 0.03f, "W2.3: the shoulders about 0.19 m to each side of the neck");
        float eyeY = Standing.y + FeetStandIn.NeckToEyeUp;
        Assert.AreEqual(eyeY - 0.18f, (left.y + right.y) * 0.5f, 0.03f, "W2.3: about 0.18 m under the eyes");
        var moved = new List<string>();
        foreach (float pitch in new[] { 30f, 60f, 85f, -30f })
        {
            StandStill(Standing, Quaternion.Euler(pitch, 0f, 0f), 0.5f);
            float dl = Vector3.Distance(feet.ShoulderPoint(false), left), dr = Vector3.Distance(feet.ShoulderPoint(true), right);
            if (Mathf.Max(dl, dr) > 0.01f) moved.Add($"nod {pitch}: {dl * 100f:0.0} / {dr * 100f:0.0} cm");
        }
        Assert.IsEmpty(moved, "build note B: the shoulders stay put when the head nods: " + string.Join("; ", moved));
    }

    [Test]
    public void W4_TheScenesFilmHasItsAudioWired_SoAnEarlyFallLineWouldPlay_AndTheSlotIsEmptyForNow()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>(FindObjectsInactive.Include);
        var audio = new SerializedObject(director).FindProperty("filmAudio").objectReferenceValue as FilmAudio;
        Assert.IsNotNull(audio, "FilmDirector.filmAudio: without it the early fall line is never asked for");
        Assert.IsNull(audio.EarlyFallLine, "W4: earlyFallLine null for now (an empty slot)");
        Assert.IsNotNull(director.Harness, "W3: the film knows the harness");
    }

    // ---- W2 test 5: the render budget ----

    static readonly Vector3 BedroomOrigin = new Vector3(0f, 0f, -600f);

    [Test]
    public void W2_RenderBudget_TheSiteStaysUnder250kTriangles()
    {
        int site = 0, dynamicRenderers = 0, copies = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null);
            if (mesh == null) continue;
            // The gloves' and legs' skinned copies, built once an earlier test in this fixture posed the body, stand in for
            // source renderers counted here already (SiteSceneTests.IsBuiltSkinnedCopy).
            if (SiteSceneTests.IsBuiltSkinnedCopy(r)) { copies += mesh.triangles.Length / 3; continue; }
            if (!GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic)) dynamicRenderers++;
            if (Vector3.Distance(r.transform.position, BedroomOrigin) < 50f) continue;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) site += (int)(mesh.GetIndexCount(sub) / 3);
        }
        // The resting heap and the held harness are never shown at the same time (HarnessGrab swaps them): counted as
        // one item, the larger of the two (harness v3, 2026-12-17).
        site -= SiteSceneTests.HarnessPairSmaller();
        TestContext.WriteLine($"[Slice3Acceptance] site triangles={site} non-static mesh renderers={dynamicRenderers} skinned copies skipped={copies}");
        Debug.Log($"[Slice3Acceptance] site triangles={site} non-static mesh renderers={dynamicRenderers} skinned copies skipped={copies}");
        Assert.Less(site, 250000, "W2 test 5: the site under 250k triangles");
    }
}

/// <summary>The contract's slice 3 numbers in the PrototypeSettings .cs defaults and in the shipped asset.</summary>
public class Slice3AcceptanceSettingsTests
{
    static void Check(PrototypeSettings s, string where)
    {
        Assert.IsTrue(s.smoothTurn, $"{where}: W1.3 smoothTurn true by default");
        Assert.AreEqual(90f, s.smoothTurnSpeed, 1e-4f, $"{where}: W1.3 90 degrees/s at full deflection");
        Assert.AreEqual(0.15f, s.turnDeadZone, 1e-4f, $"{where}: W1.3 dead zone 0.15");
        Assert.That(s.turnEase, Is.InRange(0.05f, 0.15f), $"{where}: W1.3 the rate eased over about 0.1 s");
        Assert.AreEqual(1.5f, s.hintDistance, 1e-4f, $"{where}: W1.1 1.5 m along the head's forward");
        Assert.AreEqual(0.12f, s.hintBelowGaze, 1e-4f, $"{where}: W1.1 0.12 m below the gaze line");
        Assert.AreEqual(-55f, s.hintPitchMin, 1e-4f, $"{where}: W1.1 pitch clamped to -55");
        Assert.AreEqual(35f, s.hintPitchMax, 1e-4f, $"{where}: W1.1 pitch clamped to +35");
        Assert.That(s.hintFollowLag, Is.InRange(0.25f, 0.45f), $"{where}: W1.1 a lag of about 0.35 s");
        Assert.That(s.hintArrowLength, Is.InRange(0.25f, 0.35f), $"{where}: W1.2 the arrow about 0.3 m long");
        Assert.AreEqual(25f, s.hintArrowNearAngle, 1e-4f, $"{where}: W1.2 within 25 degrees it points in 3D");
        Assert.AreEqual(20f, s.hintArrowEdgeAngle, 1e-4f, $"{where}: W1.2 the 20 degree circle");
        Assert.AreEqual(0.30f, s.armUpper, 1e-4f, $"{where}: W2.3 upper arm 0.30 m");
        Assert.AreEqual(0.192f, s.armFore, 1e-4f, $"{where}: W2.3 forearm 0.192 m");
        // Headset verdict 2026-12-16: the sleeve must meet the glove out of reach too; the stretch went from 10 % to 15 %
        // (with the shoulder's and the cuff's slide, ArmRig.ReachLimit).
        Assert.AreEqual(0.15f, s.armStretch, 1e-4f, $"{where}: W2.3 stretch up to 15 % (headset verdict 2026-12-16)");
        Assert.AreEqual(0.2f, s.walkStepThreshold, 1e-4f, $"{where}: W2.4 about 0.2 m");
        Assert.AreEqual(35f, s.walkStepTurn, 1e-4f, $"{where}: W2.4 about 35 degrees");
        Assert.AreEqual(1.5f, s.harnessLookHold, 1e-4f, $"{where}: W3 held 1.5 s");
        Assert.AreEqual(30f, s.harnessLookAngle, 1e-4f, $"{where}: W3 looked at within 30 degrees");
        Assert.AreEqual(0.2f, s.harnessReach, 1e-4f, $"{where}: W3 within 0.2 m (0.15 until harness v3)");
        Assert.AreEqual(0.3f, s.harnessArriveHold, 1e-4f, $"{where}: harness v3, a grip held on the way takes after 0.3 s in reach");
        Assert.AreEqual(0.8f, s.harnessPinch, 1e-4f, $"{where}: W3 pinch over 0.8");
        Assert.AreEqual(0.4f, s.harnessReturnDistance, 1e-4f, $"{where}: W3 within 0.4 m of the pallet top");
        Assert.AreEqual(0.3f, s.harnessSettleTime, 1e-4f, $"{where}: W3 settles over 0.3 s");
        Assert.AreEqual(2f, s.harnessGoneAfter, 1e-4f, $"{where}: W3 gone after 2 s");
        Assert.AreEqual(0.55f, s.earlyFallSide, 1e-4f, $"{where}: W4 earlyFallSide 0.55 m (0.45 until the user feedback 2026-12-23)");
        Assert.AreEqual(0.6f, s.earlyFallDwell, 1e-4f, $"{where}: W4 earlyFallDwell 0.6 s");
        Assert.AreEqual(0.05f, s.earlyFallFromS, 1e-4f, $"{where}: W4 over the gap from s = 0.05");
        Assert.AreEqual(2f, s.earlyFallBlack, 1e-4f, $"{where}: W4 earlyFallBlack 2 s");
    }

    [Test]
    public void TheCsDefaults_HoldSlice3sNumbers()
    {
        var s = ScriptableObject.CreateInstance<PrototypeSettings>();
        try { Check(s, ".cs default"); }
        finally { Object.DestroyImmediate(s); }
    }

    [Test]
    public void TheShippedSettingsAsset_HoldsSlice3sNumbers()
    {
        var s = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        Assert.IsNotNull(s, "Assets/Settings/PrototypeSettings.asset");
        Check(s, "asset");
    }
}
