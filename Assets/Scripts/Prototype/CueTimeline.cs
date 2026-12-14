using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The film's clock (DESIGN 11): plays the narration and fires the cues of a <see cref="CueTable"/> in order.
/// It never skips. Delayed actions (a glide 1.5 s after `step_on`, the truck 3 s after `nobody`) run on the same
/// clock, so they keep their place relative to the cues and pause with them.
///
/// Time follows the narration's play position while it plays, so cues stay on the words; without audio (tests, or past
/// the end of the clip) it runs on scaled game time. It only ever moves forward.
///
/// The voice leads (fix 2026-12-23, headset report "the hint came first, then the line"): while the narration should be
/// playing but is not (a streamed clip starting, or not resuming after a pause or a hold), the clock waits for it instead
/// of running on game time, so no cue, hold or hint gets ahead of the words. Only after <see cref="NarrationStallGrace"/>
/// seconds (real time) of a narration that will not play does it fall back to game time, with a warning. A hold no
/// longer seeks the narration: the voice pauses where it reached the gate (a frame past it, in the silence), and
/// <see cref="HeldFor"/> counts only once the voice is there, so the hint (6 s of HeldFor) never shows before its line
/// has been heard.
///
/// Gates (docs/INTERACTION_PLAN.md: the voice waits): the clock never passes a gate whose test says closed. It stops
/// at the gate's time and pauses the narration there while the world goes on, and goes on from the same place when
/// the test says open. Without gates it never waits. A hold is not a pause: <see cref="Pause"/> stops the hold's
/// timer too, and <see cref="Resume"/> leaves the narration stopped while a gate is still closed.
///
/// The early fall (build contract slice 3, W4) is the one exception to "never skips": <see cref="Freeze"/> stands the
/// clock still in the black, and <see cref="JumpTo"/> then moves it forward to a later cue, skipping every cue and delayed
/// action in between, and puts the narration on that cue's sample.
/// </summary>
public class CueTimeline : MonoBehaviour
{
    [SerializeField] CueTable table;
    [SerializeField] AudioSource narration;

    struct Scheduled
    {
        public float time;
        public int order;
        public Action action;
    }

    class Gate
    {
        public float time;
        public Func<bool> isOpen;
    }

    readonly List<Scheduled> scheduled = new List<Scheduled>();
    // In time order; while holding, the first one is the gate the clock stands at.
    readonly List<Gate> gates = new List<Gate>();
    int nextCue;
    int scheduleOrder;

    public CueTable Table { get => table; set => table = value; }
    public AudioSource Narration { get => narration; set => narration = value; }

    /// <summary>Seconds since the run started, on the narration's clock.</summary>
    public float Time { get; private set; }
    public bool Running { get; private set; }
    public bool Paused { get; private set; }

    /// <summary>Stopped at a closed gate: the narration is paused, the world goes on.</summary>
    public bool Holding { get; private set; }
    /// <summary>
    /// Stood still by <see cref="Freeze"/> (the early fall's black, W4): nothing fires, the narration stays paused, until
    /// <see cref="JumpTo"/>, <see cref="Play"/> or <see cref="Stop"/>. Not a hold and not a pause.
    /// </summary>
    public bool Frozen { get; private set; }
    /// <summary>
    /// Seconds the voice has waited in the current hold, 0 when not holding. It counts from the moment the narration has
    /// reached the hold point (at once in a normal run: the clock follows the narration there).
    /// </summary>
    public float HeldFor => (float)heldFor;
    /// <summary>
    /// The narration's own play position, seconds (its timeSamples); <see cref="Time"/> when there is no narration to
    /// follow (none, no clip, or past its end).
    /// </summary>
    public float NarrationTime => FollowsNarration ? narration.timeSamples / (float)narration.clip.frequency : Time;
    /// <summary>
    /// Holding, and the voice has reached the hold point and stopped there (or there is no narration to wait for): the
    /// voice is waiting for the trainee. False while a lagging narration is still saying the end of the line.
    /// </summary>
    public bool VoiceAtHold => Holding && (voiceParked || holdWithoutVoice);
    /// <summary>
    /// Real seconds the clock waits for a narration that should be playing and is not before it runs on game time again
    /// (a narration that cannot play must not stop the film for good).
    /// </summary>
    public float NarrationStallGrace { get; set; } = 2f;
    /// <summary>
    /// A narration this close to its clip's end that stops playing has ended: the clock goes on on game time (the end
    /// of the clip is reached between frames, and the last frame's position lags the end by the audio buffer).
    /// </summary>
    const float ClipEndSlack = 0.5f;
    /// <summary>The voice pauses at a hold once its position is within this of the gate (float rounding of samples).</summary>
    const float ParkTolerance = 0.005f;

    // The narration is paused at the gate of the current hold (or there is none to pause).
    bool voiceParked;
    // The narration is behind the gate and has not played for the grace: the hold counts without it until it plays again.
    bool holdWithoutVoice;
    // Real time since the narration should have been playing and was not; NaN while it plays.
    double stallSince = double.NaN;
    bool stallWarned;

    /// <summary>
    /// A narration with a clip whose end has not come: the clock follows it. Stopped within <see cref="ClipEndSlack"/>
    /// of its end, it has ended.
    /// </summary>
    bool FollowsNarration => narration != null && narration.clip != null && narration.clip.frequency > 0 &&
                             Time < narration.clip.length &&
                             (narration.isPlaying || Time < narration.clip.length - ClipEndSlack);
    /// <summary>Seconds held since <see cref="Play"/>.</summary>
    public float TotalHeld => (float)totalHeld;
    // Summed in double: a run adds a few thousand frame times, and in float the total drifted by over a millisecond.
    double heldFor, totalHeld;

    /// <summary>Fired once per cue, in table order, with the cue's name.</summary>
    public event Action<string> CueFired;

    /// <summary>Starts from 0 and fires the cues that sit at 0 at once.</summary>
    public void Play()
    {
        Time = 0f;
        nextCue = 0;
        scheduled.Clear();
        ClearGates();
        Frozen = false;
        Running = true;
        Paused = false;
        stallSince = double.NaN;
        stallWarned = false;
        if (narration != null && narration.clip != null)
        {
            narration.time = 0f;
            narration.Play();
        }
        AdvanceTo(0f);
    }

    /// <summary>Ends the run; pending delayed actions and the gates are dropped.</summary>
    public void Stop()
    {
        Running = false;
        Paused = false;
        Frozen = false;
        scheduled.Clear();
        ClearGates();
        if (narration != null) narration.Stop();
    }

    public void Pause()
    {
        if (!Running || Paused) return;
        Paused = true;
        if (narration != null) narration.Pause();
    }

    public void Resume()
    {
        if (!Running || !Paused) return;
        Paused = false;
        // The pause is not a stall of the narration.
        stallSince = double.NaN;
        // Waiting at a closed gate with the voice there, or frozen: the narration stays stopped until the hold ends or the
        // jump. A voice still on its way to the gate goes on to it.
        if ((Holding && voiceParked) || Frozen) return;
        if (narration != null && narration.clip != null && Time < narration.clip.length) narration.UnPause();
    }

    /// <summary>
    /// The clock stops at the given time for as long as isOpen says false: asked when the clock gets there, then once
    /// every <see cref="Tick"/>. Everything due up to that time fires first. A gate that is open when the clock reaches
    /// it costs nothing. <see cref="Play"/> and <see cref="Stop"/> drop all gates.
    /// </summary>
    public void AddGate(float time, Func<bool> isOpen)
    {
        // Never ahead of the gate the clock is standing at.
        int first = Holding ? 1 : 0;
        int i = gates.Count;
        while (i > first && gates[i - 1].time > time) i--;
        gates.Insert(i, new Gate { time = time, isOpen = isOpen });
    }

    void ClearGates()
    {
        gates.Clear();
        Holding = false;
        voiceParked = holdWithoutVoice = false;
        heldFor = 0.0;
        totalHeld = 0.0;
    }

    void BeginHold()
    {
        Holding = true;
        heldFor = 0.0;
        voiceParked = holdWithoutVoice = false;
        VoiceWaits();
        LogVoice("hold begins");
    }

    /// <summary>
    /// At a hold, every tick: true while the voice is waiting there, which is when the hold counts (<see cref="HeldFor"/>).
    /// The voice stops once it has reached the gate: paused where it is, a frame past the gate in the silence after the
    /// line, with no seek (a seek on the streamed clip is one more thing that can land late on a device; until 2026-12-23
    /// the hold seeked back to the gate's sample). A narration still behind the gate plays on to it; one that does not
    /// play is nudged, and after <see cref="NarrationStallGrace"/> the hold counts without it (a dead narration must not
    /// keep the hint away for good). If it plays again before reaching the gate, that count starts over.
    /// </summary>
    bool VoiceWaits()
    {
        if (voiceParked) return true;
        if (!FollowsNarration)
        {
            voiceParked = true;
            return true;
        }
        if (narration.timeSamples / (float)narration.clip.frequency >= Time - ParkTolerance)
        {
            narration.Pause();
            voiceParked = true;
            holdWithoutVoice = false;
            stallSince = double.NaN;
            return true;
        }
        if (narration.isPlaying)
        {
            stallSince = double.NaN;
            if (holdWithoutVoice)
            {
                holdWithoutVoice = false;
                heldFor = 0.0;
            }
            return false;
        }
        holdWithoutVoice = Stalled();
        return holdWithoutVoice;
    }

    /// <summary>
    /// The narration should be playing and is not: nudged (UnPause, every tick), and true once that has lasted
    /// <see cref="NarrationStallGrace"/> real seconds (warned once per run).
    /// </summary>
    bool Stalled()
    {
        double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
        if (double.IsNaN(stallSince)) stallSince = now;
        narration.UnPause();
        if (now - stallSince < NarrationStallGrace) return false;
        if (!stallWarned)
        {
            stallWarned = true;
            Debug.LogWarning($"[CueTimeline] The narration has not played for {now - stallSince:0.0} s at clock {Time:0.000} s " +
                             $"(voice at {narration.timeSamples / (float)narration.clip.frequency:0.000} s): going on without it.", this);
        }
        return true;
    }

    /// <summary>One line per hold for the headset log: the clock against the narration's own position.</summary>
    void LogVoice(string what)
    {
        if (narration == null || narration.clip == null || narration.clip.frequency <= 0) return;
        Debug.Log($"[CueTimeline] {what} at clock {Time:0.000} s: voice at {narration.timeSamples / (float)narration.clip.frequency:0.000} s, " +
                  $"playing {narration.isPlaying}, parked {voiceParked}, held {heldFor:0.00} s");
    }

    /// <summary>Pauses the narration and puts its play position on the sample of the given time (it stays paused).</summary>
    void ParkNarration(float time)
    {
        narration.Pause();
        narration.timeSamples = Mathf.Clamp(Mathf.RoundToInt(time * narration.clip.frequency), 0, narration.clip.samples - 1);
    }

    /// <summary>
    /// The early fall's black (W4): drops every delayed action and every gate (a hold ends without opening anything) and
    /// stands the clock where it is, the narration paused on this sample, until <see cref="JumpTo"/> (or Play, Stop).
    /// Pause and Resume keep working on top of it; Resume leaves the narration stopped while frozen.
    /// </summary>
    public void Freeze()
    {
        if (!Running) return;
        scheduled.Clear();
        gates.Clear();
        Holding = false;
        voiceParked = holdWithoutVoice = false;
        heldFor = 0.0;
        Frozen = true;
        if (narration != null && narration.clip != null && narration.isPlaying) ParkNarration(Time);
    }

    /// <summary>
    /// Forward to a later cue (W4: the early fall goes on at `black`): drops every delayed action and gate, skips the cues
    /// before it without firing them (by table position, so a cue at the same time but earlier in the table, `cut` before
    /// `black`, is skipped too), puts the clock and the narration on that cue's time and sample, ends a freeze, and fires
    /// the cue now. The narration is paused, moved to the sample and unpaused (not while paused). False, and
    /// nothing changes, when the clock is not running or the cue is not ahead in the table.
    /// </summary>
    public bool JumpTo(string cue)
    {
        if (!Running || table == null) return false;
        int index = -1;
        for (int i = nextCue; i < table.cues.Count; i++)
        {
            if (table.cues[i].name == cue) { index = i; break; }
        }
        if (index < 0) return false;
        float time = Mathf.Max(Time, table.cues[index].time);
        scheduled.Clear();
        gates.Clear();
        Holding = false;
        voiceParked = holdWithoutVoice = false;
        heldFor = 0.0;
        Frozen = false;
        stallSince = double.NaN;
        nextCue = index;
        Time = time;
        if (narration != null && narration.clip != null)
        {
            ParkNarration(time);
            if (!Paused && time < narration.clip.length) narration.UnPause();
        }
        AdvanceTo(time);
        return true;
    }

    void EndHold()
    {
        LogVoice("hold ends");
        Holding = false;
        voiceParked = holdWithoutVoice = false;
        heldFor = 0.0;
        stallSince = double.NaN;
        // While paused (headset off) the narration stays stopped; Resume starts it.
        if (!Paused && narration != null && narration.clip != null && Time < narration.clip.length) narration.UnPause();
    }

    /// <summary>Runs the action when the clock reaches now + delay.</summary>
    public void Schedule(float delay, Action action) => At(Time + Mathf.Max(0f, delay), action);

    /// <summary>Runs the action when the clock reaches the given time (at once, on the next advance, if already past).</summary>
    public void At(float time, Action action)
    {
        var item = new Scheduled { time = time, order = scheduleOrder++, action = action };
        int i = scheduled.Count;
        while (i > 0 && (scheduled[i - 1].time > time)) i--;
        scheduled.Insert(i, item);
    }

    /// <summary>Time of a cue in the current table, or NaN.</summary>
    public float TimeOf(string cue) => table != null ? table.TimeOf(cue) : float.NaN;

    void Update() => Tick(UnityEngine.Time.deltaTime);

    /// <summary>
    /// One frame of the clock. At a closed gate the clock stands still and the hold's timers grow by dt; when the gate
    /// opens the clock goes on from the gate's time in the same frame. Public so that tests can step it without frames.
    /// </summary>
    public void Tick(float dt)
    {
        if (!Running || Paused || Frozen) return;
        if (Holding)
        {
            var gate = gates.Count > 0 ? gates[0] : null;
            bool open = gate == null || gate.isOpen == null || gate.isOpen();
            if (!Running) return;   // the gate's own test may have ended the run
            if (!open)
            {
                // The wait counts from the moment the voice has reached the end of its line.
                if (VoiceWaits())
                {
                    heldFor += dt;
                    totalHeld += dt;
                }
                return;
            }
            gates.Remove(gate);
            EndHold();
        }
        float t = Time + dt;
        if (FollowsNarration)
        {
            if (narration.isPlaying)
            {
                // Follow the audio, but never backwards (the play position can stall for a frame).
                stallSince = double.NaN;
                t = Mathf.Max(Time, narration.timeSamples / (float)narration.clip.frequency);
            }
            // It should be playing and is not (starting, or not resuming): wait for the voice rather than run ahead
            // of it on game time, up to the grace.
            else if (!Stalled()) t = Time;
        }
        AdvanceTo(t);
    }

    /// <summary>
    /// Moves the clock to t and fires everything due up to t: cues and delayed actions interleaved by time, cues first
    /// when they share a time. It stops at the first closed gate on the way (see <see cref="AddGate"/>). Public so that
    /// tests can drive the clock without audio or frames.
    /// </summary>
    public void AdvanceTo(float t)
    {
        if (!Running || Frozen) return;
        if (t < Time) t = Time;
        while (Running)
        {
            float cueTime = table != null && nextCue < table.cues.Count ? table.cues[nextCue].time : float.PositiveInfinity;
            float actionTime = scheduled.Count > 0 ? scheduled[0].time : float.PositiveInfinity;
            // A gate comes after everything due at its own time, so all of that has fired when the clock stops there.
            if (gates.Count > 0 && gates[0].time <= t && gates[0].time < Mathf.Min(cueTime, actionTime))
            {
                var gate = gates[0];
                Time = Mathf.Max(Time, gate.time);
                if (gate.isOpen == null || gate.isOpen())
                {
                    gates.Remove(gate);
                    if (Holding) EndHold();
                    continue;
                }
                if (Running && !Holding) BeginHold();
                return;
            }
            if (cueTime > t && actionTime > t) break;
            if (cueTime <= actionTime)
            {
                var cue = table.cues[nextCue++];
                Time = Mathf.Max(Time, cue.time);
                CueFired?.Invoke(cue.name);
            }
            else
            {
                var item = scheduled[0];
                scheduled.RemoveAt(0);
                Time = Mathf.Max(Time, item.time);
                item.action?.Invoke();
            }
        }
        if (Running) Time = t;
    }
}
