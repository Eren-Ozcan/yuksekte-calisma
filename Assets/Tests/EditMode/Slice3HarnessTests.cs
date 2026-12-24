// Edit mode checks of slice 3, W3 (docs/INTERACTION_PLAN.md, "W3: harness, take it, look at it, put it back", the five
// test points), on a stand-in: a pallet stack and a harness made of boxes, the slab top at y = 0, the start spot 0.6 m
// before the edge, the gap and the plank along +z as in the scene. The hands and the triggers are the HarnessGrab and
// GuidedActions test hooks; the clock, the detection and the harness are stepped by hand at 72 Hz.
// Expected numbers are the contract's written out here (0.2 m since harness v3, 1.5 s, 30 degrees, 0.4 m, 0.3 s, 2 s, 41.1 s), not read
// back from the settings. A second class checks the wiring in the built Site scene.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class Slice3HarnessTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float Reach = 0.2f;   // 0.15 until harness v3 (2026-12-17)
    const float LookHold = 1.5f;
    const float LookAngle = 30f;
    const float HoldPoint = 41.1f;
    const string HintText = "Sağındaki emniyet kemerini al ve incele";

    // The stand-in harness: a 0.4 x 0.06 x 0.3 m box lying on its pivot, on a 1.2 x 0.864 x 0.8 m stack.
    static readonly Vector3 StackAt = new Vector3(0.77f, 0f, -0.72f);
    const float StackTop = 0.864f;
    static readonly Vector3 HarnessOnStack = new Vector3(0f, StackTop, 0.10f);
    static readonly Vector3 HarnessSize = new Vector3(0.4f, 0.06f, 0.3f);

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    CueTable table;
    CueTimeline timeline;
    GuidedActions guided;
    HarnessGrab grab;
    HintDisplay hint;
    Transform rig, head, stack, harness, startSpot;
    PlankMotion plank;
    Vector3 restPosition;
    Quaternion restRotation;

    // The simulated hands.
    bool rightPresent, leftPresent;
    HandFrame rightFrame, leftFrame;
    HarnessGrab.GrabInput rightInput, leftInput;
    readonly List<(string cue, ActionState state)> completed = new List<(string, ActionState)>();

    [SetUp]
    public void SetUp()
    {
        completed.Clear();
        rightPresent = leftPresent = false;
        rightInput = leftInput = default;

        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);
        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;

        startSpot = new GameObject("StartSpot").transform;
        created.Add(startSpot.gameObject);
        startSpot.position = new Vector3(0f, 0f, -0.6f);

        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        rig.position = startSpot.position;
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0f, EyeHeight, 0f);

        // The plank: 7.2 m along +z from the start spot, lying on both slabs, its top 0.08 m above the slab.
        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        created.Add(plankObject);
        plankObject.name = "Plank";
        plankObject.transform.SetPositionAndRotation(new Vector3(0f, 0.04f, 3f), Quaternion.identity);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;

        stack = new GameObject("PalletStack").transform;
        created.Add(stack.gameObject);
        stack.position = StackAt;
        var stackBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stackBox.transform.SetParent(stack, false);
        stackBox.transform.localPosition = new Vector3(0f, StackTop / 2f, 0f);
        stackBox.transform.localScale = new Vector3(1.2f, StackTop, 0.8f);

        harness = new GameObject("Harness").transform;
        harness.SetParent(stack, false);
        harness.localPosition = HarnessOnStack;
        harness.localRotation = Quaternion.Euler(0f, 20f, 0f);
        var harnessBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
        harnessBox.transform.SetParent(harness, false);
        harnessBox.transform.localPosition = new Vector3(0f, HarnessSize.y / 2f, 0f);
        harnessBox.transform.localScale = HarnessSize;
        restPosition = harness.position;
        restRotation = harness.rotation;

        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.Settings = settings;
        guided.RightHandOverride = () => (false, default);
        guided.LeftHandOverride = () => (false, default);
        guided.Completed += a => completed.Add((a.cue, a.State));

        grab = Make<HarnessGrab>("HarnessGrab");
        grab.Settings = settings;
        grab.Timeline = timeline;
        grab.Target = harness;
        grab.StartSpot = startSpot;
        grab.Plank = plank;
        grab.Actions = guided;
        grab.Allowed = true;
        grab.HandOverride = right => right ? (rightPresent, rightFrame) : (leftPresent, leftFrame);
        grab.InputOverride = right => right ? rightInput : leftInput;
        guided.Harness = grab;

        hint = Make<HintDisplay>("HintDisplay");
        hint.Actions = guided;
        hint.Settings = settings;
        hint.Head = head;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    float Cue(string name) => table.TimeOf(name);

    /// <summary>
    /// A right or left hand frame whose palm centre is at the given point, turned by the given rotation (identity:
    /// fingers along +z, palm down).
    /// </summary>
    static HandFrame Hand(Vector3 palm, Quaternion turn, bool right)
    {
        float side = right ? 1f : -1f;
        // HandFrame.From puts the palm centre 0.55 of the way to the knuckles and 0.015 m out of the palm.
        Vector3 toIndex = turn * new Vector3(-0.035f * side, 0f, 0.09f), toLittle = turn * new Vector3(0.035f * side, 0f, 0.08f);
        Vector3 down = turn * Vector3.down;
        Vector3 wrist = palm - 0.55f * 0.5f * (toIndex + toLittle) - down * 0.015f;
        return HandFrame.From(wrist, wrist + toIndex, wrist + toLittle, right);
    }

    void RightHandAt(Vector3 palm, Quaternion turn)
    {
        rightPresent = true;
        rightFrame = Hand(palm, turn, true);
    }

    void PressRight(bool index = true, bool hand = false, float pinch = 0f) => rightInput = new HarnessGrab.GrabInput(hand, index, pinch);
    void LetGoRight() => rightInput = default;

    /// <summary>One frame: the clock, the detection, the harness, the hint.</summary>
    void Frame()
    {
        timeline.Tick(Dt);
        guided.Step(Dt);
        grab.Step(Dt);
        hint.Step(Dt);
    }

    void RunFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++) Frame();
    }

    void RunTo(float time)
    {
        int frames = 0;
        while (timeline.Time < time - 1e-4f)
        {
            if (frames++ > 40000) Assert.Fail($"the clock never reached {time:0.00} s; it stands at {timeline.Time:0.00} s");
            Frame();
        }
    }

    /// <summary>The clock alone (no actions begun): nothing holds.</summary>
    void PlayClockOnly(float to)
    {
        timeline.Play();
        RunTo(to);
    }

    /// <summary>A point straight above the harness box's top face, this far above it.</summary>
    Vector3 AboveTheHarness(float distance) => harness.TransformPoint(new Vector3(0f, HarnessSize.y, 0f)) + Vector3.up * distance;

    /// <summary>Press, step a frame, report whether it was taken, then let go and step again (release).</summary>
    bool TryTake(Vector3 palm, HarnessGrab.GrabInput input)
    {
        RightHandAt(palm, Quaternion.identity);
        rightInput = input;
        Frame();
        bool taken = grab.Held;
        LetGoRight();
        Frame();
        return taken;
    }

    void Take(Vector3 palm, Quaternion turn)
    {
        RightHandAt(palm, turn);
        LetGoRight();
        Frame();
        PressRight();
        Frame();
        Assert.IsTrue(grab.Held, "test setup: the harness is taken");
    }

    // ---- Test point 1: only within 0.2 m (0.15 before harness v3) and only in the window ----

    [Test]
    public void Take_OnlyWithin20cm_OnlyInTheWindow_ByEitherTriggerOrAPinchOver08()
    {
        var index = new HarnessGrab.GrabInput(false, true);
        PlayClockOnly(Cue("harness") - 0.5f);
        Assert.IsFalse(TryTake(AboveTheHarness(0f), index), "before `harness`: the window is not open, no take");

        RunTo(Cue("harness") + 0.5f);
        Assert.AreEqual(Reach + 0.01f, grab.DistanceTo(AboveTheHarness(Reach + 0.01f)), 1e-4f, "test setup: 0.21 m from the harness box");
        Assert.IsFalse(TryTake(AboveTheHarness(Reach + 0.01f), index), "the palm 0.21 m from the harness: out of reach, no take");
        Assert.IsTrue(grab.Current == HarnessGrab.Pose.Resting, "still on the pallets");
        Assert.AreEqual(0f, Vector3.Distance(harness.position, restPosition), 1e-6f, "not moved by a miss");
        Assert.IsTrue(TryTake(AboveTheHarness(Reach - 0.01f), index), "0.19 m: in reach, the index trigger takes it");
        RunFor(0.5f);   // let go next to the pallets: it settles back
        Assert.IsTrue(TryTake(AboveTheHarness(Reach - 0.01f), new HarnessGrab.GrabInput(true, false)), "the hand trigger takes it too");
        RunFor(0.5f);
        Assert.IsFalse(TryTake(AboveTheHarness(0.05f), new HarnessGrab.GrabInput(false, false, 0.79f)), "a tracked hand's pinch of 0.79: no take");
        Assert.IsTrue(TryTake(AboveTheHarness(0.05f), new HarnessGrab.GrabInput(false, false, 0.81f)), "a pinch of 0.81 takes it");
        RunFor(0.5f);

        // Harness v3: a trigger already held while the hand comes near takes it once the hand has stayed in reach 0.3 s.
        RightHandAt(AboveTheHarness(0.5f), Quaternion.identity);
        PressRight();
        RunFor(0.5f);
        Assert.IsFalse(grab.Held, "held out of reach: nothing");
        RightHandAt(AboveTheHarness(0.02f), Quaternion.identity);
        RunFor(0.25f);
        Assert.IsFalse(grab.Held, "a trigger held since before the hand came near: not yet after 0.25 s in reach");
        RunFor(0.1f);
        Assert.IsTrue(grab.Held, "held in reach for 0.3 s: taken");
        LetGoRight();
        RunFor(0.5f);
        // In and out of reach restarts the count.
        RightHandAt(AboveTheHarness(0.5f), Quaternion.identity);
        PressRight();
        Frame();
        RightHandAt(AboveTheHarness(0.02f), Quaternion.identity);
        RunFor(0.2f);
        RightHandAt(AboveTheHarness(0.5f), Quaternion.identity);
        Frame();
        RightHandAt(AboveTheHarness(0.02f), Quaternion.identity);
        RunFor(0.2f);
        Assert.IsFalse(grab.Held, "0.2 s, out, 0.2 s: the 0.3 s in reach must be in one go");
        LetGoRight();
        Frame();

        // Not in a run that does not allow it (FixedFilm, Idle).
        grab.Allowed = false;
        Assert.IsFalse(TryTake(AboveTheHarness(0f), index), "not allowed in this run: no take");
        grab.Allowed = true;

        // The window of `harness` runs to `nobody`: after `must_cross` a fresh press still takes it, after `nobody` not.
        RunTo(Cue("must_cross") + 0.2f);
        Assert.IsTrue(TryTake(AboveTheHarness(0f), index), "after `must_cross`, before `nobody`: still in the window");
        RunFor(0.5f);
        RunTo(Cue("nobody") + 0.2f);
        Assert.IsFalse(TryTake(AboveTheHarness(0f), index), "after `nobody` the window is closed: no take");
    }

    [Test]
    public void Take_TheOtherHandCanTakeItOver_AndOnlyTheInputThatTookItLetsItGo()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        Assert.IsTrue(grab.HeldInRight, "in the right hand");
        // The hand trigger pressed and let go while the index trigger took it: still held.
        PressRight(index: true, hand: true);
        Frame();
        PressRight(index: true, hand: false);
        Frame();
        Assert.IsTrue(grab.Held, "the hand trigger was not what took it: letting it go changes nothing");

        leftPresent = true;
        leftFrame = Hand(grab.Centre + Vector3.left * 0.05f, Quaternion.identity, false);
        leftInput = new HarnessGrab.GrabInput(true, false);
        Frame();
        Assert.IsTrue(grab.Held && !grab.HeldInRight, "the left hand's trigger in reach takes it over");
        LetGoRight();
        RunFor(0.2f);
        Assert.IsTrue(grab.Held, "the right hand letting go no longer matters");
    }

    // ---- Test point 2: held, it keeps its grab offset through a turn of the hand ----

    [Test]
    public void Held_KeepsItsGrabOffsetToTheHand_ThroughATurnAndAMoveOfTheHand()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Vector3 palm = AboveTheHarness(0.03f) + new Vector3(0.08f, 0f, -0.05f);
        Quaternion turn0 = Quaternion.Euler(10f, -30f, 5f);
        Take(palm, turn0);
        Quaternion hand0 = ControllerHands.GloveRotation(rightFrame);
        Vector3 offset = Quaternion.Inverse(hand0) * (harness.position - rightFrame.Wrist);
        Quaternion offsetRotation = Quaternion.Inverse(hand0) * harness.rotation;

        // Turn the hand 120 degrees about its own fingers and 70 about the vertical, and bring it up to the eyes.
        var path = new[]
        {
            (palm + new Vector3(-0.1f, 0.2f, 0f), Quaternion.Euler(0f, 30f, 0f) * turn0),
            (palm + new Vector3(-0.3f, 0.5f, -0.1f), Quaternion.Euler(0f, 70f, 0f) * turn0 * Quaternion.Euler(0f, 0f, 120f)),
            (head.position + new Vector3(0.1f, -0.25f, 0.35f), Quaternion.Euler(-40f, 70f, 0f) * turn0 * Quaternion.Euler(0f, 0f, 120f)),
        };
        foreach (var (at, turn) in path)
        {
            RightHandAt(at, turn);
            PressRight();
            Frame();
            Quaternion hand = ControllerHands.GloveRotation(rightFrame);
            Assert.IsTrue(grab.Held, "still held");
            Assert.Less(Vector3.Distance(rightFrame.Wrist + hand * offset, harness.position), 1e-4f, "its position keeps the offset to the hand");
            Assert.Less(Quaternion.Angle(hand * offsetRotation, harness.rotation), 0.05f, "its turn keeps the offset to the hand");
        }
    }

    // ---- Test point 3: put back, dropped, slipped ----

    [Test]
    public void Released_NearThePallets_IsBackAtItsRestPose_Within035s()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        // Lifted 0.25 m and turned: its pivot is now well off where it lay, but inside the 0.4 m.
        RightHandAt(AboveTheHarness(0.02f) + new Vector3(0f, 0.25f, 0f), Quaternion.Euler(30f, 50f, 0f));
        PressRight();
        Frame();
        float off = Vector3.Distance(harness.position, restPosition);
        Assert.Greater(off, 0.15f, "test setup: well off its place");
        Assert.Less(grab.DistanceToPalletTop(harness.position), 0.4f, "test setup: inside 0.4 m of the pallet top");
        LetGoRight();
        Frame();
        Assert.AreEqual(HarnessGrab.Pose.Settling, grab.Current, "let go within 0.4 m of its place: it settles back");
        RunFor(0.2f);
        Assert.Greater(Vector3.Distance(harness.position, restPosition), 1e-3f, "a settle, not a jump: still on its way after 0.2 s");
        RunFor(0.15f - Dt);
        Assert.AreEqual(HarnessGrab.Pose.Resting, grab.Current, "back within 0.35 s");
        Assert.Less(Vector3.Distance(harness.position, restPosition), 1e-4f, "at its rest position");
        Assert.Less(Quaternion.Angle(harness.rotation, restRotation), 0.05f, "and its rest turn");

        // "Within 0.4 m of the pallet top": 0.3 m over the stack's far corner, more than 0.4 m from where it lay.
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(StackAt + new Vector3(0.55f, StackTop + 0.3f + 0.08f, 0.33f), Quaternion.identity);
        PressRight();
        Frame();
        Assert.Greater(Vector3.Distance(harness.position, restPosition), 0.4f, "test setup: more than 0.4 m from where it lay");
        Assert.AreEqual(0.3f, grab.DistanceToPalletTop(harness.position), 0.02f, "test setup: about 0.3 m over the pallet top");
        LetGoRight();
        RunFor(0.35f);
        Assert.AreEqual(HarnessGrab.Pose.Resting, grab.Current, "over the pallet top: it settles back to its place there");
        Assert.Less(Vector3.Distance(harness.position, restPosition), 1e-4f, "at its rest position");
    }

    [Test]
    public void Released_OverTheSlab_FallsStraightDown_AndLiesFlatOnTheSlab()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        // Over the slab, left of the walk to the plank: far from the pallets, not over the plank, not over the gap.
        Vector3 over = new Vector3(-0.7f, 1.3f, -1.1f);
        RightHandAt(over, Quaternion.Euler(60f, 80f, -20f));
        PressRight();
        Frame();
        Vector3 at = harness.position;
        Assert.Greater(Vector3.Distance(at, restPosition), 0.4f, "test setup: more than 0.4 m from its place");
        LetGoRight();
        Frame();
        Assert.AreEqual(HarnessGrab.Pose.Falling, grab.Current, "let go away from the pallets: it falls");
        Assert.AreEqual(HarnessGrab.Surface.Slab, grab.LandsOn, "onto the slab");
        float fallTime = Mathf.Sqrt(2f * at.y / 9.8f);
        RunFor(fallTime * 0.5f);
        Assert.AreEqual(HarnessGrab.Pose.Falling, grab.Current, "still falling half way (gravity, not a jump)");
        Assert.Less(Vector3.Distance(new Vector3(at.x, 0f, at.z), new Vector3(harness.position.x, 0f, harness.position.z)), 1e-4f, "straight down");
        RunFor(fallTime * 0.5f + 0.2f);
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "landed");
        Assert.AreEqual(0f, harness.position.y, 1e-4f, "its pivot (the side it lay on on the pallets) on the slab top");
        Assert.Less(Vector3.Angle(harness.up, restRotation * Vector3.up), 0.05f, "flat: upright as it lay on the pallets");
        Assert.IsTrue(grab.Shown, "still there");
    }

    [Test]
    public void Released_OverThePlank_LiesOnItsTop_AboveTheStack_OnTheStack()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        // Low over the plank's near end, left of its middle: more than 0.4 m from the pallet top (the stack stands just
        // right of the plank, so higher up the plank's end is within 0.4 m of the pallets and the harness goes back there).
        RightHandAt(new Vector3(-0.1f, 0.6f, -0.1f), Quaternion.identity);
        PressRight();
        Frame();
        Assert.Greater(grab.DistanceToPalletTop(harness.position), 0.4f, "test setup: more than 0.4 m from the pallet top");
        LetGoRight();
        RunFor(1f);
        Assert.AreEqual(HarnessGrab.Surface.Plank, grab.LandsOn, "over the plank's near end: onto the plank");
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "landed");
        Assert.AreEqual(plank.TopAt(harness.position), harness.position.y, 1e-4f, "on the plank's top");
        Assert.AreEqual(0.08f, harness.position.y, 0.01f, "0.08 m above the slab");

        // Taken again from the plank and let go over the far end of the stack, more than 0.4 m from its place.
        Take(grab.Centre + Vector3.up * 0.02f, Quaternion.identity);
        RightHandAt(StackAt + new Vector3(0.5f, 1.45f, -0.25f), Quaternion.identity);
        PressRight();
        Frame();
        Assert.Greater(grab.DistanceToPalletTop(harness.position), 0.4f, "test setup: more than 0.4 m above the pallet top");
        LetGoRight();
        RunFor(1f);
        Assert.AreEqual(HarnessGrab.Surface.Stack, grab.LandsOn, "over the pallets: onto them, not through them");
        Assert.AreEqual(StackTop, harness.position.y, 1e-4f, "on the stack's top");
    }

    [Test]
    public void Released_OverTheGap_FallsToTheStreet_AndIsGoneAfter2s()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(new Vector3(0.75f, 1.2f, 0.35f), Quaternion.identity);
        PressRight();
        Frame();
        LetGoRight();
        Frame();
        Assert.AreEqual(HarnessGrab.Surface.Street, grab.LandsOn, "over the gap: to the street");
        RunFor(1.85f);
        Assert.AreEqual(-9f, harness.position.y, 1e-3f, "on the street, 9 m down");
        Assert.IsTrue(grab.Shown && !grab.Gone, "seen lying there for a moment");
        RunFor(0.15f + Dt);
        Assert.IsTrue(grab.Gone, "gone 2 s after it was let go");
        Assert.IsFalse(grab.Shown, "hidden");
        Assert.IsFalse(TryTake(grab.Centre, new HarnessGrab.GrabInput(false, true)), "nothing to take once gone");
    }

    [Test]
    public void HeldAtMustCross_SlipsFromTheHand_AndFalls_TakenAgainItDropsAtNobody()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(new Vector3(-0.6f, 1.2f, -1.0f), Quaternion.identity);
        PressRight();
        RunTo(Cue("must_cross") - 0.1f);
        Assert.IsTrue(grab.Held, "held up to `must_cross`, the trigger still down");
        RunTo(Cue("must_cross") + Dt);
        Assert.IsFalse(grab.Held, "at `must_cross` it slips, though the trigger is still down");
        Assert.AreEqual(HarnessGrab.Pose.Falling, grab.Current, "and falls");
        RunFor(1f);
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "onto the slab");
        Assert.AreEqual(0f, harness.position.y, 1e-4f);
        grab.Slip();
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "Slip on a harness that is not held changes nothing");

        // Until `nobody` (the end of its window) a fresh press takes it again; the slip was once, at `must_cross`.
        RightHandAt(grab.Centre, Quaternion.identity);
        LetGoRight();
        Frame();
        PressRight();
        Frame();
        Assert.IsTrue(grab.Held, "taken again after `must_cross` with a fresh press");
        RightHandAt(new Vector3(-0.6f, 1.2f, -1.0f), Quaternion.identity);
        RunTo(Cue("nobody") - 0.1f);
        Assert.IsTrue(grab.Held, "held after `must_cross`: it does not slip again");
        RunTo(Cue("nobody") + Dt);
        Assert.IsFalse(grab.Held, "still held at `nobody`, the end of the window: it drops");
        RunFor(1f);
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "onto the slab");
        Assert.IsFalse(TryTake(grab.Centre, new HarnessGrab.GrabInput(false, true)), "after `nobody` it cannot be taken");
    }

    // ---- Test point 4: the action ----

    /// <summary>Runs until the voice waits for `harness`; earlier waits end by the trainer's escape.</summary>
    void RunToHarnessHold()
    {
        timeline.Play();
        guided.Begin(timeline, table);
        int frames = 0;
        while (true)
        {
            if (frames++ > 40000) Assert.Fail($"the voice never waited for `harness`: the clock is at {timeline.Time:0.00} s");
            Frame();
            var held = guided.HeldAction;
            if (held == null) continue;
            if (held.cue == "harness") break;
            Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait for `{held.cue}`");
        }
    }

    void LookAt(Vector3 point) => head.rotation = Quaternion.LookRotation(point - head.position);

    [Test]
    public void Action_TheVoiceHoldsAt411_DoneAfter15sHeldAndLookedAt_NotHeldOrNotLookedAtDoesNotCount()
    {
        RunToHarnessHold();
        Assert.IsTrue(timeline.Holding, "the voice waits");
        Assert.AreEqual(HoldPoint, timeline.Time, 1e-3f, "at 41.1 s");
        Assert.Less(timeline.Time, Cue("must_cross"), "before the `must_cross` line");
        Assert.IsTrue(grab.CanTake, "the harness can be taken while the clock stands at 41.1 s");

        // Looked at for 3 s, not held: nothing.
        LookAt(grab.Centre);
        RunFor(3f);
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State, "looked at but not held: not done");

        // Held for 3 s, looking away: nothing.
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        PressRight();
        head.rotation = Quaternion.LookRotation(Vector3.back);
        RunFor(3f);
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State, "held but not looked at: not done");
        Assert.IsTrue(timeline.Holding && Mathf.Abs(timeline.Time - HoldPoint) < 1e-3f, "the voice still waits at 41.1 s");

        // Held and looked at within 29 degrees for 1.45 s, then just past 30 degrees: the count starts again.
        Vector3 to = (grab.Centre - head.position).normalized;
        Vector3 side = Vector3.Cross(to, Vector3.up).normalized;
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(29f, side) * to);
        RunFor(1.45f);
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State, "1.45 s held and looked at: not yet 1.5 s");
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(31f, side) * to);
        Frame();
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(29f, side) * to);
        RunFor(1.45f);
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State, "a look 31 degrees off broke the 1.5 s");
        RunFor(0.1f);
        Assert.AreEqual(ActionState.Done, guided.Find("harness").State, "1.5 s held and looked at within 30 degrees: done");
        Assert.AreEqual(1, completed.Count(c => c.cue == "harness"), "Completed raised once");
        Frame();
        Assert.IsFalse(timeline.Holding, "the voice goes on");
        RunFor(0.2f);
        Assert.Greater(timeline.Time, HoldPoint + 0.1f, "the clock runs again");
        Assert.Less(timeline.Time, Cue("must_cross"), "test timing: still before `must_cross`");
        Assert.IsTrue(grab.Held, "the harness is still in the hand until `must_cross`");
    }

    [Test]
    public void Action_TheHintAsksForTheHarness_ItsArrowAtTheHarness_AndTheTrainerCanEndTheWait()
    {
        RunToHarnessHold();
        head.rotation = Quaternion.identity;
        RunFor(6.1f);
        Assert.IsTrue(hint.Shown, "after 6 s of the wait the hint shows");
        Assert.AreEqual(HintText, hint.ShownText, "the contract's text");
        Assert.Less(Vector3.Distance(hint.TargetPoint, grab.Centre), 1e-4f, "the arrow is about the harness");
        // On the pallets, about 50 degrees right of a level gaze ahead: off view, the arrow shows the side to turn to.
        LookAt(grab.Centre + Vector3.up * 0.1f);
        RunFor(1.5f);
        Assert.IsFalse(hint.ArrowOffView, "looking near the harness: the arrow points at it");
        // Changed in slice 3, W2 (supervisor decision C, 2026-12-16): the harness, about 1 m away, is nearer to the eye
        // than the hint panel (1.5 m), so it lies behind the arrow and "pointing at it in 3D" meant pointing back at the
        // viewer. The arrow now points the harness's way on the view plane (within 20 degrees) and never towards the eye.
        Assert.Less(Vector3.Distance(head.position, grab.Centre), 1.5f, "test: the harness is nearer than the panel");
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): the harness's way as seen from the arrow (across the line of sight to it), not from the head.
        Vector3 sight = hint.Arrow.position - head.position;
        float onPlane = Vector3.Angle(Vector3.ProjectOnPlane(hint.Arrow.forward, sight), Vector3.ProjectOnPlane(grab.Centre - hint.Arrow.position, sight));
        Assert.Less(onPlane, 20f, $"across the line of sight the arrow is {onPlane:0.0} degrees off the harness's way from the arrow");
        Assert.LessOrEqual(Vector3.Dot(hint.Arrow.forward, head.position - hint.Arrow.position), 0f, "the arrow does not point towards the eye");

        Assert.IsTrue(guided.CompleteHeldAsAssisted(), "the trainer's escape ends the wait for the harness");
        Assert.AreEqual(ActionState.Assisted, guided.Find("harness").State);
        Frame();
        Assert.IsFalse(timeline.Holding, "and the voice goes on");
        Assert.IsFalse(hint.Shown, "the hint hides at once");
    }

    [Test]
    public void Action_TheHintHidesWhileTheHarnessIsInTheHand_AndShowsAgainIfPutDownBeforeTheActionIsDone()
    {
        RunToHarnessHold();
        head.rotation = Quaternion.identity;
        RunFor(6.1f);
        Assert.IsTrue(hint.Shown, "test setup: the hint shows");
        // Taken while looking away (so the action stays open): the trainee is doing it, the panel goes.
        Take(AboveTheHarness(0.03f), Quaternion.identity);
        head.rotation = Quaternion.Euler(0f, -120f, 0f);
        Frame();
        Assert.IsFalse(hint.Shown, "the harness in the hand: no hint over it");
        RunFor(1f);
        Assert.IsFalse(hint.Shown, "still none while it is held");
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State, "test: not done (not looked at)");
        LetGoRight();
        RunFor(0.5f);
        Assert.IsFalse(grab.Held, "test: put back");
        Assert.IsTrue(hint.Shown, "put down before the action is done: the hint shows again");
        Assert.AreEqual(HintText, hint.ShownText);
    }

    [Test]
    public void Action_DroppedIntoTheStreetWhileTheVoiceWaits_EndsAssisted_SoTheFilmCannotGetStuck()
    {
        RunToHarnessHold();
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(new Vector3(0.75f, 1.2f, 0.35f), Quaternion.identity);
        PressRight();
        Frame();
        LetGoRight();
        RunFor(1.9f);
        Assert.IsTrue(timeline.Holding, "the voice still waits while it falls");
        RunFor(0.2f);
        Assert.IsTrue(grab.Gone, "gone in the street");
        Assert.AreEqual(ActionState.Assisted, guided.Find("harness").State, "nothing left to take: the wait ends as assisted");
        Frame();
        Assert.IsFalse(timeline.Holding, "the voice goes on");
    }

    [Test]
    public void Action_NotOffered_WithoutAHarness_NoHoldAndNotInTheWorstCase()
    {
        settings.waitForever = false;
        Assert.AreEqual(54f, guided.WorstCaseHold, 1e-4f, "slice 1 limits with the harness: 46 + 8 s, within the minute (65 s)");
        guided.Harness = null;
        Assert.AreEqual(46f, guided.WorstCaseHold, 1e-4f, "without a harness `harness` is not offered: 46 s");
        timeline.Play();
        guided.Begin(timeline, table);
        RunTo(Cue("must_cross") - 0.05f);
        float heldBefore = timeline.TotalHeld;
        Assert.AreEqual(ActionState.Pending, guided.Find("harness").State, "never opened");
        Assert.IsFalse(guided.Holds("harness"), "no gate for it");
        // The holds up to here are the four earlier waits of 8 + 6 + 8 + 6 s (nobody acts); nothing at 41.1 s.
        Assert.AreEqual(28f, heldBefore, 4f * Dt + 1e-3f, "nothing held for the harness");
    }

    // ---- Test point 5: restart ----

    [Test]
    public void Restart_PutsItBackOnThePallets_FromTheHand_FromTheSlab_AndFromTheStreet()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(new Vector3(0.1f, 1.4f, -0.3f), Quaternion.Euler(40f, 0f, 0f));
        PressRight();
        Frame();
        grab.ResetHarness();
        AssertOnThePallets("from the hand");

        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(new Vector3(-0.7f, 1.3f, -1.1f), Quaternion.identity);
        PressRight();
        Frame();
        LetGoRight();
        RunFor(1f);
        grab.ResetHarness();
        AssertOnThePallets("from the slab");

        Take(AboveTheHarness(0.02f), Quaternion.identity);
        RightHandAt(new Vector3(0.75f, 1.2f, 0.35f), Quaternion.identity);
        PressRight();
        Frame();
        LetGoRight();
        RunFor(2.5f);
        Assert.IsTrue(grab.Gone, "test setup: gone in the street");
        grab.ResetHarness();
        AssertOnThePallets("from the street");
    }

    void AssertOnThePallets(string from)
    {
        Assert.AreEqual(HarnessGrab.Pose.Resting, grab.Current, $"{from}: resting");
        Assert.IsFalse(grab.Held, $"{from}: not held");
        Assert.Less(Vector3.Distance(harness.position, restPosition), 1e-5f, $"{from}: back at its place on the pallets");
        Assert.Less(Quaternion.Angle(harness.rotation, restRotation), 0.01f, $"{from}: as it lay");
        Assert.IsTrue(grab.Shown, $"{from}: shown");
    }

    // ---- Review 2026-12-24 ----

    [Test]
    public void ATrackedHandLostForAMoment_KeepsTheHarness_LostForLonger_LetsGo()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        RightHandAt(AboveTheHarness(0.05f), Quaternion.identity);
        PressRight(false, false, 0.9f);
        Frame();
        Assert.IsTrue(grab.Held, "test setup: taken with a pinch");

        rightPresent = false;
        rightInput = new HarnessGrab.GrabInput(false, false, 0f) { lost = true };
        RunFor(0.3f);
        Assert.IsTrue(grab.Held, "0.3 s without tracking: still held");
        rightPresent = true;
        PressRight(false, false, 0.9f);
        RunFor(1f);
        Assert.IsTrue(grab.Held, "found again, still pinching");

        rightInput = new HarnessGrab.GrabInput(false, false, 0f) { lost = true };
        RunFor(0.3f);
        Assert.IsTrue(grab.Held, "the grace starts again with each loss");
        RunFor(0.4f);
        Assert.IsFalse(grab.Held, "0.7 s lost: let go");

        // An open hand that is seen lets go at once.
        LetGoRight();
        Frame();
    }

    [Test]
    public void LettingGoOfTheInputThatTookIt_WithTheOtherStillDown_DoesNotTakeItStraightBack()
    {
        PlayClockOnly(Cue("harness") + 0.5f);
        RightHandAt(AboveTheHarness(0.05f), Quaternion.identity);
        PressRight(false, true);
        Frame();
        Assert.IsTrue(grab.Held, "test setup: taken with the grip");
        PressRight(true, true);
        RunFor(0.1f);
        PressRight(true, false);
        Frame();
        Assert.IsFalse(grab.Held, "the grip let go");
        RunFor(1f);
        Assert.IsFalse(grab.Held, "the index trigger still down does not take it back");
        LetGoRight();
        Frame();
        PressRight();
        Frame();
        Assert.IsTrue(grab.Held, "a fresh press does");
    }
}

/// <summary>The W3 wiring in the built Site scene (read only, nothing saved).</summary>
public class Slice3HarnessSceneTests
{
    const string SitePath = "Assets/Scenes/Site.unity";

    [OneTimeSetUp]
    public void OpenScene() => EditorSceneManager.OpenScene(SitePath, OpenSceneMode.Single);

    static T Field<T>(Object target, string field) where T : Object
    {
        var prop = new SerializedObject(target).FindProperty(field);
        Assert.IsNotNull(prop, $"{target.GetType().Name}.{field} does not exist");
        return prop.objectReferenceValue as T;
    }

    [Test]
    public void Harness_IsTakeable_WiredToTheFilmTheActionsTheClockThePlankAndTheHands()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var grab = Object.FindFirstObjectByType<HarnessGrab>(FindObjectsInactive.Include);
        Assert.IsNotNull(grab, "HarnessGrab in the scene");
        Assert.AreSame(grab, Field<HarnessGrab>(director, "harness"), "the film allows, slips and resets it");
        var guided = Field<GuidedActions>(director, "actions");
        Assert.AreSame(grab, Field<HarnessGrab>(guided, "harness"), "`harness` is offered and watches it");
        Assert.AreSame(guided, Field<GuidedActions>(grab, "actions"), "its hands are the actions' hands");
        var model = Field<Transform>(grab, "harness");
        Assert.IsNotNull(model, "the harness model");
        Assert.AreEqual("Harness", model.name);
        StringAssert.StartsWith("PalletStack", model.parent.name, "lying on its pallet stack");
        Assert.IsNotNull(model.GetComponentInChildren<MeshFilter>(true), "harness v3: the heap is a plain mesh");
        Assert.IsNotNull(model.Find("GripPoint"), "the heap's GripPoint (where the held harness lands its D-ring)");
        // Harness v3: the held, skinned harness, hidden until taken.
        var held = Field<Transform>(grab, "heldModel");
        Assert.IsNotNull(held, "harness v3: the held harness");
        var skinned = held.GetComponentInChildren<SkinnedMeshRenderer>(true);
        Assert.IsNotNull(skinned, "the held harness is a skinned mesh");
        Assert.AreEqual(15, skinned.bones.Length, "Root and 14 strap bones");
        Assert.AreEqual(14, skinned.bones.Count(b => b != null && b.name.StartsWith("Strap_")), "14 strap bones");
        Assert.IsFalse(skinned.enabled, "hidden until it is taken");
        Assert.IsNotNull(held.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "GripPoint"), "its GripPoint");
        Assert.AreEqual("WorkingAtHeight/Simple Lit Vertigo", skinned.sharedMaterial.shader.name, "the site shader (the `harness` lightning)");
        Assert.AreEqual(0, (int)GameObjectUtility.GetStaticEditorFlags(held.gameObject), "it moves: not static");
        Assert.AreSame(Field<CueTimeline>(director, "timeline"), Field<CueTimeline>(grab, "timeline"), "the film's clock");
        Assert.AreSame(Field<PlankMotion>(director, "plank"), Field<PlankMotion>(grab, "plank"), "the plank");
        Assert.AreEqual("StartSpot", Field<Transform>(grab, "startSpot").name, "the start spot (slab top, way to the gap)");
        Assert.IsNotNull(Field<OVRHand>(grab, "rightHand"), "right tracked hand (pinch)");
        Assert.IsNotNull(Field<OVRHand>(grab, "leftHand"), "left tracked hand (pinch)");
        Assert.IsNotNull(Field<PrototypeSettings>(grab, "settings"), "settings");
        Assert.IsTrue(guided.Offered(guided.Find("harness")), "`harness` is offered in the scene");
    }

    [Test]
    public void WalkControls_TheSmoothTurnsVignette_IsWiredInTheScene()
    {
        var walk = Object.FindFirstObjectByType<WalkControls>(FindObjectsInactive.Include);
        Assert.IsNotNull(walk, "WalkControls");
        var comfort = Object.FindFirstObjectByType<ComfortVignette>(FindObjectsInactive.Include);
        Assert.IsNotNull(comfort, "ComfortVignette");
        Assert.AreSame(comfort, Field<ComfortVignette>(walk, "vignette"), "W1 follow-up: the vignette is set in the scene");
    }
}
