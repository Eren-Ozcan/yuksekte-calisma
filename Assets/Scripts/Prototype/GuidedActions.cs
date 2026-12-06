using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Where a guided action stands in a run.</summary>
public enum ActionState
{
    /// <summary>Its cue has not come yet.</summary>
    Pending,
    /// <summary>Its window is open: doing it counts now.</summary>
    Open,
    /// <summary>The trainee did it.</summary>
    Done,
    /// <summary>The film waited its limit and then did it itself.</summary>
    Assisted,
    /// <summary>The window is over, it was not done, and nothing waited.</summary>
    Closed,
    /// <summary>
    /// The run left the site while its window was open (the early fall, build contract slice 3, W4): neither done by the
    /// trainee nor done by the film, and nothing waits for it any more. <see cref="GuidedActions.Completed"/> is not
    /// raised for it; <see cref="GuidedActions.Cancelled"/> is.
    /// </summary>
    Cancelled,
}

/// <summary>
/// One thing the voice asks the trainee to do (docs/INTERACTION_PLAN.md): its window on the cue table, whether the
/// film waits for it and for how long. How it is detected goes by its cue (<see cref="GuidedActions"/>).
/// </summary>
[Serializable]
public class GuidedAction
{
    [Tooltip("Opens at this cue.")]
    public string cue;
    [Tooltip("Closes, or holds, just before this cue.")]
    public string until;
    [Tooltip("The film holds at the end of the line until the action is done or the limit is up.")]
    public bool waits;
    [Tooltip("Seconds the film holds before it does the action itself.")]
    public float limit;
    [Tooltip("The hold point: this long before the `until` cue, seconds. 0: GuidedActions.HoldLead. It has to sit in a " +
             "silence of the voice; three lines run closer to the next one than the usual lead (measured on the voice track).")]
    public float lead;

    public ActionState State { get; internal set; }
    /// <summary>How long the film waited for this one, seconds.</summary>
    public float HeldSeconds { get; internal set; }

    // This run only: where the window ends on the clock, whether a gate stands there, and what the detection has seen.
    internal bool inTable;
    internal bool gated;
    internal float closeTime;
    internal float timer;
    internal Vector3 startLocal;
    internal Vector3 lastFlat;
    internal float yaw;
    internal bool passedLeft, passedRight;
    // The look around: the furthest the head has turned to each side so far, degrees (right positive).
    internal float maxYaw, minYaw;
}

/// <summary>
/// The guided actions of the film (docs/INTERACTION_PLAN.md, build contract slice 1): what the voice says, the trainee
/// does, inside tight limits. Each action has a window on the cue table, opened by its cue. Doing it in the window
/// makes it <see cref="ActionState.Done"/>. A waiting action that is not done at the end of its line closes a gate on
/// the <see cref="CueTimeline"/>: the voice waits there, and after the action's limit the film does it itself
/// (<see cref="ActionState.Assisted"/>) and goes on, so nothing can get stuck. Nothing scores, fails or retries, and
/// nothing waits at or after `one_more`: the fall comes the same way for everyone.
///
/// This component only watches and reports (<see cref="Opened"/>, <see cref="Completed"/>); what the film does in
/// answer is <see cref="FilmDirector"/>'s. Detection reads transforms and two hand frames, so tests drive it without
/// a headset: move <see cref="Head"/>, set the hand overrides, call <see cref="Step"/>.
///
/// Slice 2 (A2): with settings.waitForever (the default; also when no settings are given) every action in the table
/// waits at the end of its line until it is done, `one_more` included, and no limit ends a wait: nothing becomes
/// Assisted by time, and <see cref="WorstCaseHold"/> is infinite. Only the trainer can end a wait without the action
/// (<see cref="CompleteHeldAsAssisted"/>). With waitForever false everything is slice 1 as it was.
/// Hands: a tracked hand first, then the glove on a held controller (<see cref="ControllerHands"/>).
/// Part B (walk mode): with a <see cref="Placement"/> the two steps are positions on the plank, s >= 0.3 and s >= 1.2.
/// Slice 3, W3: `harness` is done once the harness (<see cref="HarnessGrab"/>) has been held for harnessLookHold
/// (1.5 s) while the head looks within harnessLookAngle (30 degrees) of it; it holds at 41.1 s. It is only offered with
/// a harness in the scene, and dropped into the street (gone) it ends as Assisted, so the voice can never wait for a
/// harness that cannot be taken.
/// </summary>
public class GuidedActions : MonoBehaviour
{
    /// <summary>
    /// The film holds this long before the `until` cue: in the silence after the line, clear of the next line's first
    /// word (the narration runs on for a frame before the pause lands).
    /// </summary>
    public const float HoldLead = 0.15f;

    [SerializeField] List<GuidedAction> actions = DefaultActions();
    [Tooltip("Optional. waitForever is read from it at each Begin; without settings the voice waits forever.")]
    [SerializeField] PrototypeSettings settings;
    [Tooltip("The centre eye anchor.")]
    [SerializeField] Transform head;
    [Tooltip("The OVRCameraRig root: a real step is the head's movement relative to it, so being carried never counts.")]
    [SerializeField] Transform rig;
    [Tooltip("What the gaze beats look at: the factory across, the far slab where the plank ends, the plank's middle.")]
    [SerializeField] Transform factoryTarget;
    [SerializeField] Transform farSideTarget;
    [SerializeField] Transform plankTarget;
    [Tooltip("Optional. Its forward is the way onto the plank, for the real step. Without it the rig's forward counts " +
             "(the build contract's wording), which on a headset is wherever the room's tracking space points.")]
    [SerializeField] Transform stepAxis;
    [Tooltip("Optional. Walk mode (slice 2, B4): with it, the steps are where the head stands on the plank (s), not a " +
             "step from where it was. The film hands over its own when this is empty.")]
    [SerializeField] RigPlacement placement;

    [Header("Hands (the same sources as PalmRain and Wristwatch)")]
    [SerializeField] OVRHand rightHand;
    [SerializeField] OVRSkeleton rightSkeleton;
    [SerializeField] OVRHand leftHand;
    [SerializeField] OVRSkeleton leftSkeleton;
    [Tooltip("Optional. Without a tracked right hand its drops count as the open palm (a controller held palm up).")]
    [SerializeField] PalmRain palmRain;
    [Tooltip("Optional. Without a tracked left hand the watch on the left controller stands in for the wrist.")]
    [SerializeField] Wristwatch watch;
    [Tooltip("Optional. Without a tracked hand, the glove on a held controller is that hand (slice 2, A4).")]
    [SerializeField] ControllerHands controllerHands;
    [Tooltip("The harness to take and look at (slice 3, W3). Without one, `harness` is not offered: it never opens, has " +
             "no gate and does not count in WorstCaseHold, so the voice never waits for something that cannot be taken.")]
    [SerializeField] HarnessGrab harness;

    [Header("Done when (build contract slice 1)")]
    [Tooltip("Palm: the right palm within this angle of straight up, held this long, seconds.")]
    [SerializeField] float palmUpAngle = 50f;
    [SerializeField] float palmHold = 0.3f;
    [Tooltip("Gaze: the head's forward within this angle of the factory and of the far side; of the plank; held this long.")]
    [SerializeField] float gazeAngle = 20f;
    [SerializeField] float plankGazeAngle = 25f;
    [SerializeField] float gazeHold = 0.5f;
    [Tooltip("Watch: the left wrist within this distance of the eyes, metres, and this angle of the view, held this long.")]
    [SerializeField] float watchDistance = 0.45f;
    [SerializeField] float watchAngle = 35f;
    [SerializeField] float watchHold = 0.3f;
    [Tooltip("Looking around: the head's yaw passes this far to each side of where it was when the window opened, degrees.")]
    [SerializeField] float lookAroundYaw = 40f;
    [Tooltip("A real step: the head moves this far forward (step axis, else the rig's forward) from where it was when the window opened, metres.")]
    [SerializeField] float stepDistance = 0.25f;
    [Tooltip("Walk mode (with a placement): `step_on` is done once the head is at s >= this, `one_more` at s >= the other, metres.")]
    [SerializeField] float stepOnS = 0.3f;
    [SerializeField] float oneMoreS = 1.2f;

    // A value set to its limit in a test must count: room for float rounding in angles (degrees), seconds and metres.
    const float AngleSlack = 0.01f, Slack = 1e-4f;

    CueTimeline timeline;
    bool begun;
    // This run waits forever (slice 2): fixed at Begin.
    bool waitForeverRun;
    // How far the holds so far ran past their limits (a hold ends on a frame); taken off the next limit, so the waits
    // of a run never add up to more than a frame over WorstCaseHold.
    float overrun;

    public IReadOnlyList<GuidedAction> Actions => actions;
    public Transform Head { get => head; set => head = value; }
    public Transform Rig { get => rig; set => rig = value; }
    public Transform FactoryTarget { get => factoryTarget; set => factoryTarget = value; }
    public Transform FarSideTarget { get => farSideTarget; set => farSideTarget = value; }
    public Transform PlankTarget { get => plankTarget; set => plankTarget = value; }
    public PrototypeSettings Settings { get => settings; set => settings = value; }
    /// <summary>The clock of the current run (given at Begin); null before.</summary>
    public CueTimeline Timeline => timeline;
    public ControllerHands ControllerHands { get => controllerHands; set => controllerHands = value; }
    public Wristwatch Watch { get => watch; set => watch = value; }
    /// <summary>The harness of `harness` (slice 3, W3); null: that action is not offered.</summary>
    public HarnessGrab Harness { get => harness; set => harness = value; }

    static PrototypeSettings defaults;
    /// <summary>The numbers of slice 3 and later: from the settings, else the defaults.</summary>
    PrototypeSettings Cfg
    {
        get
        {
            if (settings != null) return settings;
            if (defaults == null)
            {
                defaults = ScriptableObject.CreateInstance<PrototypeSettings>();
                defaults.hideFlags = HideFlags.HideAndDontSave;
            }
            return defaults;
        }
    }

    /// <summary>
    /// This action can be done in this scene: everything but `harness`, which needs a harness to take. An action that
    /// is not offered never opens, holds nothing and is left out of <see cref="WorstCaseHold"/>.
    /// </summary>
    public bool Offered(GuidedAction a) => a != null && (a.cue != "harness" || harness != null);
    /// <summary>
    /// Walk mode (slice 2, B4): when set, `step_on` is done at head s >= <see cref="StepOnS"/> and `one_more` at
    /// s >= <see cref="OneMoreS"/>, walked or by stick. Null: slice 1's real step (0.25 m from where the head was).
    /// </summary>
    public RigPlacement Placement { get => placement; set => placement = value; }
    public float StepOnS => stepOnS;
    public float OneMoreS => oneMoreS;

    /// <summary>
    /// The voice waits until each action is done, with no limit (settings.waitForever; true without settings). During
    /// a run: the value fixed at its Begin.
    /// </summary>
    public bool WaitForever => begun ? waitForeverRun : settings == null || settings.waitForever;

    /// <summary>
    /// The action the film is holding for now: open, its gate closed and the clock standing at it. Null when the clock
    /// is not holding.
    /// </summary>
    public GuidedAction HeldAction
    {
        get
        {
            if (!begun || timeline == null || !timeline.Running || !timeline.Holding) return null;
            foreach (var a in actions)
            {
                if (a.State == ActionState.Open && a.gated && timeline.Time >= a.closeTime - Slack) return a;
            }
            return null;
        }
    }

    /// <summary>Test and preview hooks: when set, they replace the tracked hands (true: a frame is available).</summary>
    public Func<(bool tracked, HandFrame frame)> RightHandOverride { get; set; }
    public Func<(bool tracked, HandFrame frame)> LeftHandOverride { get; set; }

    /// <summary>A window opened (at the action's cue).</summary>
    public event Action<GuidedAction> Opened;
    /// <summary>Raised once per action and run, when it turns Done (the trainee) or Assisted (the film).</summary>
    public event Action<GuidedAction> Completed;
    /// <summary>Raised for each open action that <see cref="CancelOpen"/> closes (W4: the early fall).</summary>
    public event Action<GuidedAction> Cancelled;

    /// <summary>
    /// The longest the film can wait in one run: the sum of the limits of the waiting actions, seconds. Infinite when
    /// the voice waits forever (<see cref="WaitForever"/>).
    /// </summary>
    public float WorstCaseHold
    {
        get
        {
            if (WaitForever) return float.PositiveInfinity;
            float sum = 0f;
            foreach (var a in actions) if (a.waits && Offered(a)) sum += a.limit;
            return sum;
        }
    }

    /// <summary>
    /// The actions of slice 1 (build contract table): 46 s of waiting at most; with the harness of slice 3 (W3) in the
    /// scene 54 s.
    /// </summary>
    public static List<GuidedAction> DefaultActions() => new List<GuidedAction>
    {
        new GuidedAction { cue = "palm", until = "factory", waits = true, limit = 8f },
        // "Saatine" starts 0.16 s before its cue; the only silence is 18.55 to 18.70 s (voice track, 50 ms RMS).
        new GuidedAction { cue = "factory", until = "watch", waits = true, limit = 6f, lead = 0.28f },
        new GuidedAction { cue = "watch", until = "alone", waits = true, limit = 8f },
        // A breath at 30.60 s; quiet from 30.25 to 30.55 s.
        new GuidedAction { cue = "alone", until = "harness", waits = true, limit = 6f, lead = 0.3f },
        // Slice 3, W3: take the harness and look at it. The window runs to `nobody` (contract) and the hold point is at
        // the end of the harness lines, 41.1 s = `nobody` (56.6) - 15.5: the `dirty` line ends at 40.75 s and the
        // `must_cross` line starts at 41.45 s; quiet from 40.75 to 41.40 s, quietest at 41.10 s (-60 dB; voice track, 50 ms
        // RMS). The limit (slice 1 mode only) is the 8 s the slice 1 plan gave the harness.
        new GuidedAction { cue = "harness", until = "nobody", waits = true, limit = 8f, lead = 15.5f },
        new GuidedAction { cue = "must_cross", until = "plank", waits = true, limit = 6f },
        new GuidedAction { cue = "plank", until = "step_on", waits = true, limit = 6f },
        // An inhale from 56.35 to 56.45 s; quiet at 56.25 to 56.30 s.
        new GuidedAction { cue = "step_on", until = "nobody", waits = true, limit = 6f, lead = 0.33f },
        // Slice 1: from `one_more` on nothing waits, a real step counts, the scene carries the trainee at its usual time.
        // Slice 2 (waitForever) made it wait for the step too; since 2026-12-22 it never waits (its line has no silence
        // to hold in) and in walk mode nothing carries the trainee: who does not step stays where they are. The lead
        // is kept only for a table that sets `waits` here (refused by Begin).
        new GuidedAction { cue = "one_more", until = "cant_stop", waits = false, limit = 0f, lead = 0.85f },
    };

    public GuidedAction Find(string cue)
    {
        foreach (var a in actions) if (a.cue == cue) return a;
        return null;
    }

    /// <summary>
    /// The start of a run: every action back to Pending, the windows placed from the table's cue times. Each waiting
    /// action gets its gate on the timeline <see cref="HoldLead"/> before its `until` cue; the gate goes in when the
    /// window opens, so Begin may come before or after the timeline's Play (which clears the gates). A gate at or after
    /// `one_more` is refused here with an error: that action does not wait.
    /// </summary>
    public void Begin(CueTimeline timeline, CueTable table)
    {
        if (this.timeline != null) this.timeline.CueFired -= OnCue;
        ResetAll();
        this.timeline = timeline;
        if (timeline == null) return;
        if (table == null) table = timeline.Table;
        waitForeverRun = settings == null || settings.waitForever;
        float oneMore = table != null ? table.TimeOf("one_more") : float.NaN;
        foreach (var a in actions)
        {
            float opens = table != null ? table.TimeOf(a.cue) : float.NaN;
            float ends = table != null ? table.TimeOf(a.until) : float.NaN;
            // An action whose cues the table does not have never opens; nor does one this scene cannot offer (W3: no
            // harness to take).
            a.inTable = !float.IsNaN(opens) && !float.IsNaN(ends) && Offered(a);
            // Waiting forever, every action before `one_more` waits for its doing (slice 2, A2). `one_more` itself no
            // longer does (user decision 2026-12-22): its line "Bir adim daha atiyorsun" runs into "Durduramiyorsun
            // kendini" with no silence, so any hold in it split the sentence. A real step inside its window still counts.
            bool fromOneMore = !float.IsNaN(oneMore) && !float.IsNaN(opens) && opens >= oneMore;
            a.gated = a.inTable && (a.waits || (waitForeverRun && !fromOneMore));
            // An action's own lead places its hold point; one that does not hold keeps the full window (slice 1).
            a.closeTime = ends - (a.lead > 0f && a.gated ? a.lead : HoldLead);
            if (a.gated && !float.IsNaN(oneMore) && a.closeTime >= oneMore)
            {
                Debug.LogError($"[GuidedActions] `{a.cue}` would hold the film at {a.closeTime:0.00} s, at or after `one_more` " +
                               $"({oneMore:0.00} s). Nothing waits from there on: its gate is not added.", this);
                a.gated = false;
            }
        }
        timeline.CueFired += OnCue;
        begun = true;
        // Begun with the clock already inside a window: its cue will not come again.
        if (!timeline.Running) return;
        foreach (var a in actions)
        {
            if (a.inTable && timeline.Time >= table.TimeOf(a.cue) && timeline.Time < a.closeTime) Open(a);
        }
    }

    /// <summary>Every action back to Pending and nothing watched until the next <see cref="Begin"/>. Ends a hold.</summary>
    public void ResetAll()
    {
        begun = false;
        overrun = 0f;
        foreach (var a in actions)
        {
            a.State = ActionState.Pending;
            a.HeldSeconds = 0f;
            a.gated = false;
        }
    }

    void OnDestroy()
    {
        if (timeline != null) timeline.CueFired -= OnCue;
    }

    void OnCue(string cue)
    {
        if (!begun) return;
        foreach (var a in actions)
        {
            if (a.State == ActionState.Pending && a.inTable && a.cue == cue) Open(a);
        }
    }

    void Open(GuidedAction a)
    {
        a.State = ActionState.Open;
        a.timer = 0f;
        a.startLocal = HeadLocal();
        a.lastFlat = FlatForward();
        a.yaw = 0f;
        a.maxYaw = a.minYaw = 0f;
        a.passedLeft = a.passedRight = false;
        if (a.gated) timeline.AddGate(a.closeTime, () => GateOpen(a));
        Opened?.Invoke(a);
    }

    /// <summary>
    /// The gate at the end of an action's line, asked by the timeline when the clock gets there and on every tick of
    /// the hold. Closed only while the window is open and the action not done. The limit is counted here, on the
    /// clock's own hold timer, so it runs out whether or not anything calls <see cref="Step"/> and a pause cannot
    /// use it up.
    /// </summary>
    bool GateOpen(GuidedAction a)
    {
        if (this == null || a.State != ActionState.Open) return true;
        if (!timeline.Holding) return false;
        a.HeldSeconds = timeline.HeldFor;
        // Waiting forever: only the action itself (Step) or the trainer (CompleteHeldAsAssisted) ends the wait.
        if (waitForeverRun) return false;
        if (timeline.HeldFor < a.limit - overrun - Slack) return false;
        overrun += timeline.HeldFor - a.limit;
        Complete(a, ActionState.Assisted);
        return true;
    }

    void Complete(GuidedAction a, ActionState state)
    {
        a.State = state;
        Completed?.Invoke(a);
    }

    /// <summary>This run holds the clock for the action with this cue (in the table, its gate added); false before Begin.</summary>
    public bool Holds(string cue)
    {
        if (!begun) return false;
        var a = Find(cue);
        return a != null && a.gated;
    }

    /// <summary>
    /// The trainer's escape (slice 2, A2: both index triggers held 2 s, desktop key N): the action the film is holding
    /// for completes as Assisted and the voice goes on (the gate opens on the clock's next tick). Only during a hold;
    /// false, and nothing changes, otherwise.
    /// </summary>
    public bool CompleteHeldAsAssisted()
    {
        var a = HeldAction;
        if (a == null) return false;
        a.HeldSeconds = timeline.HeldFor;
        Complete(a, ActionState.Assisted);
        return true;
    }

    /// <summary>
    /// The early fall (build contract slice 3, W4): every open action closes without completing, as
    /// <see cref="ActionState.Cancelled"/>: no <see cref="Completed"/> (nothing the film does in answer to an action
    /// happens), and its gate opens if the clock asks it again (the film freezes the clock and drops its gates anyway).
    /// Actions whose cue has not come stay Pending; the jump past their cues means they never open. Returns how many
    /// were closed.
    /// </summary>
    public int CancelOpen()
    {
        int closed = 0;
        foreach (var a in actions)
        {
            if (a.State != ActionState.Open) continue;
            if (a.gated && timeline != null && timeline.Holding && timeline.Time >= a.closeTime - Slack) a.HeldSeconds = timeline.HeldFor;
            a.State = ActionState.Cancelled;
            closed++;
            Cancelled?.Invoke(a);
        }
        return closed;
    }

    /// <summary>
    /// For the look around: the side the head has turned less so far in this action's window, +1 right or -1 left
    /// (the hint's arrow points there). A side already passed counts as turned.
    /// </summary>
    public static int SideToTurn(GuidedAction a)
    {
        if (a == null) return 1;
        if (a.passedRight != a.passedLeft) return a.passedRight ? -1 : 1;
        return a.maxYaw <= -a.minYaw ? 1 : -1;
    }

    /// <summary>
    /// The hand the detection reads on this side: the test override when set, else a tracked hand, else the glove on a
    /// held controller (<see cref="ControllerHands"/>). False when there is none.
    /// </summary>
    public bool TryGetHand(bool right, out HandFrame frame) => ReadHand(right, out frame);

    void Update() => Step(Time.deltaTime);

    /// <summary>
    /// One frame of detection: only while the clock runs or holds (not paused), and only for open windows. A window
    /// without a gate closes when the clock reaches its end.
    /// </summary>
    public void Step(float dt)
    {
        if (!begun || timeline == null || !timeline.Running || timeline.Paused) return;
        foreach (var a in actions)
        {
            if (a.State != ActionState.Open) continue;
            // At the end of its window a waiting action has the clock held at its gate; anything else is over. (That
            // also covers a gate lost to a new Play without a new Begin.)
            if (timeline.Time >= a.closeTime && !(a.gated && timeline.Holding)) a.State = ActionState.Closed;
            else if (a.cue == "harness" && harness != null && harness.Gone)
            {
                // Dropped into the street (W3): there is nothing left to take, so the wait cannot be met. It ends as
                // the trainer's escape would, and the voice goes on.
                if (a.gated && timeline.Holding && timeline.Time >= a.closeTime - Slack) a.HeldSeconds = timeline.HeldFor;
                Complete(a, ActionState.Assisted);
            }
            else if (Detect(a, dt))
            {
                // Done while the voice was waiting for it: that is how long it waited.
                if (a.gated && timeline.Holding && timeline.Time >= a.closeTime) a.HeldSeconds = timeline.HeldFor;
                Complete(a, ActionState.Done);
            }
        }
    }

    /// <summary>The "Done when" column of the build contract, by cue. An action without a detection is left to the film.</summary>
    bool Detect(GuidedAction a, float dt)
    {
        switch (a.cue)
        {
            case "palm": return Held(a, dt, PalmUp(), palmHold);
            case "factory": return Held(a, dt, LooksAt(factoryTarget, gazeAngle), gazeHold);
            case "watch": return Held(a, dt, LooksAtWrist(), watchHold);
            case "alone": return LookedBothWays(a);
            case "harness": return Held(a, dt, LooksAtHeldHarness(), Cfg.harnessLookHold);
            case "must_cross": return Held(a, dt, LooksAt(farSideTarget, gazeAngle), gazeHold);
            case "plank": return Held(a, dt, LooksAt(plankTarget, plankGazeAngle), gazeHold);
            case "step_on":
            case "one_more": return SteppedForward(a);
            default: return false;
        }
    }

    /// <summary>True once the condition has held without a break for the given seconds.</summary>
    static bool Held(GuidedAction a, float dt, bool now, float seconds)
    {
        a.timer = now ? a.timer + dt : 0f;
        return now && a.timer >= seconds - Slack;
    }

    bool ReadHand(bool right, out HandFrame frame)
    {
        var replaced = right ? RightHandOverride : LeftHandOverride;
        if (replaced != null)
        {
            bool tracked;
            (tracked, frame) = replaced();
            return tracked;
        }
        bool handTracked = right ? HandFrame.TryRead(rightHand, rightSkeleton, true, out frame)
                                 : HandFrame.TryRead(leftHand, leftSkeleton, false, out frame);
        if (handTracked) return true;
        return controllerHands != null && controllerHands.TryGetFrame(right, out frame);
    }

    bool PalmUp()
    {
        if (ReadHand(true, out HandFrame frame)) return frame.PalmUp(palmUpAngle + AngleSlack);
        return RightHandOverride == null && palmRain != null && palmRain.Raining;
    }

    bool LooksAt(Transform target, float maxAngle)
    {
        if (head == null || target == null) return false;
        return Vector3.Angle(head.forward, target.position - head.position) <= maxAngle + AngleSlack;
    }

    /// <summary>
    /// W3: the harness is in a hand and the head looks within harnessLookAngle of it: of its centre, or since harness v3
    /// of the nearest point of its hanging line from the hand's grip down to its lowest strap (<see cref="HarnessGrab.LookAngle"/>).
    /// </summary>
    bool LooksAtHeldHarness()
    {
        if (head == null || harness == null || !harness.Held) return false;
        return harness.LookAngle(head.position, head.forward) <= Cfg.harnessLookAngle + AngleSlack;
    }

    bool LooksAtWrist()
    {
        if (head == null) return false;
        Vector3 wrist;
        if (ReadHand(false, out HandFrame frame)) wrist = frame.Wrist;
        else if (LeftHandOverride == null && watch != null && watch.Shown) wrist = watch.transform.position;
        else return false;
        Vector3 toWrist = wrist - head.position;
        return toWrist.magnitude <= watchDistance + Slack && Vector3.Angle(head.forward, toWrist) <= watchAngle + AngleSlack;
    }

    /// <summary>
    /// The head's turns are added up from frame to frame, so a turn right round to one side is never read as the
    /// other side.
    /// </summary>
    bool LookedBothWays(GuidedAction a)
    {
        Vector3 flat = FlatForward();
        if (flat == Vector3.zero) return false;
        if (a.lastFlat != Vector3.zero) a.yaw += Vector3.SignedAngle(a.lastFlat, flat, Vector3.up);
        a.lastFlat = flat;
        a.maxYaw = Mathf.Max(a.maxYaw, a.yaw);
        a.minYaw = Mathf.Min(a.minYaw, a.yaw);
        if (a.yaw >= lookAroundYaw - AngleSlack) a.passedRight = true;
        if (a.yaw <= -(lookAroundYaw - AngleSlack)) a.passedLeft = true;
        return a.passedLeft && a.passedRight;
    }

    bool SteppedForward(GuidedAction a)
    {
        // Walk mode: where the head stands along the plank, however it got there (real steps or the stick).
        if (placement != null) return placement.HeadS >= (a.cue == "one_more" ? oneMoreS : stepOnS) - Slack;
        if (head == null) return false;
        // Measured in the rig's space, so the scene carrying the rig never counts as a step.
        Vector3 moved = HeadLocal() - a.startLocal;
        float forward = rig != null && stepAxis != null ? Vector3.Dot(rig.TransformDirection(moved), stepAxis.forward) : moved.z;
        return forward >= stepDistance - Slack;
    }

    /// <summary>The head in the rig's space (tracking space), so the scene carrying the rig is not a step.</summary>
    Vector3 HeadLocal()
    {
        if (head == null) return Vector3.zero;
        return rig != null ? rig.InverseTransformPoint(head.position) : head.position;
    }

    /// <summary>Where the head faces on the ground plane; zero when it looks straight up or down (no heading to read).</summary>
    Vector3 FlatForward()
    {
        if (head == null) return Vector3.zero;
        Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        return flat.sqrMagnitude < 0.01f ? Vector3.zero : flat.normalized;
    }
}
