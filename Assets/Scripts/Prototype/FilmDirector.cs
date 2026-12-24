using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs one session in film mode (DESIGN 4, 11, 13): Idle until the trainee stands or sits still, then the fixed
/// timeline from `intro` to `end`, then back to Idle for the next trainee. Everything that happens is hung on the
/// <see cref="CueTimeline"/>'s cues and clock, so nothing the trainee does changes when anything happens.
///
/// What it does at each cue: glides at `step_on` and `one_more` (11.4), plank events (13.3), lightning at `harness`
/// and `plank`, the truck, gust and pedestrian after `nobody`, the vertigo freeze and the fall variant at `kick`
/// (13.4), black at `cut`, bedroom placement at `wake` (12.7), and the end sequence (4).
/// Headset off pauses and mutes; back on within 60 s resumes, later returns to Idle (4, 11.7).
/// Section 14 additions: the intro opens like eyes with a distant flash in the fog; the fog closes in at `voices` and
/// opens at `one_more`; the legs tremble and the controllers rumble from `sway` to `kick`; the bedroom's morning and
/// hallway light; sound hooks (<see cref="SoundCues"/>) that <see cref="FilmAudio"/> plays.
/// Walk mode, the trainer menu and the hand moments are not part of this step.
///
/// Guided actions (docs/INTERACTION_PLAN.md, build contract slice 1): with settings.interaction VoiceWaits the voice
/// waits at the end of a line for its action (<see cref="GuidedActions"/> closes gates on the timeline), and the step
/// onto the plank happens when that action completes, done or assisted, instead of on the `step_on` cue. From
/// `one_more` on nothing waits, and nothing the trainee does moves the fall (except the early fall, W4 below). With FixedFilm, or without a
/// GuidedActions, the film is exactly the fixed one described above.
/// Slice 2 (settings.waitForever, the default): every wait before `one_more` lasts until the action is done. `one_more`
/// does not wait (user decision 2026-12-22: a hold split its sentence); in walk mode a trainee who does not step stays
/// where they are and falls from there. Idle under VoiceWaits starts on a trigger, not on
/// stillness; the trainer can end a wait (<see cref="TrainerEscape"/>).
/// Slice 2 part B: VoiceWaits is walk mode (<see cref="WalkMode"/>, <see cref="WalkControls"/>): no glides, no
/// "Yerinde kal" dim, no seated lift; the landing on the plank comes when the head first crosses s = 0 after `step_on`.
/// Slice 3, W3: the harness (<see cref="HarnessGrab"/>) can be taken in a VoiceWaits run, slips from the hand at
/// `must_cross` and is back on the pallets at Idle.
/// Slice 3, W4 (VISION "Early fall"): in a VoiceWaits run before `kick`, a head that really walks off the side of the
/// plank over the gap (<see cref="InEarlyFallZone"/> for earlyFallDwell) falls at once: the fall rush and instant black,
/// all of the site's sound stopped, the body hidden, a held harness dropped, the open actions closed without completing
/// (<see cref="ActionState.Cancelled"/>), the clock frozen (<see cref="CueTimeline.Freeze"/>); after earlyFallBlack and
/// the optional narrator line (<see cref="FilmAudio.EarlyFallLine"/>) the clock jumps to `black`
/// (<see cref="CueTimeline.JumpTo"/>) and the film goes on into the bedroom exactly as after the normal fall.
/// </summary>
public class FilmDirector : MonoBehaviour
{
    /// <summary>Black also covers the early fall's black before the jump to `black` (W4, <see cref="EarlyFell"/>).</summary>
    public enum Phase { Idle, Running, Falling, Black, Bedroom, Ending }

    [SerializeField] PrototypeSettings settings;
    [SerializeField] CueTimeline timeline;
    [SerializeField] RigPlacement placement;
    [SerializeField] Transform head;
    [SerializeField] ViewFader fader;
    [SerializeField] PlankMotion plank;
    [SerializeField] VertigoEffect vertigo;
    [SerializeField] SceneEffects effects;
    [SerializeField] ScriptedMover truck;
    [SerializeField] ScriptedMover pedestrian;
    [SerializeField] StreetTraffic streetBelow;
    [Tooltip("Sitting-up spot on the bed: on the mattress top, facing away from the headboard (DESIGN 12.7).")]
    [SerializeField] Transform bedSpot;
    [Header("Section 14 additions (optional: missing ones are skipped)")]
    [SerializeField] FeetStandIn feet;
    [SerializeField] ControllerHaptics haptics;
    [SerializeField] SoundCues sounds;
    [SerializeField] BedroomEffects bedroom;
    [SerializeField] Seagull seagull;
    [SerializeField] PalmRain palm;
    [SerializeField] Wristwatch watch;
    [SerializeField] HandGloves gloves;
    [Tooltip("Gloves on the held Touch controllers (slice 2, A4); dressed for the dream like the hand gloves.")]
    [SerializeField] ControllerHands controllerGloves;
    [Tooltip("The actions the voice waits for (settings.interaction VoiceWaits). Missing: the fixed film.")]
    [SerializeField] GuidedActions actions;
    [Tooltip("The harness to take and put back (slice 3, W3): allowed in a VoiceWaits run, slips at `must_cross`, back on " +
             "the pallets at Idle. Missing: nothing to take.")]
    [SerializeField] HarnessGrab harness;
    [Tooltip("The film's sound, for the early fall (slice 3, W4): the site stops, the fall rush, the narrator's line in the " +
             "black. Missing: the early fall is silent and has no line.")]
    [SerializeField] FilmAudio filmAudio;

    public Phase Current { get; private set; } = Phase.Idle;
    public bool Paused { get; private set; }
    public float IdleStill { get; private set; }
    /// <summary>Drop at the moment of the cut, metres (variant A), for checks.</summary>
    public float DropAtCut { get; private set; } = float.NaN;
    /// <summary>Eye height above the street at the cut, metres (DESIGN 13.4: at least 3 m).</summary>
    public float EyeAboveStreetAtCut { get; private set; } = float.NaN;
    /// <summary>Head height median measured in the 3 s before the start (12.5).</summary>
    public float StartHeadHeight { get; private set; }
    public CueTimeline Timeline => timeline;
    public PrototypeSettings Settings => settings;
    public GuidedActions Actions { get => actions; set => actions = value; }
    public HarnessGrab Harness { get => harness; set => harness = value; }
    public FilmAudio Audio { get => filmAudio; set => filmAudio = value; }
    /// <summary>This run ended on the site in an early fall (W4); false again at the next start or Idle.</summary>
    public bool EarlyFell { get; private set; }
    /// <summary>Film time of the early fall, NaN when there was none in this run.</summary>
    public float EarlyFallTime { get; private set; } = float.NaN;
    /// <summary>Seconds after the early fall at which its narrator line was asked for (NaN before; also with an empty slot).</summary>
    public float EarlyFallLineAt { get; private set; } = float.NaN;
    /// <summary>How long the head has been in the early fall zone without a break, seconds (game time).</summary>
    public float EarlyFallDwell => earlyFallDwell;
    /// <summary>
    /// An early fall can come now (W4): a walk-mode (VoiceWaits) run, Running (not Idle, not paused, not falling, not the
    /// bedroom), its clock running and not paused or frozen, before `kick`, with a `black` cue to go on from.
    /// </summary>
    public bool EarlyFallArmed =>
        WalkMode && Current == Phase.Running && !Paused && started && timeline.Running && !timeline.Paused && !timeline.Frozen
        && float.IsNaN(kickTime) && (float.IsNaN(kickCueTime) || timeline.Time < kickCueTime - 1e-4f)
        && !float.IsNaN(timeline.TimeOf("black"));
    /// <summary>This run waits for the guided actions (VoiceWaits and a GuidedActions to ask); fixed for the whole run.</summary>
    public bool VoiceWaits { get; private set; }
    /// <summary>
    /// This run is walk mode (build contract slice 2, part B: VoiceWaits is walk mode): the trainee walks for real and by
    /// thumbstick (<see cref="WalkControls"/>) inside transparent walls; no glide, no stay-in-place dim, no seated lift;
    /// the foot lands on the plank when the head first crosses s = 0 after the `step_on` cue. Fixed for the whole run.
    /// </summary>
    public bool WalkMode => VoiceWaits;
    /// <summary>Walk mode: the head has crossed onto the plank in this run (landing sound and heartbeat done).</summary>
    public bool Landed => !float.IsNaN(landedTime);
    /// <summary>
    /// Head position relative to the rig at the start of the run; moving far from it dims the view. A real step the
    /// voice asked for moves it along (VoiceWaits).
    /// </summary>
    public Vector3 SpotLocal { get; private set; }

    /// <summary>
    /// Is someone wearing the headset? Idle only counts stillness while it is worn, so a headset lying on a table
    /// does not start the film. Defaults to Meta's proximity sensor when an OVRManager exists, else always true.
    /// </summary>
    public System.Func<bool> UserPresent { get; set; }

    readonly List<float> headHeights = new List<float>();
    Vector3 lastHeadLocal;
    Quaternion lastHeadRotation;
    float kickTime = float.NaN;
    // Seconds since the kick, from the frame clock: the narration clock behind timeline.Time can step in ~21 ms audio
    // blocks, which showed as a stutter in the 0.9 s drop (audit 2026-12-09).
    float fallClock;
    /// <summary>Why the run is paused (DESIGN 11.7); it resumes when every reason has cleared.</summary>
    [System.Flags] public enum PauseReason { None = 0, Headset = 1, Focus = 2, Tracking = 4, TrackingOrigin = 8 }
    public PauseReason PauseReasons { get; private set; }
    float savedFadeLevel;
    string savedFadeText = "";
    bool gritScheduled;
    bool dimmed;
    float headsetOffAt, focusLostAt;
    // The longest the headset was off or the app out of focus within the current pause.
    float longestAway;
    float pausedTimeScale = 1f;
    bool started;
    float swayTime = float.NaN, joltTime = float.NaN, kickCueTime = float.NaN;
    // VoiceWaits: film time at which the foot landed on the plank (the step action completed); NaN before.
    float landedTime = float.NaN;
    // W4: the head's time in the early fall zone; the early fall's black (its clock, its line, the jump still to come).
    float earlyFallDwell;
    // The stick moved the head into the zone (or while it entered): no dwell until the head leaves the zone again.
    bool earlyFallByStick;
    Vector3 lastWalk;
    bool earlyFallPending;
    float earlyFallClock;
    float earlyFallLineLength;

    // ---- Tracking origin change (headset run 2026-12-20: the floor set again mid-run put the eye into the slab) ----
    /// <summary>Frames to wait after the change at least: the runtime applies a pending change a little later.</summary>
    public const int RecalibrateMinFrames = 24;
    /// <summary>Steady frames in a row before the head is measured again (about 0.17 s at 72 fps).</summary>
    public const int RecalibrateSteadyFrames = 12;
    /// <summary>Frames after which the run goes on with whatever was measured (5 s at 72 fps), steady or not.</summary>
    public const int RecalibrateMaxFrames = 360;
    /// <summary>Most the head may move (metres) and turn (degrees) in one frame and still count as steady.</summary>
    public const float RecalibrateStepMove = 0.005f, RecalibrateStepTurn = 0.5f;
    /// <summary>How many frames of head pose are kept; the oldest is the pose from before the change.</summary>
    const int PoseHistory = 6;
    /// <summary>
    /// Frames after a pause for the headset, the system menu or tracking clears in which the pose history stays as it
    /// was before that pause (1 s at 72 fps). The floor set from the system menu moves the head while the menu is still
    /// open (0.28 s before the event) and raises the event 0.10-0.19 s after focus is back (headset run 2026-12-20), so
    /// the poses of those frames are already the changed ones.
    /// </summary>
    public const int PoseHoldAfterAway = 72;
    readonly Vector3[] poseLocal = new Vector3[PoseHistory];
    readonly float[] poseYaw = new float[PoseHistory];
    int poseCount, poseNext;
    // Frames left of the hold after an away pause; whether the pause in progress had an away reason.
    int poseHold;
    bool pauseWasAway;
    // The first frame after such a pause: a head already in the early fall's zone then did not step there.
    bool backFromAway;
    bool recalibrating;
    int recalibrateFrames, recalibrateSteady, recalibrateEvents;
    Vector3 recalibrateFromLocal, recalibrateLastLocal;
    float recalibrateFromYaw;
    // For the log line: what raised the change, where the pose from before came from, frames since the away pause.
    string recalibrateCause = "", recalibrateFromSource = "";
    int recalibrateHoldAge = -1;
    Quaternion recalibrateLastRotation;
    readonly List<float> recalibrateHeights = new List<float>();
    /// <summary>Waiting for a steady head after a tracking origin change (the run is paused and black meanwhile).</summary>
    public bool Recalibrating => recalibrating;
    /// <summary>Completed re-measurements after a tracking origin change, for checks.</summary>
    public int Recalibrations { get; private set; }

    void Start()
    {
        timeline.CueFired += OnCue;
        if (OVRManagerPresent())
        {
            UserPresent ??= () => OVRManager.instance == null || OVRManager.instance.isUserPresent;
            OVRManager.HMDUnmounted += HeadsetRemoved;
            OVRManager.HMDMounted += HeadsetPutOn;
            OVRManager.InputFocusLost += FocusLost;
            OVRManager.InputFocusAcquired += FocusAcquired;
            OVRManager.TrackingLost += TrackingLost;
            OVRManager.TrackingAcquired += TrackingAcquired;
            OVRManager.TrackingOriginChangePending += OnTrackingOriginChangePending;
            if (OVRManager.display != null) OVRManager.display.RecenteredPose += OnRecenteredPose;
        }
        GoIdle();
        started = true;
    }

    void OnDestroy()
    {
        if (timeline != null) timeline.CueFired -= OnCue;
        if (actions != null) actions.Completed -= OnActionCompleted;
        OVRManager.HMDUnmounted -= HeadsetRemoved;
        OVRManager.HMDMounted -= HeadsetPutOn;
        OVRManager.InputFocusLost -= FocusLost;
        OVRManager.InputFocusAcquired -= FocusAcquired;
        OVRManager.TrackingLost -= TrackingLost;
        OVRManager.TrackingAcquired -= TrackingAcquired;
        OVRManager.TrackingOriginChangePending -= OnTrackingOriginChangePending;
        if (OVRManager.display != null) OVRManager.display.RecenteredPose -= OnRecenteredPose;
        if (Paused) { Time.timeScale = pausedTimeScale; AudioListener.pause = false; }
    }

    static bool OVRManagerPresent() => FindFirstObjectByType<OVRManager>() != null;

    /// <summary>Back to Idle at once (trainer restart, end of the run, headset off too long). The view goes black first.</summary>
    public void GoIdle()
    {
        if (Paused) { Paused = false; Time.timeScale = pausedTimeScale; AudioListener.pause = false; }
        PauseReasons = PauseReason.None;
        recalibrating = false;
        pauseWasAway = false;
        poseHold = 0;
        // Stopping the clock drops its gates, so a hold ends here; the actions go back to waiting for their cues.
        timeline.Stop();
        if (actions != null) actions.ResetAll();
        ResetEarlyFall();
        if (truck != null) truck.ClockHeld = false;
        fader.Set(1f);
        fader.SetDim(false, 0f);
        dimmed = false;
        fader.SetText(Strings.IdleFilm);
        placement.ResetAll();
        if (plank != null) plank.ResetPlank();
        if (vertigo != null) { vertigo.ResetEffect(); vertigo.Active = false; }
        SetVoid(false);
        if (feet != null) { feet.Hidden = false; feet.SitInBed(null); }
        if (effects != null) { effects.ResetEffects(); effects.SetRain(true); }
        StopBody();
        if (sounds != null) { sounds.StopAll(0f); sounds.ResetCues(); }
        if (bedroom != null) bedroom.ResetBedroom();
        if (seagull != null) seagull.ResetBird();
        if (palm != null) palm.ResetMoment();
        if (watch != null) watch.Worn = false;
        if (gloves != null) gloves.Dressed = false;
        if (controllerGloves != null) controllerGloves.Dressed = false;
        // The harness back on the pallets, out of reach until the next VoiceWaits run (W3).
        if (harness != null) { harness.Allowed = false; harness.ResetHarness(); }
        if (truck != null) truck.ResetMover();
        if (pedestrian != null) pedestrian.ResetMover();
        if (streetBelow != null) streetBelow.enabled = true;
        headHeights.Clear();
        IdleStill = 0f;
        lastHeadLocal = placement.HeadLocal;
        lastHeadRotation = head.localRotation;
        Current = Phase.Idle;
    }

    /// <summary>Starts the film now (also what Idle does after 3 s of standing still).</summary>
    public void StartRun()
    {
        if (Paused) return;
        // Still black: place the head on the start spot, lift a seated trainee to standing eye height (12.5). Walk mode
        // (slice 2, B5): the head's floor position becomes the start spot (s = -0.6, d = 0), looking along the plank,
        // wherever it stands in the room; no lift (DESIGN 12.2: the slab top is the real floor in walk mode).
        VoiceWaits = settings.interaction == InteractionModel.VoiceWaits && actions != null;
        placement.ResetAll();
        StartHeadHeight = Median(headHeights, placement.HeadLocal.y);
        bool seated = StartHeadHeight < settings.seatedHeadHeight;
        placement.SetLift(seated && !WalkMode ? settings.standingEyeHeight - StartHeadHeight : 0f);
        SpotLocal = placement.HeadLocal;
        if (vertigo != null) { vertigo.ResetEffect(); vertigo.Active = true; }
        kickTime = float.NaN;
        gritScheduled = false;
        DropAtCut = float.NaN;
        EyeAboveStreetAtCut = float.NaN;
        swayTime = timeline.TimeOf("sway");
        joltTime = timeline.TimeOf("jolt");
        kickCueTime = timeline.TimeOf("kick");
        fader.SetText("");
        // The watch is on the wrist the whole dream (DESIGN 11.3), whether or not the trainee looks at it.
        if (watch != null) watch.Worn = true;
        if (gloves != null) gloves.Dressed = true;   // gloves for the dream only
        if (controllerGloves != null) controllerGloves.Dressed = true;
        if (feet != null) feet.SitInBed(null);
        landedTime = float.NaN;
        ResetEarlyFall();
        Current = Phase.Running;
        timeline.Play();
        if (VoiceWaits)
        {
            // waitForever is read from the same settings unless the actions were given their own.
            if (actions.Settings == null) actions.Settings = settings;
            // Walk mode (B4): the steps are positions on the plank, read from the same placement as the film's.
            if (actions.Placement == null) actions.Placement = placement;
            // The harness to take (W3), unless the actions were given their own.
            if (actions.Harness == null && harness != null) actions.Harness = harness;
            actions.Completed -= OnActionCompleted;
            actions.Completed += OnActionCompleted;
            actions.Begin(timeline, timeline.Table);
        }
        // The harness can be taken in a VoiceWaits run only; the fixed film stays as it was (W3).
        if (harness != null)
        {
            harness.ResetHarness();
            harness.Allowed = VoiceWaits;
        }
    }

    void Update()
    {
        if (!started) return;
        if (recalibrating) StepRecalibration();
        if (Paused) return;
        switch (Current)
        {
            case Phase.Idle:
                UpdateIdle(Time.deltaTime);
                break;
            case Phase.Running:
            case Phase.Bedroom:
                // Walk mode: real walking off the plank's side over the gap falls at once (W4); nothing else runs then.
                if (WalkMode && Current == Phase.Running)
                {
                    UpdateEarlyFall(Time.deltaTime);
                    if (Current != Phase.Running) break;
                }
                // While the voice waits the truck drives on, but still aims for its place in the film.
                if (truck != null) truck.ClockHeld = timeline.Holding;
                UpdateBody(timeline.Time);
                if (sounds != null) sounds.Tick(timeline.Time);
                UpdateDarkFog(timeline.Time);
                // Walk mode: on the site the transparent walls (WalkControls) replace the "Yerinde kal" dim (slice 2, B3);
                // the bedroom has no walls and keeps it.
                if (!WalkMode || Current == Phase.Bedroom) UpdateStayInPlace();
                if (WalkMode && Current == Phase.Running) UpdateLanding();
                // Walk mode: only once the foot has landed (a lean over the edge in the first lines is not a step).
                if (Current == Phase.Running && !gritScheduled && placement.HeadS > 0f && (!WalkMode || Landed))
                {
                    // Grit rolls off the edge 2 s after the head crosses it (13.3).
                    gritScheduled = true;
                    timeline.Schedule(settings.gritDelay, () =>
                    {
                        if (effects != null) effects.DropGrit();
                        if (sounds != null) sounds.Grit(timeline.Time);
                    });
                }
                break;
            case Phase.Falling:
                fallClock += Time.deltaTime;
                UpdateFall(fallClock);
                break;
            case Phase.Black:
                if (earlyFallPending) UpdateEarlyFallBlack(Time.deltaTime);
                break;
            case Phase.Ending:
                if (sounds != null) sounds.Tick(timeline.Time);
                break;
        }
    }

    /// <summary>
    /// The dark fog (vertigo variant DarkFog): from `step_on` it darkens to darkFogBase over darkFogRampTime, from
    /// `sway` to `jolt` on to full, and closes in a little on every plank heartbeat. Off in the bedroom and for every
    /// other variant. When the voice waits it starts when the foot lands on the plank, not on the cue.
    /// </summary>
    void UpdateDarkFog(float t)
    {
        if (effects == null) return;
        var s = settings;
        if (Current != Phase.Running || s.vertigoVariant != VertigoVariant.DarkFog) { effects.SetDarkness(0f, 0f); return; }
        float stepOn = VoiceWaits ? landedTime : timeline.TimeOf("step_on");
        float amount = float.IsNaN(stepOn) ? 0f : s.darkFogBase * Mathf.SmoothStep(0f, 1f, (t - stepOn) / Mathf.Max(0.01f, s.darkFogRampTime));
        if (!float.IsNaN(swayTime) && t >= swayTime)
            amount = Mathf.Lerp(amount, 1f, SwayWeight(t, swayTime, joltTime));
        float pulse = 0f;
        if (sounds != null && sounds.BeatTimes.Count > 0)
            pulse = SceneEffects.BeatPulse(t - sounds.BeatTimes[sounds.BeatTimes.Count - 1], s.darkFogPulseAttack, s.darkFogPulseRelease);
        effects.SetDarkness(amount, pulse * amount);
    }

    /// <summary>
    /// Trembling legs and the controller rumble (DESIGN 14: sway): from `sway` they grow until `jolt` and hold until
    /// `kick`. Only the legs stand-in shakes and only the controllers buzz; the view never moves (12.8).
    /// </summary>
    void UpdateBody(float t)
    {
        if (Current != Phase.Running || float.IsNaN(swayTime) || t < swayTime) return;
        float u = SwayWeight(t, swayTime, joltTime);
        var s = settings;
        if (feet != null) feet.Tremble = Mathf.Lerp(s.trembleFrom, s.trembleTo, u);
        if (haptics != null) haptics.SetRumble(Mathf.Lerp(s.swayRumbleFrom, s.swayRumbleTo, u));
    }

    /// <summary>0 at `sway`, 1 at `jolt` and after. Public for tests.</summary>
    public static float SwayWeight(float t, float sway, float jolt)
    {
        if (float.IsNaN(jolt) || jolt <= sway) return 1f;
        return Mathf.Clamp01((t - sway) / (jolt - sway));
    }

    void StopBody()
    {
        if (feet != null) feet.Tremble = 0f;
        if (haptics != null) haptics.StopAll();
    }

    void UpdateIdle(float dt)
    {
        // Still: head hardly moving and hardly turning (4: "stood or sat still, looking ahead, for 3 s").
        Vector3 local = placement.HeadLocal;
        if (UserPresent != null && !UserPresent())
        {
            IdleStill = 0f;
            headHeights.Clear();
            lastHeadLocal = local;
            lastHeadRotation = head.localRotation;
            return;
        }
        float speed = dt > 0f ? (local - lastHeadLocal).magnitude / dt : 0f;
        float turn = dt > 0f ? Quaternion.Angle(lastHeadRotation, head.localRotation) / dt : 0f;
        lastHeadLocal = local;
        lastHeadRotation = head.localRotation;
        if (speed < settings.stillSpeed && turn < settings.stillTurnRate)
        {
            IdleStill += dt;
            headHeights.Add(local.y);
            // Waiting for a trigger, Idle can stay still for minutes: the median needs only the recent heights.
            if (headHeights.Count > 4000) headHeights.RemoveRange(0, 2000);
        }
        else
        {
            IdleStill = 0f;
            headHeights.Clear();
        }
        // Slice 2 (A1): when the voice waits, a trigger starts the run (TrainerControls, DesktopPreview); standing still
        // starts only the fixed film. Read live, so a setting changed in Idle counts at once.
        if (IdleStill >= settings.idleStillTime && StartsByItself) StartRun();
    }

    /// <summary>This run's voice waits for `one_more` too (VoiceWaits with waitForever, slice 2).</summary>
    bool WaitsForOneMore => VoiceWaits && actions != null && actions.WaitForever && actions.Holds("one_more");
    float glide2Earliest;

    /// <summary>
    /// Idle starts the run after idleStillTime of stillness: only for the fixed film (FixedFilm, or no GuidedActions to
    /// ask). With the voice waiting a trigger starts it (build contract slice 2, A1).
    /// </summary>
    public bool StartsByItself => settings.interaction != InteractionModel.VoiceWaits || actions == null;

    /// <summary>
    /// The trainer's escape during a wait (slice 2, A2: both index triggers held 2 s; desktop key N): the action the
    /// voice is waiting for completes as Assisted and the film goes on. False when the voice is not waiting.
    /// </summary>
    public bool TrainerEscape()
    {
        if (!VoiceWaits || Paused || Current != Phase.Running || actions == null) return false;
        return actions.CompleteHeldAsAssisted();
    }

    void UpdateStayInPlace()
    {
        Vector3 offset = placement.HeadLocal - SpotLocal;
        offset.y = 0f;
        bool away = offset.magnitude > settings.leaveSpotDistance;
        if (away != dimmed)
        {
            dimmed = away;
            fader.SetDim(away, settings.leaveSpotDimTime);
        }
    }

    /// <summary>
    /// Walk mode (slice 2, B4): the first time the head crosses s = 0 after the `step_on` cue, the foot lands on the
    /// plank: the landing sound and the plank heartbeat. No dip, no glide (the dip and the glide after a real step were
    /// the "teleport" of the second headset run). Before the cue the edge is inside the slab's limit (s &lt;= 0.1), and
    /// leaning over it there must not start the heartbeat and the dark fog during the first lines.
    /// </summary>
    void UpdateLanding()
    {
        if (!float.IsNaN(landedTime)) return;
        float stepOn = timeline.TimeOf("step_on");
        if (float.IsNaN(stepOn) || timeline.Time < stepOn - 1e-4f) return;
        if (placement.HeadS <= 0f) return;
        landedTime = timeline.Time;
        LandOnPlank(false);
    }

    void ClearDim()
    {
        dimmed = false;
        fader.SetDim(false, settings.leaveSpotDimTime);
    }

    /// <summary>Fall drop for the current variant, t seconds after `kick` (13.4).</summary>
    public static float DropAt(PrototypeSettings s, FallVariant variant, float t)
    {
        if (t <= 0f) return 0f;
        switch (variant)
        {
            case FallVariant.A:
            case FallVariant.Void: return 0.5f * s.gravity * t * t;
            case FallVariant.C:
                float u = Mathf.Clamp01(t / s.variantCSinkTime);
                return s.variantCSink * u * u * (3f - 2f * u);
            default: return 0f;
        }
    }

    void UpdateFall(float t)
    {
        var variant = settings.fallVariant;
        placement.SetDrop(DropAt(settings, variant, t));
        if (variant == FallVariant.C)
        {
            float fadeStart = settings.variantCSinkTime - settings.variantCFadeTime;
            fader.Set(Mathf.Clamp01((t - fadeStart) / settings.variantCFadeTime));
        }
    }

    void OnCue(string cue)
    {
        var s = settings;
        switch (cue)
        {
            case "intro":
                // The dream starts like it ends: eyes opening (DESIGN 14), then a distant flash in the fog and its
                // thunder.
                fader.OpenEyes(s.wakeFadeTime);
                timeline.Schedule(s.introFlashDelay, () => { if (effects != null) effects.Lightning(false, s.introFlashSurface); });
                timeline.Schedule(s.introFlashDelay + s.introThunderDelay, () => { if (sounds != null) sounds.Thunder(timeline.Time, true); });
                break;
            case "palm":
                // Hand moment (11.3): open until the next cue; doing nothing changes nothing.
                if (palm != null) palm.OpenWindow();
                break;
            case "factory":
                if (palm != null) palm.CloseWindow();
                break;
            case "harness":
                // A global flash (_LightningFlash in the site shader): it lights the harness wherever it is (W3).
                Lightning(false);
                break;
            case "must_cross":
                // A harness still in the hand slips from it and falls (W3).
                if (harness != null) harness.Slip();
                timeline.Schedule(s.seagullDelay, () => { if (seagull != null) seagull.TakeOff(); });
                break;
            case "dirty":
                if (sounds != null) sounds.GustAtNape(timeline.Time);
                break;
            case "plank":
                Lightning(true);
                timeline.Schedule(s.plankThunderDelay, () => { if (sounds != null) sounds.Thunder(timeline.Time, false); });
                break;
            case "step_on":
                // The fixed film puts the foot on the plank with the cue. When the voice waits, the trainee's own step
                // does it, or the film after the wait (OnActionCompleted).
                if (!VoiceWaits) StepOntoPlank(s.glide1Delay);
                // The truck drives in along the streets (ScriptedMover path), so it starts before `nobody` to be under
                // the plank at nobody + truckUnderPlank (at once if the lead is longer than the time left).
                float nobody = timeline.TimeOf("nobody");
                if (truck != null && !float.IsNaN(nobody))
                    timeline.At(nobody + s.truckUnderPlank - truck.LeadTime, () => truck.Play());
                break;
            case "nobody":
                timeline.Schedule(s.gustDelay, () =>
                {
                    if (plank != null) plank.Drift();
                    if (effects != null) effects.Gust();
                });
                timeline.Schedule(s.pedestrianDelay, () => { if (pedestrian != null) pedestrian.Play(); });
                timeline.Schedule(s.sighDelay, () => { if (sounds != null) sounds.RainDip(timeline.Time); });
                break;
            case "slippery":
                // The slip lands on "ayakkabinin alti kayiyor", not on the cue's first word.
                timeline.Schedule(s.slipDelay, () =>
                {
                    if (plank != null) plank.Slip();
                    if (sounds != null) sounds.BootSqueak(timeline.Time);
                    if (haptics != null) haptics.Pulse(s.slipPulseAmplitude, s.slipPulseTime);
                });
                break;
            case "voices":
                // The world closes in: only the plank, the gap and the street below remain (DESIGN 14).
                timeline.Schedule(s.voicesFogDelay, () => { if (effects != null) effects.CloseFog(s.voicesFogCloseTime); });
                break;
            case "one_more":
                if (effects != null) effects.OpenFog(s.oneMoreFogOpenTime);
                if (plank != null) plank.Dip(s.oneMoreDip);
                // Waiting forever, `one_more` holds the voice until the step (slice 2, A2), so the second glide follows the
                // step (or the trainer's escape), never before its usual time: see OnActionCompleted.
                glide2Earliest = timeline.Time + s.glide2Delay;
                // Walk mode: nothing carries the trainee (slice 2, B4).
                if (!WaitsForOneMore && !WalkMode)
                    timeline.Schedule(s.glide2Delay, () => placement.StartAdvance(RigPlacement.Motion.Glide, s.glide2Target, s.glideSpeed));
                break;
            case "sway":
                if (plank != null)
                {
                    float jolt = timeline.TimeOf("jolt");
                    plank.StartSway(float.IsNaN(jolt) ? 2.7f : jolt - timeline.Time);
                }
                break;
            case "jolt":
                if (plank != null) plank.Jolt();
                break;
            case "kick":
                Kick();
                break;
            case "cut":
                if (Current == Phase.Falling && (s.fallVariant == FallVariant.A || s.fallVariant == FallVariant.Void))
                {
                    // At the cut the view goes black: take the drop from the cue clock, so the check is exact.
                    UpdateFall(timeline.Time - kickTime);
                    DropAtCut = placement.Drop;
                    EyeAboveStreetAtCut = head.position.y + s.slabHeight;
                }
                // Variant C has no cut: its own fade ends the sink (13.4).
                if (s.fallVariant != FallVariant.C) fader.Set(1f);
                break;
            case "black":
                float sinkEnd = kickTime + s.variantCSinkTime;
                if (s.fallVariant == FallVariant.C && Current == Phase.Falling && timeline.Time < sinkEnd) timeline.At(sinkEnd, EnterBlack);
                else EnterBlack();
                break;
            case "wake":
                PlaceInBedroom();
                if (bedroom != null) bedroom.ResetBedroom();
                if (sounds != null) sounds.RainOnWindow(timeline.Time);
                timeline.Schedule(s.wakeFadeDelay, () => fader.OpenEyes(s.wakeFadeTime));
                // The partner stays seated (user decision 2026-12-23): no slippers walking away, no door, and the
                // hallway light is already on (BedroomEffects).
                break;
            case "nightmare":
                if (bedroom != null) bedroom.MorningLight(s.morningLightFadeTime);
                if (sounds != null) sounds.StartCalmHeartbeat(timeline.Time, s.heartRateBedroom);
                break;
            case "end":
                Current = Phase.Ending;
                ClearDim();
                timeline.Schedule(s.endHold, () => fader.FadeTo(1f, s.endFade));
                timeline.Schedule(s.endHold + s.endFade, () => fader.SetText(Strings.TakeOffHeadset));
                timeline.Schedule(s.endHold + s.endFade + s.endTextTime, GoIdle);
                break;
        }
    }

    /// <summary>
    /// The foot lands on the plank: the plank dips, the void opens in the sound, the plank heartbeat starts, and after
    /// the delay the scene carries the trainee out to the first stop (11.4). The grit follows by itself once the head
    /// is past the edge.
    /// </summary>
    void StepOntoPlank(float glideDelay)
    {
        var s = settings;
        LandOnPlank(true);
        timeline.Schedule(glideDelay, () => placement.StartAdvance(RigPlacement.Motion.Glide, s.glide1Target, s.glideSpeed));
    }

    /// <summary>The foot on the plank: the plank dips (not in walk mode), the void opens in the sound, the heartbeat starts.</summary>
    void LandOnPlank(bool dip)
    {
        var s = settings;
        if (dip && plank != null) plank.Dip(s.stepOnDip);
        if (sounds != null) sounds.PlankLanding(timeline.Time);
        if (sounds != null && !float.IsNaN(kickCueTime))
        {
            float sway = swayTime, jolt = joltTime;
            sounds.StartPlankHeartbeat(timeline.Time, t => SoundCues.PlankHeartRate(s, t, sway, jolt), kickCueTime);
        }
    }

    /// <summary>
    /// The film's answers to the guided actions (VoiceWaits; build contract slice 1). Done: the trainee did it.
    /// Assisted: the voice waited its limit and the film does it itself. Nothing here moves a cue: `one_more` and
    /// everything after it keep the recording's times whatever the trainee does.
    /// </summary>
    void OnActionCompleted(GuidedAction action)
    {
        if (!VoiceWaits || Current != Phase.Running) return;
        bool byTrainee = action.State == ActionState.Done;
        switch (action.cue)
        {
            case "factory":
                // The lightning that shows the factory: when the trainee looks at it, or at the end of the wait.
                Lightning(false);
                break;
            case "plank":
                // The plank answers the look.
                if (byTrainee && sounds != null) sounds.PlankCreak(timeline.Time, 0.5f);
                break;
            case "step_on":
                // A real step: the stay-in-place spot goes with the trainee, so the view does not dim.
                if (byTrainee)
                {
                    SpotLocal = placement.HeadLocal;
                    // The plank answers the boot. Not at the assist: that sits right before the next line.
                    if (sounds != null) sounds.PlankCreak(timeline.Time, 0.85f);
                }
                // Walk mode (B4): the step is the head at s >= 0.3; the landing came when it crossed s = 0
                // (UpdateLanding), and nothing carries the trainee.
                if (WalkMode) break;
                landedTime = timeline.Time;
                StepOntoPlank(settings.stepGlideDelay);
                break;
            case "one_more":
                // Waiting forever: the second glide comes after the step, at its usual time at the earliest. Not in walk
                // mode: the trainee walks there.
                if (WaitsForOneMore && !WalkMode)
                {
                    var s = settings;
                    float delay = Mathf.Max(s.stepGlideDelay, glide2Earliest - timeline.Time);
                    timeline.Schedule(delay, () => placement.StartAdvance(RigPlacement.Motion.Glide, s.glide2Target, s.glideSpeed));
                }
                // Slice 1: the glide keeps its time on the cue; a real step only moves the spot, and the plank answers it.
                if (!byTrainee) break;
                SpotLocal = placement.HeadLocal;
                if (sounds != null) sounds.PlankCreak(timeline.Time, 0.7f);
                break;
        }
    }

    /// <summary>Black until the bedroom: the mix's own decay. Drop resets here, unseen (12.3).</summary>
    void EnterBlack()
    {
        if (Current != Phase.Falling && Current != Phase.Running) return;
        Current = Phase.Black;
        fader.Set(1f);
        placement.SetDrop(0f);
        if (feet != null) feet.Hidden = false;   // unseen, in the black
        placement.StopMotion();
        if (vertigo != null) { vertigo.ResetEffect(); vertigo.Active = false; }
        if (effects != null) { effects.SetRain(false); effects.ResetEffects(); }
        SetVoid(false);
        StopBody();
        if (sounds != null) sounds.StopHeartbeat();
        if (watch != null) watch.Worn = false;
        if (gloves != null) gloves.Dressed = false;
        if (controllerGloves != null) controllerGloves.Dressed = false;
        if (streetBelow != null) streetBelow.enabled = false;
    }

    readonly List<Renderer> hiddenForVoid = new List<Renderer>();
    Camera voidCamera;
    CameraClearFlags savedClearFlags;
    Color savedBackground;
    bool savedFog;
    Color savedFogColour;

    /// <summary>
    /// Variant Void: hides every renderer of the world (not the trainee's own legs, the rig's fader and the fall
    /// streaks) and turns the background into a dark grey void. Off restores it.
    /// </summary>
    public void SetVoid(bool on)
    {
        if (on == VoidOn) return;
        VoidOn = on;
        if (on)
        {
            var feet = FindFirstObjectByType<FeetStandIn>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.transform.IsChildOf(head.root)) continue;
                if (feet != null && r.transform.IsChildOf(feet.transform)) continue;
                if (r.gameObject.name == "FallStreaks") continue;
                r.enabled = false;
                hiddenForVoid.Add(r);
            }
            voidCamera = head.GetComponent<Camera>();
            if (voidCamera != null)
            {
                savedClearFlags = voidCamera.clearFlags;
                savedBackground = voidCamera.backgroundColor;
                voidCamera.clearFlags = CameraClearFlags.SolidColor;
                voidCamera.backgroundColor = settings.voidColour;
            }
            savedFog = RenderSettings.fog;
            savedFogColour = RenderSettings.fogColor;
            RenderSettings.fog = true;
            RenderSettings.fogColor = settings.voidColour;
        }
        else
        {
            foreach (var r in hiddenForVoid) if (r != null) r.enabled = true;
            hiddenForVoid.Clear();
            if (voidCamera != null)
            {
                voidCamera.clearFlags = savedClearFlags;
                voidCamera.backgroundColor = savedBackground;
            }
            RenderSettings.fog = savedFog;
            RenderSettings.fogColor = savedFogColour;
        }
    }

    public bool VoidOn { get; private set; }

    void Lightning(bool twice)
    {
        if (effects != null) effects.Lightning(twice);
    }

    void Kick()
    {
        kickTime = timeline.Time;
        fallClock = 0f;
        ClearDim();
        // The legs stop trembling and the buzz stops: the kick throws the trainee off.
        StopBody();
        // The trainee's own legs and body go with the kick: upright legs dropping under the view looked wrong.
        if (feet != null) feet.Hidden = true;
        // The falls that drop past the plank slip off it sideways, away from where the plank will be after its snap
        // (its side now plus the kick's). Variants B and C never reach the plank and do not slip.
        var falls = settings.fallVariant;
        bool pastThePlank = falls == FallVariant.A || falls == FallVariant.Void;
        float plankCentre = plank != null ? plank.Side + settings.kickSide : 0f;
        placement.FallSide = pastThePlank ? RigPlacement.FallSideFor(placement.HeadD, plankCentre) : 0f;
        // The stretch goes back to none at once and stays there: a frozen stretch bent the buildings while the view
        // dropped (user feedback 2026-12-08). The kick's jolt hides the change.
        if (vertigo != null) { vertigo.ResetEffect(); vertigo.Freeze(); }
        var variant = settings.fallVariant;
        if (variant == FallVariant.Void)
        {
            // The dark fog goes first, so the void keeps and later gives back the scene's own fog colour.
            if (effects != null) effects.SetDarkness(0f, 0f);
            SetVoid(true);
            if (effects != null) effects.SetRain(false);
        }
        if ((variant == FallVariant.A || variant == FallVariant.Void) && effects != null) effects.SetFallStreaks(head);
        if (plank != null)
        {
            if (variant == FallVariant.C) plank.Tip();
            else plank.Kick();
        }
        Current = Phase.Falling;
        placement.StopMotion();
        if (variant == FallVariant.B)
        {
            timeline.Schedule(settings.variantBBlackDelay, () => fader.Set(1f));
        }
        UpdateFall(0f);
    }

    // ---- Early fall (build contract slice 3, W4) ----

    /// <summary>
    /// The early fall's sideways threshold at s, metres from the plank's rest line (W4). earlyFallSide (0.55 since the
    /// user feedback 2026-12-23, was 0.45) where the stick's sideways reach is the plank's (walkSidePlank, 0.45, was
    /// 0.35): 0.10 m past the side wall. Where the stick reaches further, the slab part's corner over the gap
    /// (WalkLimits: |d| up to walkSideSlab, 0.75, while s &lt;= walkNarrowFrom), that reach plus the same margin, 0.85,
    /// over s up to walkNarrowFrom plus the margin, 0.25. The stick never takes the head past its
    /// reach (WalkLimits.ClampMove), so it can never bring the fall, and neither can a real lean of up to the margin from
    /// wherever it brought the head. Public for tests.
    /// </summary>
    public static float EarlyFallSideAt(PrototypeSettings s, float headS)
    {
        float margin = Mathf.Max(0f, s.earlyFallSide - s.walkSidePlank);
        float reach = headS <= s.walkNarrowFrom + margin ? Mathf.Max(s.walkSideSlab, s.walkSidePlank) : s.walkSidePlank;
        return Mathf.Max(s.earlyFallSide, reach + margin);
    }

    /// <summary>
    /// The head at (s, d) is off the side over the gap (W4): earlyFallFromS &lt; s &lt; gapWidth and |d| past
    /// <see cref="EarlyFallSideAt"/>. Forward and backward never count. Public for tests.
    /// </summary>
    public static bool InEarlyFallZone(PrototypeSettings s, float headS, float headD) =>
        headS > s.earlyFallFromS && headS < s.gapWidth && Mathf.Abs(headD) > EarlyFallSideAt(s, headS);

    void ResetEarlyFall()
    {
        EarlyFell = false;
        EarlyFallTime = float.NaN;
        EarlyFallLineAt = float.NaN;
        earlyFallDwell = 0f;
        earlyFallByStick = false;
        backFromAway = false;
        lastWalk = placement != null ? placement.Walk : Vector3.zero;
        earlyFallPending = false;
        earlyFallClock = 0f;
        earlyFallLineLength = 0f;
    }

    /// <summary>
    /// The dwell: the head in the zone without a break for earlyFallDwell, while armed, makes the early fall. A head the
    /// stick moved into the zone (the stick's walk changed since the last frame when it entered) counts nothing until it
    /// has left the zone again: WalkLimits.ClampMove lets the stick slide along s at the slab's 0.75 m once the head is a
    /// hair past the narrowing (s > walkNarrowFrom, a centimetre of lean or float noise), and past s = 0.25 that is in the
    /// zone. Only real walking brings the fall.
    /// </summary>
    void UpdateEarlyFall(float dt)
    {
        Vector3 walkNow = placement.Walk;
        bool stickMoved = (walkNow - lastWalk).sqrMagnitude > 1e-12f;
        lastWalk = walkNow;
        bool back = backFromAway;
        backFromAway = false;
        if (!EarlyFallArmed || !InEarlyFallZone(settings, placement.HeadS, placement.HeadD))
        {
            earlyFallDwell = 0f;
            earlyFallByStick = false;
            return;
        }
        // The same for a head that comes back from a pause already in the zone (the headset put on again beside the line):
        // it never stepped off.
        if (earlyFallDwell <= 0f && (stickMoved || back)) earlyFallByStick = true;
        if (earlyFallByStick)
        {
            earlyFallDwell = 0f;
            return;
        }
        earlyFallDwell += dt;
        if (earlyFallDwell >= settings.earlyFallDwell - 1e-4f) EarlyFall();
    }

    /// <summary>
    /// The early fall (W4): instant black with the fall rush, as variant B. The clock freezes here, so no cue, line or
    /// scheduled event of the site comes any more (truck, gull, gusts, grit, creaks: all dropped); the open actions close
    /// without completing and the hint goes; a held harness drops; the black's own resets run now (rain, effects,
    /// heartbeat, the dream's watch and gloves); the body is hidden as at the kick.
    /// </summary>
    void EarlyFall()
    {
        EarlyFell = true;
        earlyFallPending = true;
        EarlyFallTime = timeline.Time;
        earlyFallDwell = 0f;
        earlyFallClock = 0f;
        EarlyFallLineAt = float.NaN;
        earlyFallLineLength = 0f;
        timeline.Freeze();
        if (actions != null) actions.CancelOpen();
        if (harness != null)
        {
            harness.Slip();
            harness.Allowed = false;
        }
        // A palm window left open would rain on the palm in the bedroom (its `factory` close is skipped).
        if (palm != null) palm.CloseWindow();
        ClearDim();
        EnterBlack();
        // The body goes with the fall, as at the kick (the arms with it); shown again, unseen, before the jump.
        if (feet != null) feet.Hidden = true;
        if (sounds != null) sounds.StopAll(timeline.Time);
        if (filmAudio != null) filmAudio.EarlyFall(timeline.TimeOf("black"));
    }

    /// <summary>
    /// The early fall's black: earlyFallBlack, then the narrator's line if there is one (no wait without), then the jump
    /// to `black`. The `black` cue's EnterBlack finds the phase already Black; from there the run is the normal one.
    /// </summary>
    void UpdateEarlyFallBlack(float dt)
    {
        earlyFallClock += dt;
        if (earlyFallClock < settings.earlyFallBlack - 1e-4f) return;
        if (float.IsNaN(EarlyFallLineAt))
        {
            EarlyFallLineAt = earlyFallClock;
            earlyFallLineLength = filmAudio != null ? filmAudio.PlayEarlyFallLine() : 0f;
        }
        if (earlyFallClock < EarlyFallLineAt + earlyFallLineLength - 1e-4f) return;
        earlyFallPending = false;
        if (feet != null) feet.Hidden = false;   // unseen, in the black
        if (!timeline.JumpTo("black")) GoIdle();
    }

    /// <summary>Bedroom placement (12.7): head on the sitting-up spot, mattress top 0.75 m below the current head height.</summary>
    void PlaceInBedroom()
    {
        fader.Set(1f);
        if (bedSpot != null)
        {
            placement.PlaceHeadAt(bedSpot, bedSpot.position.y + settings.bedHeadAboveMattress);
        }
        // Awake: pyjamas and bare hands instead of the work clothes (user feedback 2026-12-24), changed in the black.
        if (feet != null) feet.SitInBed(bedSpot);
        if (controllerGloves != null) controllerGloves.Bare = true;
        SpotLocal = placement.HeadLocal;
        dimmed = false;
        Current = Phase.Bedroom;
    }

    /// <summary>Headset taken off: pause everything and mute (4, 11.7).</summary>
    public void HeadsetRemoved() => Interrupt(PauseReason.Headset);
    /// <summary>Headset back on: resume within the window, otherwise return to Idle.</summary>
    public void HeadsetPutOn() => HeadsetPutOn(Time.realtimeSinceStartup - headsetOffAt);
    public void HeadsetPutOn(float secondsOff) => Uninterrupt(PauseReason.Headset, secondsOff);
    /// <summary>System menu or boundary warning: the same as the headset coming off (11.7).</summary>
    public void FocusLost() => Interrupt(PauseReason.Focus);
    public void FocusAcquired() => Uninterrupt(PauseReason.Focus, Time.realtimeSinceStartup - focusLostAt);
    /// <summary>Head tracking lost: black with "Takip kayboldu", paused until it returns; never re-placed (11.7).</summary>
    public void TrackingLost() => Interrupt(PauseReason.Tracking);
    public void TrackingAcquired() => Uninterrupt(PauseReason.Tracking, 0f);

    void OnTrackingOriginChangePending(OVRManager.TrackingOrigin origin, OVRPose? poseInPreviousSpace) =>
        TrackingOriginChanged("origin " + origin);

    void OnRecenteredPose() => TrackingOriginChanged("recenter");

    void LateUpdate()
    {
        // The head pose of the last few frames, in the rig's space: the oldest is from before a tracking origin change,
        // whether the change shows in the head a frame before its event or after it. Kept as it was through a pause and
        // for PoseHoldAfterAway frames after one for the headset, the menu or tracking: a change made from the system
        // menu has already moved the head by the time its event comes.
        if (recalibrating || placement == null || Paused) return;
        if (poseHold > 0)
        {
            // The hold ran out without a change: the poses from before the pause say nothing about now.
            if (--poseHold == 0)
            {
                poseCount = 0;
                poseNext = 0;
            }
            else return;
        }
        poseLocal[poseNext] = placement.HeadLocal;
        poseYaw[poseNext] = placement.HeadLocalYaw;
        poseNext = (poseNext + 1) % PoseHistory;
        poseCount = Mathf.Min(poseCount + 1, PoseHistory);
    }

    /// <summary>
    /// The tracking origin changed under the trainee: the floor height was set again (Meta's floor setup, also from the
    /// system menu mid-run) or the view was recentred (OVRManager.TrackingOriginChangePending, OVRDisplay.RecenteredPose).
    /// Head heights and positions measured before mean something else now. In Idle only the measurements start again
    /// (the start re-places everything anyway). In a run: pause and black (<see cref="PauseReason.TrackingOrigin"/>),
    /// wait for a steady head, measure its height again, put it back where it was in the world on the floor plane and in
    /// yaw, the floor on the real floor (on the site: the lift set again from the new height, as at the start; in the
    /// bedroom: the head's old height), the stay-in-place spot moved along, and go on where the run was. Another change
    /// while waiting starts the wait again. Public for tests (they stand in for the events).
    /// </summary>
    public void TrackingOriginChanged() => TrackingOriginChanged("manual");

    /// <summary>As <see cref="TrackingOriginChanged()"/>, with what raised it for the log line.</summary>
    public void TrackingOriginChanged(string cause)
    {
        if (Current == Phase.Idle)
        {
            headHeights.Clear();
            IdleStill = 0f;
            lastHeadLocal = placement.HeadLocal;
            lastHeadRotation = head.localRotation;
            return;
        }
        if (!recalibrating)
        {
            // The oldest pose kept: before the change (and before the pause, if it came during one or soon after it).
            int oldest = poseCount < PoseHistory ? 0 : poseNext;
            recalibrateFromLocal = poseCount > 0 ? poseLocal[oldest] : placement.HeadLocal;
            recalibrateFromYaw = poseCount > 0 ? poseYaw[oldest] : placement.HeadLocalYaw;
            recalibrateFromSource = poseCount == 0 ? "now" : Paused ? "before pause (still paused)" :
                                    poseHold > 0 ? "before pause" : "history";
            recalibrateHoldAge = Paused ? 0 : poseHold > 0 ? PoseHoldAfterAway - poseHold : -1;
            recalibrateCause = cause;
            recalibrateEvents = 0;
            poseHold = 0;
        }
        recalibrateEvents++;
        recalibrating = true;
        recalibrateFrames = 0;
        recalibrateSteady = 0;
        recalibrateHeights.Clear();
        recalibrateLastLocal = placement.HeadLocal;
        recalibrateLastRotation = head.localRotation;
        Interrupt(PauseReason.TrackingOrigin);
    }

    /// <summary>
    /// One frame of the wait after a tracking origin change: counts steady frames (only once every other pause reason
    /// has cleared, so a change made from the system menu is measured after the menu has closed) and finishes when the
    /// head has been steady long enough, or at <see cref="RecalibrateMaxFrames"/>. Frame counts, not time: the clock is
    /// stopped while paused.
    /// </summary>
    void StepRecalibration()
    {
        Vector3 local = placement.HeadLocal;
        Quaternion rotation = head.localRotation;
        bool steady = (local - recalibrateLastLocal).magnitude <= RecalibrateStepMove &&
                      Quaternion.Angle(rotation, recalibrateLastRotation) <= RecalibrateStepTurn;
        recalibrateLastLocal = local;
        recalibrateLastRotation = rotation;
        if (PauseReasons != PauseReason.TrackingOrigin)
        {
            recalibrateFrames = 0;
            recalibrateSteady = 0;
            recalibrateHeights.Clear();
            return;
        }
        recalibrateFrames++;
        if (steady)
        {
            recalibrateSteady++;
            recalibrateHeights.Add(local.y);
        }
        else
        {
            recalibrateSteady = 0;
            recalibrateHeights.Clear();
        }
        if ((recalibrateFrames >= RecalibrateMinFrames && recalibrateSteady >= RecalibrateSteadyFrames) ||
            recalibrateFrames >= RecalibrateMaxFrames)
            FinishRecalibration();
    }

    /// <summary>Highest head over the floor taken as a person standing on it, metres (above it the origin is wrong).</summary>
    public const float MaxStandingHeadHeight = 2.2f;
    /// <summary>Lowest eye height taken as a person sitting over the floor, metres (below it the origin was wrong).</summary>
    public const float MinSeatedHeadHeight = 0.8f;

    /// <summary>
    /// The lift after a tracking origin change on the site, from the head's new tracked height and its eye height over
    /// the slab before the change. Film mode: as at the start (12.5), a head under the seated height is lifted to the
    /// standing eye height, else none. Walk mode: none while the new height is one a person standing on the floor can
    /// have (seated height .. <see cref="MaxStandingHeadHeight"/>), so the slab top is the real floor; outside it the
    /// origin is not on the floor (the Stage space falls back to eye level while the floor is set again, and the head
    /// reads about 0, which put the eye into the slab in the headset run of 2026-12-20): the eye stays at its height from
    /// before (or the standing eye height if that was not one a person can have, sitting or standing) until the next change puts the floor
    /// back. Public for tests.
    /// </summary>
    public static float LiftAfterOriginChange(PrototypeSettings s, bool walkMode, float height, float eyeBefore)
    {
        bool standing = height >= s.seatedHeadHeight && height <= MaxStandingHeadHeight;
        if (!walkMode) return height < s.seatedHeadHeight ? s.standingEyeHeight - height : 0f;
        if (standing) return 0f;
        // A seated trainee moving by the stick keeps their own eye height too (review 2026-12-24: a recentre lifted them
        // to the standing one).
        bool eyeWasOnTheFloor = eyeBefore >= MinSeatedHeadHeight && eyeBefore <= MaxStandingHeadHeight;
        return (eyeWasOnTheFloor ? eyeBefore : s.standingEyeHeight) - height;
    }

    void FinishRecalibration()
    {
        recalibrating = false;
        Recalibrations++;
        float height = Median(recalibrateHeights, placement.HeadLocal.y);
        Vector3 spotWorld = placement.RigToWorld(SpotLocal);
        Vector3 trackedNow = placement.HeadLocal;
        float trackedNowYaw = placement.HeadLocalYaw;
        Vector3 headBefore = head.position;
        float liftBefore = placement.Lift;
        switch (Current)
        {
            case Phase.Running:
                // The site: the floor stays the slab top; the new height sets the lift again (LiftAfterOriginChange).
                float eyeBefore = recalibrateFromLocal.y + placement.Lift;
                placement.Rebase(recalibrateFromLocal, recalibrateFromYaw, false);
                StartHeadHeight = height;
                placement.SetLift(LiftAfterOriginChange(settings, WalkMode, height, eyeBefore));
                break;
            case Phase.Bedroom:
            case Phase.Ending:
                // Sitting up on the bed: the head was placed at its height over the mattress (12.7) and stays there.
                placement.Rebase(recalibrateFromLocal, recalibrateFromYaw, true);
                break;
            // Black (after the kick, or the early fall's black; a fall paused goes to black): nothing on show, and the
            // bedroom places the head afresh.
        }
        SpotLocal = placement.WorldToRig(spotWorld);
        lastWalk = placement.Walk;
        LogRecalibration(height, trackedNow, trackedNowYaw, headBefore, liftBefore);
        // The pose history starts again from the new origin, at once: the poses from before the menu are spent.
        poseCount = 0;
        poseNext = 0;
        pauseWasAway = false;
        Uninterrupt(PauseReason.TrackingOrigin, 0f);
    }

    /// <summary>
    /// One line per re-measurement, for the headset log (adb logcat -s Unity): what raised it, where the pose from
    /// before came from, the tracked head before and after the change (rig space), the new height and lift, and how far
    /// the view was moved to put the head back. Invariant culture: a Turkish device would print decimal commas.
    /// </summary>
    void LogRecalibration(float height, Vector3 trackedNow, float trackedNowYaw, Vector3 headBefore, float liftBefore)
    {
        Vector3 headAfter = head.position;
        Vector3 jump = trackedNow - recalibrateFromLocal;
        float moved = new Vector2(headAfter.x - headBefore.x, headAfter.z - headBefore.z).magnitude;
        Debug.Log($"[FilmDirector] recalibrate cause={recalibrateCause} events={recalibrateEvents} phase={Current} " +
                  $"from={recalibrateFromSource} framesAfterPause={recalibrateHoldAge} " +
                  $"trackedBefore={F(recalibrateFromLocal)} yaw={F(recalibrateFromYaw, "F1")} " +
                  $"trackedAfter={F(trackedNow)} yaw={F(trackedNowYaw, "F1")} " +
                  $"jump={F(jump)} yawJump={F(Mathf.DeltaAngle(recalibrateFromYaw, trackedNowYaw), "F1")} " +
                  $"height={F(height)} lift={F(liftBefore)}->{F(placement.Lift)} " +
                  $"headWorld={F(headBefore)}->{F(headAfter)} horizontalMove={F(moved)}");
    }

    static string F(float v, string format = "F3") => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
    static string F(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";

    /// <summary>Clears every pause reason at once (offline audio capture, which has no headset). Public for tests.</summary>
    public void ClearInterruptions(float secondsOff)
    {
        if (PauseReasons == PauseReason.None) return;
        recalibrating = false;
        PauseReasons = PauseReason.Headset;
        Uninterrupt(PauseReason.Headset, secondsOff);
    }

    void Interrupt(PauseReason reason)
    {
        if (Current == Phase.Idle || (PauseReasons & reason) != 0) return;
        // Each reason's own start: a menu opened after a long tracking loss has not been open that long.
        if (reason == PauseReason.Headset) headsetOffAt = Time.realtimeSinceStartup;
        if (reason == PauseReason.Focus) focusLostAt = Time.realtimeSinceStartup;
        bool first = PauseReasons == PauseReason.None;
        PauseReasons |= reason;
        if (reason != PauseReason.TrackingOrigin) pauseWasAway = true;
        if (first)
        {
            // A pause breaks the early fall's dwell (W4): it counts only in the running film.
            earlyFallDwell = 0f;
            // Nobody is looking: a glide jumps to its end, and after the kick the run goes to black at once and waits
            // there, so on resume it continues into the bedroom (11.7).
            if (Current == Phase.Falling) EnterBlack();
            else placement.SnapToEnd();
            // The fade's target, not the level it happens to be at: a second pause during the resume fade (the floor set
            // from the menu: the event comes 0.10-0.19 s after focus is back) or during the eyes opening kept the view
            // almost black for the rest of the site (review 2026-12-24).
            savedFadeLevel = fader.FilmTarget;
            savedFadeText = fader.FilmText;
            fader.Set(1f);
            Paused = true;
            longestAway = 0f;
            pausedTimeScale = Time.timeScale;
            timeline.Pause();
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }
        if (reason == PauseReason.Tracking) fader.SetText(Strings.TrackingLost);
    }

    void Uninterrupt(PauseReason reason, float secondsOff)
    {
        if ((PauseReasons & reason) == 0) return;
        PauseReasons &= ~reason;
        if (reason == PauseReason.Tracking) fader.SetText(savedFadeText);
        else longestAway = Mathf.Max(longestAway, secondsOff);
        if (PauseReasons != PauseReason.None) return;
        // Back from the headset, the menu or tracking: the pose history keeps its poses from before for a while.
        poseHold = pauseWasAway ? PoseHoldAfterAway : 0;
        backFromAway = pauseWasAway;
        pauseWasAway = false;
        Paused = false;
        Time.timeScale = pausedTimeScale;
        AudioListener.pause = false;
        // Tracking loss alone has no time limit: the trainee never left (11.7). A headset left off for longer than the
        // window goes back to Idle whichever reason clears last: a headset taken off loses tracking too, and tracking
        // comes back last, which used to skip this check (device review 2026-12-13).
        if (longestAway > settings.pauseResumeWindow)
        {
            GoIdle();
            return;
        }
        fader.SetText(savedFadeText);
        fader.FadeTo(savedFadeLevel, settings.resumeFadeTime);
        timeline.Resume();
    }

    static float Median(List<float> values, float fallback)
    {
        if (values.Count == 0) return fallback;
        var sorted = new List<float>(values);
        sorted.Sort();
        return sorted[sorted.Count / 2];
    }
}
