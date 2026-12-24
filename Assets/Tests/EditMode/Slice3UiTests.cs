// Edit mode checks of slice 3, W1 (docs/INTERACTION_PLAN.md, "Build contract, slice 3", "W1: hints that stay in view,
// smooth turn", "Tests (W1)"): the hint panel stays in view for any head pitch (point 1), the arrow points at a near
// target and towards an off-view one (2), the smooth turn (3) and the snap turn with smoothTurn false (4; the slice 2
// snap tests pin it too).
// A film is built around the controls as in Slice2WalkTests and never started by Unity: FilmDirector.StartRun is called
// by hand, the clock, the actions and the hint are stepped frame by frame. For the hint the voice is brought to its wait
// for `factory` and the hint shown; from then on only the hint is stepped, so no look of the head can complete the
// action, and the factory target is moved to wherever the arrow's target has to be. Expected values are the contract's
// numbers written out here, never read back from the settings or the code under test.
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class Slice3UiTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float StartS = -0.6f;

    // W1.1
    /// <summary>The panel's centre stays within this angle of the head's forward once the lag has settled, degrees.</summary>
    const float PanelInView = 30f;
    /// <summary>"once the lag has settled (1 s)".</summary>
    const float Settle = 1f;
    // W1.2
    const float NearAngle = 25f, ArrowAimTolerance = 10f, OffViewInside = 25f, ProjectedTolerance = 20f, ArrowLength = 0.3f;
    // Build note D (2026-12-16, eye probe): the near-mode arrow tilts at most this far into the depth, degrees.
    const float MaxTilt = 30f;
    // W1.3
    const float TurnDeadZone = 0.15f, FullTurnRate = 90f, FullTurnTolerance = 10f, MaxStepAt72 = 3f;
    // Slice 2 B1, kept with smoothTurn false
    const float SnapAngle = 30f;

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
    Transform rig, head, startSpot, plankStart, factory;

    [SetUp]
    public void SetUp()
    {
        // The defaults: smooth turn (W1.3), VoiceWaits, waitForever.
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);

        startSpot = Spot("StartSpot", new Vector3(0f, 0f, StartS));
        plankStart = Spot("PlankStart", Vector3.zero);
        // Far behind the start spot: a head looking ahead never looks at it while the voice comes to its wait.
        factory = Spot("FactoryTarget", new Vector3(0f, 10f, -100f));
        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, EyeHeight, -0.3f);

        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;
        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.Settings = settings;
        guided.FactoryTarget = factory;
        vignette = Make<ComfortVignette>("Vignette");
        SetPrivate(vignette, "settings", settings);
        placement = Make<RigPlacement>("Placement");
        SetPrivate(placement, "settings", settings);
        SetPrivate(placement, "rig", rig);
        SetPrivate(placement, "startSpot", startSpot);
        SetPrivate(placement, "head", head);
        SetPrivate(placement, "vignette", vignette);
        fader = Make<ViewFader>("Fader");
        director = Make<FilmDirector>("Director");
        SetPrivate(director, "settings", settings);
        SetPrivate(director, "timeline", timeline);
        SetPrivate(director, "placement", placement);
        SetPrivate(director, "head", head);
        SetPrivate(director, "fader", fader);
        director.Actions = guided;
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

    static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

    float HeadYaw() => Vector3.SignedAngle(Vector3.forward, Level(head.forward), Vector3.up);

    void StartRun()
    {
        director.StartRun();
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
        Assert.IsTrue(walk.Active, "the sticks work in a running walk-mode run");
    }

    /// <summary>The head turned in the world to this yaw (right positive) and pitch (up positive), degrees, no roll.</summary>
    void Face(float yaw, float pitchUp) => head.rotation = Quaternion.Euler(-pitchUp, yaw, 0f);

    /// <summary>A direction this far right and up of the head's forward, degrees, in the world.</summary>
    Vector3 OffGaze(float right, float up) => head.rotation * (Quaternion.Euler(-up, right, 0f) * Vector3.forward);

    /// <summary>
    /// Runs the film with the head looking ahead until the voice waits for `factory` and its hint shows; after this only
    /// the hint is stepped (<see cref="HintFor"/>).
    /// </summary>
    void ShowFactoryHint()
    {
        StartRun();
        Face(0f, 0f);
        int frames = 0;
        while (!(timeline.Holding && guided.HeldAction != null && guided.HeldAction.cue == "factory" && hint.Shown))
        {
            if (frames++ > 40000) Assert.Fail($"the hint for `factory` never showed: the clock is at {timeline.Time:0.00} s");
            timeline.Tick(Dt);
            guided.Step(Dt);
            hint.Step(Dt);
            if (timeline.Holding && guided.HeldAction != null && guided.HeldAction.cue != "factory")
            {
                Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait for `{guided.HeldAction?.cue}`");
                timeline.Tick(0f);
            }
        }
        Assert.AreEqual(ActionState.Open, guided.Find("factory").State, "test: `factory` is open while its hint shows");
    }

    /// <summary>Steps only the hint (the voice's wait and the actions stand still) for the given time.</summary>
    void HintFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++) hint.Step(Dt);
    }

    static float AngleOnViewPlane(Vector3 a, Vector3 b, Vector3 forward) =>
        Vector3.Angle(Vector3.ProjectOnPlane(a, forward), Vector3.ProjectOnPlane(b, forward));

    /// <summary>How far a direction tilts from the view plane towards the depth (the head's forward), degrees.</summary>
    float DepthTilt(Vector3 direction) => Mathf.Asin(Mathf.Clamp(Vector3.Dot(direction.normalized, head.forward), -1f, 1f)) * Mathf.Rad2Deg;

    // ---- Point 1: the hint panel stays in view ----

    [Test]
    public void TheHintPanel_CentreWithin30DegreesOfTheHeadForward_ForPitchMinus80ToPlus50_AndYaw0_90_180_After1s(
        [Values(-80f, -60f, -30f, 0f, 30f, 50f)] float pitch, [Values(0f, 90f, 180f)] float yaw)
    {
        ShowFactoryHint();
        Face(yaw, pitch);
        HintFor(Settle);
        Assert.IsTrue(hint.Shown, "the hint still shows");
        float off = Vector3.Angle(head.forward, hint.Panel.position - head.position);
        Assert.Less(off, PanelInView, $"W1.1: head pitch {pitch}, yaw {yaw}: the panel's centre is {off:0.0} degrees off the gaze");
        // Facing the eye: the text side (-z) towards the head.
        Assert.Less(Vector3.Angle(hint.Panel.forward, hint.Panel.position - head.position), 1f, "W1.1: facing the eye");
    }

    [Test]
    public void TheHintPanel_FollowsThePitchWithALag_NoSnapping_AndStaysAbout1point5mAway()
    {
        ShowFactoryHint();
        HintFor(Settle);
        float Pitch() => Vector3.SignedAngle(Level(hint.Panel.position - head.position), hint.Panel.position - head.position, -head.right);
        float before = Pitch();
        Face(0f, -50f);
        hint.Step(Dt);
        Assert.Less(Mathf.Abs(Pitch() - before), 5f, "W1.1: one frame after the head looks 50 degrees down the panel has not jumped (no head lock)");
        float last = Pitch();
        for (int i = 0; i < Mathf.RoundToInt(Settle / Dt); i++)
        {
            hint.Step(Dt);
            if (Mathf.Abs(Pitch() - last) > 3f) Assert.Fail($"frame {i}: the panel's pitch jumped {Pitch() - last:0.00} degrees (W1.1: smoothed, no snapping)");
            last = Pitch();
        }
        Assert.Less(Pitch(), before - 30f, "W1.1: and it has followed down");
        Assert.AreEqual(1.5f, Vector3.Distance(hint.Panel.position, head.position), 0.1f, "W1.1: about 1.5 m along the head's forward");
    }

    // ---- Point 2: the arrow ----

    [TestCase(10f, -5f, 3f)]
    [TestCase(-20f, 10f, 8f)]
    [TestCase(0f, -22f, 2f)]
    [TestCase(15f, 15f, 30f)]
    public void TheArrow_ForATargetWithin25Degrees_PointsAtItWithin10Degrees(float right, float up, float distance)
    {
        ShowFactoryHint();
        Face(0f, 0f);
        factory.position = head.position + OffGaze(right, up) * distance;
        Assert.Less(Vector3.Angle(head.forward, factory.position - head.position), NearAngle, "test: the target within 25 degrees");
        HintFor(Settle);
        Assert.IsFalse(hint.ArrowOffView, "W1.2: a target within 25 degrees is not off view");
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): its way on the view plane, at most 30 degrees into the depth.
        float angle = AngleOnViewPlane(hint.Arrow.forward, factory.position - hint.Arrow.position, head.forward);
        Assert.Less(angle, ArrowAimTolerance, $"W1.2: on the view plane the arrow points at the target ({angle:0.0} degrees off)");
        Assert.LessOrEqual(Mathf.Abs(DepthTilt(hint.Arrow.forward)), MaxTilt + 1f, $"W1.2: the arrow tilts {DepthTilt(hint.Arrow.forward):0.0} degrees into the depth");
        // Just under the text, inside the panel's frame.
        Vector3 local = hint.Panel.InverseTransformPoint(hint.Arrow.position);
        Assert.Less(local.y, 0f, "W1.2: under the text");
        Assert.Less(Mathf.Abs(local.x), 0.39f, "W1.2: inside the panel's frame (0.78 m wide)");
    }

    [TestCase("behind", 170f, 0f, 6f)]
    [TestCase("behind, the other side", -165f, 5f, 6f)]
    [TestCase("far left", -100f, 0f, 5f)]
    [TestCase("far right and up", 70f, 40f, 20f)]
    [TestCase("far down", 0f, -70f, 1.8f)]
    [TestCase("far down and left", -40f, -60f, 1.6f)]
    public void TheArrow_ForATargetOffView_SitsInside25Degrees_AndPointsTheTargetsWayOnTheViewPlane(string which, float right, float up, float distance)
    {
        ShowFactoryHint();
        Face(0f, 0f);
        factory.position = head.position + OffGaze(right, up) * distance;
        Vector3 toTarget = factory.position - head.position;
        Assert.Greater(Vector3.Angle(head.forward, toTarget), NearAngle, "test: the target further than 25 degrees off");
        HintFor(Settle);
        Assert.IsTrue(hint.ArrowOffView, $"W1.2: {which}: off view");
        float inside = Vector3.Angle(head.forward, hint.Arrow.position - head.position);
        Assert.Less(inside, OffViewInside, $"W1.2: {which}: the arrow is {inside:0.0} degrees off the gaze, inside 25");
        float projected = AngleOnViewPlane(hint.Arrow.forward, toTarget, head.forward);
        Assert.Less(projected, ProjectedTolerance, $"W1.2: {which}: on the view plane the arrow is {projected:0.0} degrees off the target's way");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TheArrow_ForATargetStraightBehind_PointsToTheSideTurnedLess(bool turnedRight)
    {
        ShowFactoryHint();
        // Turned one way 60 degrees and back while the hint shows.
        float side = turnedRight ? 1f : -1f;
        for (int i = 0; i <= 20; i++) { Face(side * 3f * i, 0f); hint.Step(Dt); }
        for (int i = 20; i >= 0; i--) { Face(side * 3f * i, 0f); hint.Step(Dt); }
        factory.position = head.position - head.forward * 6f;
        // Long enough for the arrow's smoothed frame to be back on the gaze (within the 2 degree cone of straight behind).
        HintFor(3f);
        Assert.IsTrue(hint.ArrowOffView, "straight behind is off view");
        float toRight = Vector3.Dot(Vector3.ProjectOnPlane(hint.Arrow.forward, head.forward).normalized, head.right);
        if (turnedRight) Assert.Less(toRight, -0.9f, "W1.2: turned right already: the arrow shows the left");
        else Assert.Greater(toRight, 0.9f, "W1.2: turned left already: the arrow shows the right");
    }

    [Test]
    public void TheArrow_IsAbout0point3mLong_AndMovesBetweenItsTwoPlacesWithoutAJump()
    {
        ShowFactoryHint();
        var mesh = hint.Arrow.GetComponent<MeshFilter>().sharedMesh;
        Assert.IsNotNull(mesh, "the arrow has a mesh");
        // "about 0.3 m": +-0.05 m.
        Assert.AreEqual(ArrowLength, mesh.bounds.size.z * hint.Arrow.lossyScale.z, 0.05f, "W1.2: about 0.3 m long");

        Face(0f, 0f);
        factory.position = head.position + OffGaze(10f, 0f) * 4f;
        HintFor(Settle);
        Assert.IsFalse(hint.ArrowOffView, "test: near");
        // The target jumps behind: the arrow goes to the edge over the panel's lag, never more than 8 cm in a frame.
        factory.position = head.position + OffGaze(-120f, 0f) * 4f;
        Vector3 last = hint.Arrow.position;
        for (int i = 0; i < Mathf.RoundToInt(Settle / Dt); i++)
        {
            hint.Step(Dt);
            if (Vector3.Distance(hint.Arrow.position, last) > 0.08f) Assert.Fail($"frame {i}: the arrow jumped {Vector3.Distance(hint.Arrow.position, last):0.000} m");
            last = hint.Arrow.position;
        }
        Assert.IsTrue(hint.ArrowOffView, "and it is off view now");
    }

    // ---- Build note D (supervisor, 2026-12-16, eye probe) ----

    [Test]
    public void BuildNoteD_ANearTargetDeadOnTheGazeLine_TheArrowPointsUpAtIt_NotTowardsTheEye()
    {
        // The harness held 0.5 m straight ahead: its way seen from the head is nothing, so the arrow used to point down.
        ShowFactoryHint();
        Face(0f, 0f);
        factory.position = head.position + head.forward * 0.5f;
        HintFor(Settle);
        Assert.IsFalse(hint.ArrowOffView, "test: near mode");
        Vector3 toEye = head.position - hint.Arrow.position;
        Assert.LessOrEqual(Vector3.Dot(hint.Arrow.forward, toEye), 0f, "the arrow has no part pointing towards the eye");
        float up = Vector3.Dot(hint.Arrow.forward, head.up);
        Assert.Greater(up, 0.7f, $"from under the text the arrow points up at the target (dot with the head's up {up:0.00})");
    }

    [Test]
    public void BuildNoteD_AFarTarget15DegreesBelowTheGaze_TheArrowTiltsAtMost30DegreesIntoTheDepth_AndPointsDown()
    {
        // The `step_on` mark in the probe: pointed at in 3D the arrow went 55 degrees into the depth and was seen end-on.
        ShowFactoryHint();
        Face(0f, 0f);
        factory.position = head.position + OffGaze(0f, -15f) * 4f;
        HintFor(Settle);
        Assert.IsFalse(hint.ArrowOffView, "test: near mode");
        float tilt = DepthTilt(hint.Arrow.forward);
        Assert.LessOrEqual(Mathf.Abs(tilt), MaxTilt + 1f, $"the arrow tilts {tilt:0.0} degrees into the depth (at most 30)");
        float down = AngleOnViewPlane(hint.Arrow.forward, -head.up, head.forward);
        Assert.Less(down, ArrowAimTolerance, $"on the view plane the arrow points down ({down:0.0} degrees off)");
    }

    [Test]
    public void BuildNoteD_ThePanelsBack_IsDrawnOverTheScene_BeforeTheText()
    {
        // Back, text and arrow one layer over the scene: a near sleeve hid the depth-tested back but not the text.
        ShowFactoryHint();
        hint.BuildOverSceneMaterials();
        var back = hint.Panel.Find("Back").GetComponent<MeshRenderer>().sharedMaterial;
        var text = hint.Panel.Find("Text").GetComponent<MeshRenderer>().sharedMaterial;
        var arrow = hint.Arrow.GetComponent<MeshRenderer>().sharedMaterial;
        Assert.IsNotNull(back, "the back has a material");
        Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.Always, back.GetFloat("unity_GUIZTestMode"), "the back does not test depth");
        Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.Always, arrow.GetFloat("unity_GUIZTestMode"), "the arrow does not test depth");
        Assert.Greater(back.renderQueue, 3000, "the back is drawn after the scene's transparents");
        Assert.Less(back.renderQueue, text.renderQueue, "the back is drawn before the text");
        Assert.LessOrEqual(back.renderQueue, arrow.renderQueue, "and not after the arrow");
        Assert.Less(back.color.r, 0.2f, "the back stays dark");
    }

    // ---- Point 3: the smooth turn ----

    void Turn(float x, int frames, List<float> steps = null)
    {
        for (int i = 0; i < frames; i++)
        {
            float before = HeadYaw();
            walk.Step(Dt, Vector2.zero, new Vector2(x, 0f));
            vignette.Step(Dt);
            steps?.Add(Mathf.DeltaAngle(before, HeadYaw()));
        }
    }

    [Test]
    public void SmoothTurn_IsTheDefault_InTheCodeAndTheShippedSettings()
    {
        var fresh = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(fresh);
        Assert.IsTrue(fresh.smoothTurn, "W1.3: smoothTurn true by default in the code");
        Assert.AreEqual(FullTurnRate, fresh.smoothTurnSpeed, 1e-4f, "W1.3: 90 degrees/s");
        Assert.AreEqual(TurnDeadZone, fresh.turnDeadZone, 1e-4f, "W1.3: dead zone 0.15");
        var shipped = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        Assert.IsNotNull(shipped, "Assets/Settings/PrototypeSettings.asset");
        Assert.IsTrue(shipped.smoothTurn, "W1.3: smoothTurn true in the settings asset");
        Assert.AreEqual(FullTurnRate, shipped.smoothTurnSpeed, 1e-4f, "W1.3: 90 degrees/s in the asset");
        Assert.AreEqual(TurnDeadZone, shipped.turnDeadZone, 1e-4f, "W1.3: dead zone 0.15 in the asset");
        Assert.AreEqual(0.2f, shipped.stickDeadZone, 1e-4f, "the walk keeps its 0.2 dead zone (slice 2 B1)");
        Assert.That(shipped.turnEase, Is.InRange(0.05f, 0.15f), "W1.3: the rate eased over about 0.1 s");
        Assert.AreEqual(1.5f, shipped.hintDistance, 1e-4f, "W1.1: 1.5 m along the head's forward");
        Assert.AreEqual(0.12f, shipped.hintBelowGaze, 1e-4f, "W1.1: 0.12 m below the gaze line");
        Assert.AreEqual(-55f, shipped.hintPitchMin, 1e-4f, "W1.1: pitch clamped to -55");
        Assert.AreEqual(35f, shipped.hintPitchMax, 1e-4f, "W1.1: and +35");
        Assert.AreEqual(0.35f, shipped.hintFollowLag, 0.05f, "W1.1: about 0.35 s of lag");
        Assert.AreEqual(NearAngle, shipped.hintArrowNearAngle, 1e-4f, "W1.2: 25 degrees");
        Assert.AreEqual(20f, shipped.hintArrowEdgeAngle, 1e-4f, "W1.2: the 20 degree circle");
        Assert.AreEqual(ArrowLength, shipped.hintArrowLength, 0.05f, "W1.2: about 0.3 m");
    }

    [Test]
    public void SmoothTurn_NoTurnInsideTheDeadZone()
    {
        StartRun();
        Face(0f, 0f);
        float start = HeadYaw();
        Turn(TurnDeadZone - 0.01f, 72);
        Turn(-(TurnDeadZone - 0.01f), 72);
        Assert.AreEqual(start, HeadYaw(), 1e-4f, "W1.3: no turn inside the 0.15 dead zone");
        Assert.AreEqual(0f, walk.TurnRate, 1e-6f, "and no rate");
        Turn(TurnDeadZone + 0.05f, 72);
        Assert.Greater(Mathf.DeltaAngle(start, HeadYaw()), 0.1f, "just outside it, it turns");
    }

    [Test]
    public void SmoothTurn_FullDeflectionFor1sTurns90Degrees_HalfTurnsLess_AboutTheHead()
    {
        StartRun();
        Face(0f, 0f);
        Vector3 at = head.position;
        float start = HeadYaw();
        Turn(1f, 72);
        float full = Mathf.DeltaAngle(start, HeadYaw());
        Assert.AreEqual(FullTurnRate, full, FullTurnTolerance, "W1.3: full deflection held 1 s turns 90 +- 10 degrees");
        Assert.AreEqual(0f, Level(head.position - at).magnitude, 1e-4f, "W1.3: about the head's vertical axis: the head stays put");
        Turn(0f, 36);

        float halfStart = HeadYaw();
        Turn(0.5f, 72);
        float half = Mathf.DeltaAngle(halfStart, HeadYaw());
        Assert.Greater(half, 1f, "half deflection turns");
        Assert.Less(half, full, "W1.3: half deflection turns less than full");
        Turn(0f, 36);

        float leftStart = HeadYaw();
        Turn(-1f, 72);
        Assert.AreEqual(-FullTurnRate, Mathf.DeltaAngle(leftStart, HeadYaw()), FullTurnTolerance, "full deflection to the left turns 90 degrees left");
    }

    [Test]
    public void SmoothTurn_NoFrameToFrameStepAbove3DegreesAt72fps_StartingStoppingOrReversing()
    {
        StartRun();
        Face(0f, 0f);
        var steps = new List<float>();
        Turn(1f, 72, steps);
        Turn(-1f, 72, steps);
        Turn(0f, 36, steps);
        Turn(0.6f, 10, steps);
        Turn(1f, 10, steps);
        Turn(0f, 36, steps);
        for (int i = 0; i < steps.Count; i++)
        {
            if (Mathf.Abs(steps[i]) > MaxStepAt72) Assert.Fail($"frame {i}: the view turned {steps[i]:0.00} degrees in one frame (W1.3: no step above 3)");
        }
        // The ease: the first frame at full deflection turns far less than a full-rate frame.
        Assert.Less(Mathf.Abs(steps[0]), 0.5f * FullTurnRate * Dt, "W1.3: the rate eases in (the start does not jerk)");
    }

    [Test]
    public void SmoothTurn_NarrowsTheVignette_InProportionToTheTurnRate()
    {
        StartRun();
        Face(0f, 0f);
        Turn(0f, 72);
        float rest = vignette.CurrentFov;
        Assert.IsFalse(vignette.Moving, "open while nothing turns");

        Turn(0.5f, 72);
        float half = vignette.CurrentFov;
        Turn(1f, 72);
        float full = vignette.CurrentFov;
        Assert.Less(half, rest, "W1.3: narrower while turning than at rest");
        Assert.Less(full, half, "W1.3: narrower the faster the turn (in proportion to the rate)");

        Turn(0f, 144);
        Assert.AreEqual(rest, vignette.CurrentFov, 0.5f, "open again once the turn has stopped");
    }

    // ---- Point 4: the snap turn with smoothTurn false ----

    [Test]
    public void SnapTurn_StillWorksWithSmoothTurnFalse()
    {
        settings.smoothTurn = false;
        StartRun();
        Face(0f, 0f);
        float start = HeadYaw();
        Turn(1f, 20);
        Assert.AreEqual(SnapAngle, Mathf.DeltaAngle(start, HeadYaw()), 0.01f, "slice 2 B1: one flick turns 30 degrees, once");
        Turn(0f, 2);
        Turn(-1f, 20);
        Assert.AreEqual(0f, Mathf.DeltaAngle(start, HeadYaw()), 0.01f, "and a flick the other way turns back");
        Assert.AreEqual(0f, walk.TurnRate, 1e-6f, "no smooth rate with the snap turn");
    }

    // ---- Review 2026-12-24: every hint stays on its panel ----

    [Test]
    public void Hints_BreakIntoLinesThatFitThePanel()
    {
        foreach (var cue in new[] { "palm", "factory", "watch", "alone", "harness", "must_cross", "plank", "step_on", "one_more" })
        {
            string text = Strings.HintFor(cue);
            string[] lines = HintDisplay.InLines(text).Split('\n');
            Assert.LessOrEqual(lines.Length, 2, $"`{cue}`: the panel has room for two lines");
            foreach (var line in lines)
                Assert.LessOrEqual(line.Length, 25, $"`{cue}`: \"{line}\" is as wide as the panel (0.78 m, about 2.8 cm a letter)");
            Assert.AreEqual(text, string.Join(" ", lines), $"`{cue}`: only the break is added");
        }
    }
}
