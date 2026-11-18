using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sound hooks for the film (DESIGN 7, 13, 14). Nothing here makes a sound: each method raises <see cref="Played"/> at
/// the moment the sound belongs, and <see cref="FilmAudio"/> listens and plays it (and places it in space). The timing
/// lives here and in <see cref="FilmDirector"/>; FilmAudio only decides how each sound is played.
///
/// The heartbeat (DESIGN 14, `[test]`) is a clock, not a sound: it raises a beat at each beat time, speeding up with the
/// sway and falling silent one beat before `kick`, so the fall comes out of a beat of silence. In the bedroom a slow,
/// calm heartbeat comes back.
/// </summary>
public class SoundCues : MonoBehaviour
{
    public enum Sound
    {
        /// <summary>Thunder; value: 1 distant (intro, inside the fog), 0 near (`plank`).</summary>
        Thunder,
        /// <summary>The gust heard very close behind the head, at the nape (`dirty`, binaural).</summary>
        GustAtNape,
        /// <summary>Rain and wind dip for 1-2 s with the sigh "Ya, işte böyle" (71.4 s).</summary>
        RainDip,
        /// <summary>Rubber-on-wet-wood squeak at the foot slip (`slippery`).</summary>
        BootSqueak,
        /// <summary>One heartbeat on the plank; value: beats per minute (kept under the music bed).</summary>
        Heartbeat,
        /// <summary>One slow, calm heartbeat in the bedroom; value: beats per minute.</summary>
        CalmHeartbeat,
        /// <summary>Rain on the bedroom window starts (`wake`; the same rain, now harmless).</summary>
        RainOnWindow,
        /// <summary>The partner's slippers walking away, then the hallway light through the door left ajar.</summary>
        SlippersAway,
        /// <summary>Everything stops (cut to black, Idle).</summary>
        StopAll,
        /// <summary>Grit rolls off the slab edge beside the plank (13.3), and lands in the street below.</summary>
        Grit,
        /// <summary>
        /// The plank creaks in answer to the trainee (guided actions: a look at the plank, the foot landing on it);
        /// value: volume 0-1.
        /// </summary>
        PlankCreak,
        /// <summary>
        /// The foot lands on the plank and the void opens: wind up, the street no longer muffled. On the `step_on` cue
        /// in the fixed film; when the voice waits, when the step is done or assisted.
        /// </summary>
        PlankLanding,
    }

    /// <summary>A sound's moment: which sound, a value (see each sound), and the film time.</summary>
    public event Action<Sound, float, float> Played;

    readonly Dictionary<Sound, int> counts = new Dictionary<Sound, int>();
    readonly List<float> beatTimes = new List<float>();

    Func<float, float> heartRate;
    float nextBeat = float.NaN;
    float silentFrom = float.PositiveInfinity;
    Sound beatSound;

    /// <summary>How often a sound fired since the last <see cref="ResetCues"/>; for checks.</summary>
    public int Count(Sound sound) => counts.TryGetValue(sound, out int n) ? n : 0;
    /// <summary>Film times of the plank heartbeats since the last reset; for checks.</summary>
    public IReadOnlyList<float> BeatTimes => beatTimes;
    public bool HeartbeatRunning => !float.IsNaN(nextBeat);

    public void ResetCues()
    {
        counts.Clear();
        beatTimes.Clear();
        StopHeartbeat();
    }

    public void Thunder(float time, bool distant) => Fire(Sound.Thunder, distant ? 1f : 0f, time);
    public void GustAtNape(float time) => Fire(Sound.GustAtNape, 0f, time);
    public void RainDip(float time) => Fire(Sound.RainDip, 0f, time);
    public void BootSqueak(float time) => Fire(Sound.BootSqueak, 0f, time);
    public void RainOnWindow(float time) => Fire(Sound.RainOnWindow, 0f, time);
    public void SlippersAway(float time) => Fire(Sound.SlippersAway, 0f, time);
    public void Grit(float time) => Fire(Sound.Grit, 0f, time);
    public void PlankCreak(float time, float volume) => Fire(Sound.PlankCreak, volume, time);
    public void PlankLanding(float time) => Fire(Sound.PlankLanding, 0f, time);

    public void StopAll(float time)
    {
        StopHeartbeat();
        Fire(Sound.StopAll, 0f, time);
    }

    /// <summary>
    /// Starts the plank heartbeat at <paramref name="start"/>. The rate comes from <paramref name="rate"/> (film time to
    /// beats per minute). A beat is only heard if the next one would still come before <paramref name="kick"/>: the
    /// last beat before the kick stays silent (DESIGN 14).
    /// </summary>
    public void StartPlankHeartbeat(float start, Func<float, float> rate, float kick)
    {
        heartRate = rate;
        nextBeat = start;
        silentFrom = kick;
        beatSound = Sound.Heartbeat;
    }

    /// <summary>The calm bedroom heartbeat at a steady rate until stopped.</summary>
    public void StartCalmHeartbeat(float start, float bpm)
    {
        heartRate = _ => bpm;
        nextBeat = start;
        silentFrom = float.PositiveInfinity;
        beatSound = Sound.CalmHeartbeat;
    }

    public void StopHeartbeat()
    {
        nextBeat = float.NaN;
        heartRate = null;
    }

    /// <summary>Advances the heartbeat clock to the film time, raising every beat that is due.</summary>
    public void Tick(float time)
    {
        int guard = 0;
        while (!float.IsNaN(nextBeat) && nextBeat <= time && guard++ < 64)
        {
            float bpm = Mathf.Max(20f, heartRate(nextBeat));
            float interval = 60f / bpm;
            float beat = nextBeat;
            if (beat + interval > silentFrom)
            {
                // The beat that would come next is at or after the kick: silence from here (DESIGN 14).
                StopHeartbeat();
                return;
            }
            if (beatSound == Sound.Heartbeat) beatTimes.Add(beat);
            Fire(beatSound, bpm, beat);
            nextBeat = beat + interval;
        }
    }

    /// <summary>
    /// Plank heart rate at film time t (DESIGN 14): steady from `step_on` to `sway`, then speeding up with the sway to
    /// its peak at `jolt`, held after.
    /// </summary>
    public static float PlankHeartRate(PrototypeSettings s, float t, float sway, float jolt)
    {
        if (t <= sway || jolt <= sway) return s.heartRatePlank;
        float u = Mathf.Clamp01((t - sway) / (jolt - sway));
        return Mathf.Lerp(s.heartRatePlank, s.heartRateJolt, u);
    }

    void Fire(Sound sound, float value, float time)
    {
        counts[sound] = Count(sound) + 1;
        Played?.Invoke(sound, value, time);
    }
}
