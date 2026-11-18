// Offline mixdown of the whole film (package 5): plays the real Site scene in film mode with the default settings,
// the listener at the trainee's head on a scripted look path, and captures Unity's mixed output with AudioRenderer
// into Logs/audio/film_mix.wav (48 kHz stereo, 32-bit float) plus Logs/audio/film_mix_cues.txt.
// Runs only when Unity is started with -audioMix (Tools/pipeline.sh mix); in the normal test run it is ignored.
// -mixStem voice (only the narration and the placed voices) or -mixStem bed (everything else) renders one stem into
// film_mix_voice.wav / film_mix_bed.wav instead, so the voice-over-bed margin can be measured (package 8).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class AudioMixdown
{
    const int SampleRate = 48000;
    const float FrameRate = 72f;           // fixed capture frame rate (Quest 2 refresh)
    const float MaxSeconds = 160f;         // safety stop

    /// <summary>
    /// The scripted look (no random motion): film time, pitch (degrees down) and yaw (degrees right of the rig's
    /// forward). Taken from the scene beats in docs/narration.md; smooth steps between the keys.
    /// </summary>
    static readonly Vector3[] Look =
    {
        new Vector3(0f, 5f, 0f), new Vector3(9f, 5f, 0f),
        new Vector3(10f, 40f, 20f), new Vector3(13.4f, 40f, 20f),        // palm: the right hand
        new Vector3(14.5f, -8f, 0f), new Vector3(18.6f, -5f, 0f),        // up at the factory
        new Vector3(19.6f, 45f, -25f), new Vector3(21.5f, 45f, -25f),    // the watch on the left wrist
        new Vector3(22.8f, 0f, -70f), new Vector3(24.8f, 0f, 60f),       // looking around
        new Vector3(27f, 5f, 0f), new Vector3(30.1f, 5f, 0f),
        new Vector3(31f, 45f, 35f), new Vector3(33.5f, 45f, 35f),        // the harness
        new Vector3(34.5f, 5f, 0f), new Vector3(45.5f, 5f, 0f),
        new Vector3(46.5f, 35f, 0f), new Vector3(51f, 40f, 0f),          // the plank, stepping on
        new Vector3(53f, 20f, 0f), new Vector3(62f, 10f, 0f),
        new Vector3(63.5f, 60f, 10f), new Vector3(66f, 60f, 10f),        // down to the street
        new Vector3(67.5f, 15f, 0f), new Vector3(71.5f, 15f, 0f),
        new Vector3(72.5f, 55f, -15f), new Vector3(74.5f, 55f, -15f),
        new Vector3(75.5f, 20f, 0f), new Vector3(76.3f, 20f, 0f),
        new Vector3(77f, 55f, 0f), new Vector3(79f, 55f, 0f),            // the slip: the feet
        new Vector3(80f, 10f, 0f), new Vector3(97f, 10f, 0f),            // the voices
        new Vector3(98f, 40f, 0f), new Vector3(103.5f, 40f, 0f),         // the forced step
        new Vector3(104.5f, 55f, 0f), new Vector3(110f, 55f, 0f),        // sway, jolt, fall
        new Vector3(113.6f, 10f, 0f), new Vector3(117.7f, 10f, 0f),      // bedroom
        new Vector3(119f, 5f, 40f), new Vector3(121f, 10f, 0f),          // towards the window
        new Vector3(122.6f, 55f, 0f), new Vector3(125.5f, 55f, 0f),      // checking the body
        new Vector3(126.5f, 10f, 0f),
    };

    public static Quaternion LookAt(float t)
    {
        if (t <= Look[0].x) return Quaternion.Euler(Look[0].y, Look[0].z, 0f);
        for (int i = 1; i < Look.Length; i++)
        {
            if (t > Look[i].x) continue;
            var a = Look[i - 1];
            var b = Look[i];
            float u = Mathf.SmoothStep(0f, 1f, (t - a.x) / Mathf.Max(1e-3f, b.x - a.x));
            return Quaternion.Euler(Mathf.Lerp(a.y, b.y, u), Mathf.Lerp(a.z, b.z, u), 0f);
        }
        var last = Look[Look.Length - 1];
        return Quaternion.Euler(last.y, last.z, 0f);
    }

    /// <summary>Holds the head at standing eye height on the scripted look, after everything else has moved.</summary>
    [DefaultExecutionOrder(30000)]
    class HeadDriver : MonoBehaviour
    {
        public CueTimeline timeline;
        void LateUpdate()
        {
            transform.localPosition = new Vector3(0f, 1.65f, 0f);
            transform.localRotation = LookAt(timeline != null && timeline.Running ? timeline.Time : 0f);
        }
    }

    /// <summary>
    /// Calls AudioRenderer.Render once per frame (also on frames with no samples) and keeps the samples. Frames are
    /// paced to real time: the voice track and the long beds stream from disk, and when the frames ran faster than
    /// the stream could decode, the streamed sources stalled and fell seconds behind the capture.
    /// </summary>
    [DefaultExecutionOrder(30001)]
    class Capture : MonoBehaviour
    {
        public int channels;
        public readonly List<float> samples = new List<float>(SampleRate * 2 * 140);
        public bool failed;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        void LateUpdate()
        {
            double ahead = samples.Count / (double)channels / SampleRate - clock.Elapsed.TotalSeconds;
            if (ahead > 0.002) System.Threading.Thread.Sleep((int)(ahead * 1000.0));
            int frames = AudioRenderer.GetSampleCountForCaptureFrame();
            using (var buffer = new NativeArray<float>(frames * channels, Allocator.Temp))
            {
                if (!AudioRenderer.Render(buffer)) { failed = true; return; }
                for (int i = 0; i < buffer.Length; i++) samples.Add(buffer[i]);
            }
        }
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator FilmMix_RendersToWav()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-audioMix") < 0)
        {
            Assert.Ignore("Audio mixdown runs only with -audioMix (Tools/pipeline.sh mix).");
            yield break;
        }
        var config = AudioSettings.GetConfiguration();
        config.sampleRate = SampleRate;
        config.speakerMode = AudioSpeakerMode.Stereo;
        Assert.IsTrue(AudioSettings.Reset(config), "audio reset to 48 kHz stereo");
        Assert.AreEqual(SampleRate, AudioSettings.outputSampleRate, "output sample rate");

        Time.captureDeltaTime = 1f / FrameRate;
        Time.timeScale = 1f;
        SceneManager.LoadScene("Site");
        yield return null;
        yield return null;

        var director = UnityEngine.Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the Site scene");
        var timeline = director.Timeline;
        var head = GameObject.Find("CenterEyeAnchor").transform;
        Assert.IsNotNull(head.GetComponentInChildren<AudioListener>(true) ?? head.GetComponent<AudioListener>(), "listener on the eye");
        // No headset: tracking must not move the head, and the proximity sensor must not hold the start.
        foreach (var behaviour in head.root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != null && behaviour.GetType().Name == "OVRCameraRig") behaviour.enabled = false;
        director.UserPresent = () => true;
        // The mix is of the recording as it is: nobody acts in this run, and the voice must not wait for them.
        director.Settings.interaction = InteractionModel.FixedFilm;
        // Nothing is looked at: skip drawing the frames, so the run is quicker.
        foreach (var camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) camera.enabled = false;
        head.gameObject.AddComponent<HeadDriver>().timeline = timeline;

        string stem = Arg("-mixStem");
        var narrationSource = timeline.Narration;
        var filmAudioForStem = UnityEngine.Object.FindFirstObjectByType<FilmAudio>();
        bool IsVoice(AudioSource s) => s == narrationSource
            || (filmAudioForStem != null && s.transform.parent == filmAudioForStem.transform && s.name.StartsWith("Voice", StringComparison.Ordinal));
        void MuteStem()
        {
            if (stem == null) return;
            foreach (var s in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                s.mute = stem == "voice" ? !IsVoice(s) : IsVoice(s);
        }
        MuteStem();

        var lines = new List<string>();
        var capture = new GameObject("AudioMixCapture").AddComponent<Capture>();
        capture.channels = 2;
        float CaptureTime() => capture.samples.Count / 2f / SampleRate;
        string Stamp(float t) => t.ToString("0.000", CultureInfo.InvariantCulture);
        timeline.CueFired += cue => lines.Add($"{Stamp(timeline.Time)}\tcue\t{cue}\t(capture {Stamp(CaptureTime())})");
        var filmAudio = UnityEngine.Object.FindFirstObjectByType<FilmAudio>();
        if (filmAudio != null)
            filmAudio.OneShotStarted += (clip, at) => lines.Add($"{Stamp(at)}	sfx	{(clip != null ? clip.name : "?")}	(capture {Stamp(CaptureTime())})");

#if UNITY_EDITOR
        // The editor's "Mute Audio" (a saved editor preference) also silences the capture: off for the run, then back.
        bool editorMute = UnityEditor.EditorUtility.audioMasterMute;
        Debug.Log($"[AudioMix] editor mute was {editorMute}, listener volume {AudioListener.volume}, paused {AudioListener.pause}");
        UnityEditor.EditorUtility.audioMasterMute = false;
#endif
        AudioListener.volume = 1f;
        AudioRenderer.Start();
        yield return null;
        director.StartRun();
        float runStart = -1f;
        bool ran = false;
        int pausedFrames = 0;
        while (CaptureTime() < MaxSeconds)
        {
            yield return null;
            if (capture.failed) break;
            if (director.Paused) { pausedFrames++; director.ClearInterruptions(0f); }
            if (Time.frameCount % 36 == 0) MuteStem();
            if (Time.frameCount % 720 == 0)
            {
                float peak = 0f;
                for (int i = Mathf.Max(0, capture.samples.Count - 2 * SampleRate); i < capture.samples.Count; i++) peak = Mathf.Max(peak, Mathf.Abs(capture.samples[i]));
                var narration = timeline.Narration;
                Debug.Log($"[AudioMix] t {timeline.Time:0.0} peak(last s) {peak:G3} listener {AudioListener.volume} paused {AudioListener.pause} narration {(narration != null ? narration.isPlaying + " vol " + narration.volume + " mute " + narration.mute : "none")}");
            }
            if (director.Current != FilmDirector.Phase.Idle) { ran = true; if (runStart < 0f) runStart = CaptureTime(); }
            else if (ran) break;   // back to Idle after `end`
        }
        // One more second of tail.
        float tailEnd = CaptureTime() + 1f;
        while (CaptureTime() < tailEnd && !capture.failed) yield return null;
        UnityEngine.Object.Destroy(capture);
        AudioRenderer.Stop();
#if UNITY_EDITOR
        UnityEditor.EditorUtility.audioMasterMute = editorMute;
#endif

        Assert.IsFalse(capture.failed, "AudioRenderer.Render failed (not in recording mode)");
        string folder = Path.Combine(Application.dataPath, "..", "Logs", "audio");
        Directory.CreateDirectory(folder);
        string wav = Path.GetFullPath(Path.Combine(folder, stem == null ? "film_mix.wav" : $"film_mix_{stem}.wav"));
        WriteFloatWav(wav, capture.samples, 2, SampleRate);
        var header = new StringBuilder();
        header.AppendLine("# Film mixdown cues: film time (s, the timeline's clock)\tkind\tname\tdetails");
        header.AppendLine($"# film started at capture {Stamp(runStart)} s; capture length {Stamp(CaptureTime())} s; {FrameRate} fps; settings: fallVariant {director.Settings.fallVariant}; headset pauses undone: {pausedFrames}");
        header.AppendLine("# WAV time = film time + film start offset (narration follows the audio clock; delayed actions can land a frame later).");
        if (stem == null) File.WriteAllText(Path.Combine(folder, "film_mix_cues.txt"), header + string.Join("\n", lines) + "\n");
        Debug.Log($"[AudioMix] wrote {wav}: {CaptureTime():0.00} s, film start {runStart:0.000} s, {lines.Count} events, last timeline {timeline.Time:0.00}");
        Assert.IsTrue(ran, "the film ran");
    }

    static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static void WriteFloatWav(string path, List<float> samples, int channels, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int data = samples.Count * 4;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)3); w.Write((short)channels);
            w.Write(rate); w.Write(rate * channels * 4); w.Write((short)(channels * 4)); w.Write((short)32);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
            foreach (var s in samples) w.Write(s);
        }
    }
}
