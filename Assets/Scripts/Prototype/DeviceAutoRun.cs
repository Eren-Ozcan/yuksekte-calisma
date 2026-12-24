#if UNITY_EDITOR || WAH_AUTORUN
using System.Collections;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Plays the film on the headset with nobody wearing it, run after run, for the unattended device test: frame times, heat,
/// memory, exceptions and pictures of every step. Test builds only: compiled with WAH_AUTORUN
/// (ProjectBootstrap.BuildAndroidAutoRun) and started by `am start ... -e autoRun &lt;runs&gt;`; the normal APK has none of it.
/// The head is staged (the OVRCameraRig's tracking update is off and the eye anchor is posed here) and so are both
/// controllers; everything after that is the film's own path: the thumbstick walks, a controller's palm turns up, the
/// trigger takes the harness, the trainer's buttons go through <see cref="TrainerControls.Tick(float,bool,bool,bool,bool,bool)"/>.
/// Not covered: real head motion, real tracking, OVRInput's buttons.
/// Log lines start with [AutoRun].
/// </summary>
[DefaultExecutionOrder(-60)]
public class DeviceAutoRun : MonoBehaviour
{
    public enum Plan { Act, AfterHint, EarlyFall, RestartMidRun, Escape, Pauses }

    /// <summary>One run of the cycle: how the trainee behaves and which fall ends it.</summary>
    public struct Run
    {
        public Plan plan;
        public FallVariant fall;
        public Run(Plan plan, FallVariant fall) { this.plan = plan; this.fall = fall; }
    }

    public static readonly Run[] Cycle =
    {
        new Run(Plan.AfterHint, FallVariant.A),
        new Run(Plan.Act, FallVariant.B),
        new Run(Plan.EarlyFall, FallVariant.A),
        new Run(Plan.Act, FallVariant.C),
        new Run(Plan.RestartMidRun, FallVariant.A),
        new Run(Plan.Act, FallVariant.Void),
        new Run(Plan.Pauses, FallVariant.A),
        new Run(Plan.Escape, FallVariant.A),
    };

    const float EyeHeight = 1.65f;
    /// <summary>A run is taken as stuck after this long, seconds (a full one with every hint lasts about 200).</summary>
    const float StuckAfter = 420f;
    /// <summary>A frame longer than this missed at least one refresh at 72 Hz, seconds.</summary>
    const float MissedFrame = 1.5f / 72f;

    public int Runs = 1;
    /// <summary>Runs finished (back at Idle by themselves or by the planned restart), and runs given up as stuck.</summary>
    public int Finished { get; private set; }
    public int Stuck { get; private set; }
    /// <summary>Actions of the last run that ended other than planned.</summary>
    public int Unplanned { get; private set; }
    public bool Done { get; private set; }

    FilmDirector director;
    TrainerControls trainer;
    WalkControls walk;
    RigPlacement placement;
    ControllerHands hands;
    HarnessGrab grab;
    GuidedActions guided;
    HintDisplay hint;
    Transform eye;
    Behaviour cameraRig;
    FallVariant savedFall;

    Vector3 headLocal = new Vector3(0f, EyeHeight, 0f);
    float headYaw, headPitch;
    Vector3? lookAt;
    Vector3? rightAt;
    bool palmUp, watchUp;
    Vector2 move;
    HarnessGrab.GrabInput rightInput;

    int frames, missed;
    float worst, total;
    string worstAt = "";

#if !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartFromIntent()
    {
        using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
        using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
        {
            string runs = intent.Call<string>("getStringExtra", "autoRun");
            if (string.IsNullOrEmpty(runs)) return;
            var driver = new GameObject("DeviceAutoRun").AddComponent<DeviceAutoRun>();
            if (int.TryParse(runs, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)) driver.Runs = count;
            // `-e sky 0`: the same film without the cloud dome, to read its cost from two runs of one APK.
            var sky = GameObject.Find("SkyClouds");
            bool withSky = intent.Call<string>("getStringExtra", "sky") != "0";
            if (sky != null) sky.SetActive(withSky);
            Log($"cloud sky {(sky == null ? "missing" : withSky ? "on" : "off")}");
        }
    }
#endif

    IEnumerator Start()
    {
        director = FindFirstObjectByType<FilmDirector>();
        trainer = FindFirstObjectByType<TrainerControls>();
        walk = FindFirstObjectByType<WalkControls>();
        placement = FindFirstObjectByType<RigPlacement>();
        hands = FindFirstObjectByType<ControllerHands>();
        hint = FindFirstObjectByType<HintDisplay>();
        guided = director.Actions;
        grab = director.Harness;
        savedFall = director.Settings.fallVariant;
        eye = placement.Head;
        for (var t = eye; t != null && cameraRig == null; t = t.parent) cameraRig = t.GetComponent("OVRCameraRig") as Behaviour;
        if (cameraRig != null) cameraRig.enabled = false;
        hands.TrackedOverride = _ => (false, default);
        hands.ControllerOverride = _ => true;
        hands.GripOverride = right => right && (rightInput.indexTrigger || rightInput.handTrigger) ? 1f : 0f;
        grab.InputOverride = right => right ? rightInput : default;
        walk.MoveOverride = () => move;
        walk.TurnOverride = () => Vector2.zero;
        guided.Completed += a => Log($"action {a.cue} {a.State} at {S(director.Timeline.Time)} s after {S(a.HeldSeconds)} s of waiting");
        director.Timeline.CueFired += cue => Log($"cue {cue} at {S(director.Timeline.Time)} s, phase {director.Current}");
        Log($"start: {Runs} runs, {S(Time.realtimeSinceStartup)} s after the app's start");

        for (int i = 0; i < Runs; i++) yield return OneRun(i, Cycle[i % Cycle.Length]);
        Done = true;
        Log($"all done: finished {Finished}, stuck {Stuck}");
    }

    void OnDestroy()
    {
        if (director != null && director.Settings != null) director.Settings.fallVariant = savedFall;
    }

    void Update()
    {
        if (eye == null) return;
        eye.localPosition = headLocal;
        if (lookAt.HasValue) eye.rotation = Quaternion.LookRotation(lookAt.Value - eye.position);
        else eye.localRotation = Quaternion.Euler(headPitch, headYaw, 0f);

        Vector3 flat = HintDisplay.FlatForward(eye);
        Vector3 side = Vector3.Cross(Vector3.up, flat);
        Vector3 middle = eye.position + flat * 0.35f + Vector3.down * 0.45f;
        Quaternion grip = Quaternion.LookRotation(flat, Vector3.up);
        // The right palm faces the controller's -x; rolled a quarter turn it faces up.
        Quaternion rightGrip = palmUp ? grip * Quaternion.Euler(0f, 0f, -90f) : grip;
        Vector3 left = watchUp ? eye.position + eye.forward * 0.33f + Vector3.down * 0.05f : middle - side * 0.2f;
        if (hands.LeftAnchor != null) hands.LeftAnchor.SetPositionAndRotation(left, grip);
        if (hands.RightAnchor != null) hands.RightAnchor.SetPositionAndRotation(rightAt ?? middle + side * 0.2f, rightGrip);

        float dt = Time.unscaledDeltaTime;
        frames++;
        total += dt;
        if (dt > MissedFrame) missed++;
        if (dt > worst)
        {
            worst = dt;
            worstAt = $"{director.Current} {S(director.Timeline.Time)}";
        }
    }

    void Rest()
    {
        headLocal = new Vector3(0f, EyeHeight, 0f);
        headYaw = headPitch = 0f;
        lookAt = null;
        rightAt = null;
        palmUp = watchUp = false;
        move = Vector2.zero;
        rightInput = default;
    }

    IEnumerator OneRun(int index, Run run)
    {
        Rest();
        while (director.Current != FilmDirector.Phase.Idle || director.Paused) yield return null;
        director.Settings.fallVariant = run.fall;
        yield return new WaitForSecondsRealtime(2f);
        Unplanned = 0;
        frames = missed = 0;
        worst = total = 0f;
        float began = Time.realtimeSinceStartup;
        trainer.Tick(0f, false, false, false, true);
        Log($"run {index + 1} begins: {run.plan}, fall {run.fall}, phase {director.Current}");

        bool stuck = false, planned = false, paused = false, earlyFell = false;
        while (director.Current != FilmDirector.Phase.Idle)
        {
            if (Time.realtimeSinceStartup - began > StuckAfter)
            {
                stuck = true;
                Log($"STUCK: phase {director.Current}, clock {S(director.Timeline.Time)} s, waiting for {guided.HeldAction?.cue ?? "nothing"}, paused {director.PauseReasons}");
                director.GoIdle();
                break;
            }
            yield return null;
            earlyFell |= director.EarlyFell;   // cleared again at Idle
            if (director.Current != FilmDirector.Phase.Running) { if (move != Vector2.zero || lookAt.HasValue) Rest(); continue; }
            float t = director.Timeline.Time;

            if (run.plan == Plan.RestartMidRun && t >= director.Timeline.TimeOf("nobody") + 3f)
            {
                planned = true;
                trainer.Tick(10f, true, false, false, false);
                Log($"restart held, phase {director.Current}");
                continue;
            }
            if (run.plan == Plan.EarlyFall && t >= director.Timeline.TimeOf("nobody") + 3f)
            {
                // A real step off the plank's side: the head moves in the room, the stick does not.
                headLocal = new Vector3(0.75f, EyeHeight, 0f);
                headPitch = 40f;
                continue;
            }
            if (run.plan == Plan.Pauses && !paused && t >= director.Timeline.TimeOf("nobody") + 5f)
            {
                paused = true;
                director.FocusLost();
                director.HeadsetRemoved();
                yield return new WaitForSecondsRealtime(4f);
                director.FocusAcquired();
                yield return new WaitForSecondsRealtime(1f);
                director.HeadsetPutOn();
                Log($"paused twice over and released, reasons left {director.PauseReasons}");
                continue;
            }

            var held = guided.HeldAction;
            if (held != null)
            {
                if (run.plan == Plan.AfterHint)
                {
                    if (!hint.Shown) continue;
                    Log($"hint {hint.ShownCue} shown {S(director.Timeline.HeldFor)} s into the wait");
                    yield return new WaitForSeconds(2f);
                }
                else yield return new WaitForSeconds(1f);
                if (run.plan == Plan.Escape)
                {
                    // Held long enough, then let go: the escape is armed again only by letting go.
                    trainer.Tick(10f, false, false, false, false, true);
                    trainer.Tick(0f, false, false, false, false, false);
                }
                else yield return Do(held);
                if (held.State == ActionState.Open)
                {
                    Unplanned++;
                    Log($"NOT DONE by the staged trainee: {held.cue}; the trainer ends the wait");
                    director.TrainerEscape();
                }
                Vector2 keep = move;
                Rest();
                move = keep;
                continue;
            }

            // The last stretch is walked while the voice talks: up to the forward limit, looking down now and then.
            if (t >= director.Timeline.TimeOf("one_more") - 1.5f) move = new Vector2(0f, 1f);
            else if (t >= director.Timeline.TimeOf("nobody")) headPitch = Mathf.PingPong(t * 12f, 60f);
        }
        if (stuck) Stuck++;
        else Finished++;
        float mean = frames > 0 ? total / frames : 0f;
        Log($"run {index + 1} ends: {run.plan}, fall {run.fall}, {S(Time.realtimeSinceStartup - began)} s, planned restart {planned}, " +
            $"early fell {earlyFell}, not done {Unplanned}, frames {frames}, mean {S(mean * 1000f)} ms, over {S(MissedFrame * 1000f)} ms: {missed}, " +
            $"worst {S(worst * 1000f)} ms at {worstAt}");
    }

    /// <summary>What the trainee does for one waiting action; gives up after 8 s.</summary>
    IEnumerator Do(GuidedAction a)
    {
        if (a.cue == "harness") { yield return TakeHarness(a); yield break; }
        float until = Time.time + 8f;
        int leg = 0;
        while (a.State == ActionState.Open && Time.time < until)
        {
            switch (a.cue)
            {
                case "palm": palmUp = true; headPitch = 35f; break;
                case "factory": lookAt = guided.FactoryTarget.position; break;
                case "must_cross": lookAt = guided.FarSideTarget.position; break;
                case "plank": lookAt = guided.PlankTarget.position; break;
                case "watch": watchUp = true; headPitch = 15f; break;
                case "alone":
                    headYaw = Mathf.MoveTowards(headYaw, leg == 0 ? 55f : -55f, 90f * Time.deltaTime);
                    if (headYaw >= 55f) leg = 1;
                    break;
                case "step_on":
                    headPitch = 30f;
                    move = new Vector2(0f, 1f);
                    break;
            }
            yield return null;
        }
        if (a.cue == "step_on") move = Vector2.zero;
    }

    IEnumerator TakeHarness(GuidedAction a)
    {
        // The hand goes to the harness on the pallets (the probe's reach: no walking to it).
        lookAt = grab.Centre;
        rightAt = grab.Centre;
        yield return null;
        yield return null;
        for (int i = 0; i < 3; i++)
        {
            if (hands.TryGetFrame(true, out HandFrame reach)) rightAt = rightAt.Value + (grab.Centre - reach.PalmCentre);
            yield return null;
            yield return null;
        }
        rightInput = new HarnessGrab.GrabInput(false, true);
        yield return null;
        yield return null;
        Log($"harness taken: {grab.Held}");
        lookAt = null;
        headPitch = 15f;
        yield return null;
        float until = Time.time + 6f;
        while (a.State == ActionState.Open && Time.time < until)
        {
            Vector3 want = eye.position + eye.forward * 0.55f;
            rightAt = Vector3.MoveTowards(rightAt.Value, rightAt.Value + (want - grab.Centre), 1.5f * Time.deltaTime);
            yield return null;
        }
        yield return new WaitForSeconds(2f);
        // Let go in front of the body: it falls onto the slab.
        rightInput = default;
        yield return new WaitForSeconds(0.5f);
        Log($"harness after letting go: {grab.Current}");
    }

    static string S(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static void Log(string line) => Debug.Log("[AutoRun] " + line);
}
#endif
