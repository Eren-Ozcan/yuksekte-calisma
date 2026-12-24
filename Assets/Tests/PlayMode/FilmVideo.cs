// Offline video of the whole film, for watching away from the headset: plays the real Site scene in film mode
// exactly like AudioMixdown (nobody acts, the voice does not wait, same scripted look), renders the trainee's eye
// camera at a fixed 30 fps into Logs/video/film/f00000.jpg ... and captures the mixed audio of the same frames into
// Logs/video/film/audio.wav, so picture and sound stay in sync. Tools/pipeline.sh film muxes them with ffmpeg into
// Logs/video/film.mp4. Runs only when Unity is started with -filmVideo; in the normal test run it is ignored.
// A flat 16:9 view of one eye: no stereo depth, and no hands (no tracking in a batch run).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class FilmVideo
{
    const int SampleRate = 48000;
    const int Fps = 30;
    const int Width = 1280, Height = 720;
    const float VerticalFov = 75f;     // about the Quest's per-eye vertical field
    const float MaxSeconds = 160f;     // safety stop

    [DefaultExecutionOrder(30000)]
    class HeadDriver : MonoBehaviour
    {
        public CueTimeline timeline;
        void LateUpdate()
        {
            transform.localPosition = new Vector3(0f, 1.65f, 0f);
            transform.localRotation = AudioMixdown.LookAt(timeline != null && timeline.Running ? timeline.Time : 0f);
        }
    }

    /// <summary>Per frame, after the head has moved: renders the eye camera to a JPEG and keeps that frame's audio.</summary>
    [DefaultExecutionOrder(30001)]
    class Capture : MonoBehaviour
    {
        public Camera eye;
        public string folder;
        public bool recordFrames;
        public int frames;
        public bool failed;
        public readonly List<float> samples = new List<float>(SampleRate * 2 * 150);
        RenderTexture rt;
        Texture2D texture;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        void Awake()
        {
            rt = new RenderTexture(Width, Height, 24);
            texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        }

        void LateUpdate()
        {
            // Never run ahead of real time: the streamed voice track falls behind when frames outrun its decoding.
            double ahead = samples.Count / 2.0 / SampleRate - clock.Elapsed.TotalSeconds;
            if (ahead > 0.002) System.Threading.Thread.Sleep((int)(ahead * 1000.0));
            int count = AudioRenderer.GetSampleCountForCaptureFrame();
            using (var buffer = new NativeArray<float>(count * 2, Allocator.Temp))
            {
                if (!AudioRenderer.Render(buffer)) { failed = true; return; }
                if (recordFrames) for (int i = 0; i < buffer.Length; i++) samples.Add(buffer[i]);
            }
            if (!recordFrames) return;

            eye.targetTexture = rt;
            eye.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            texture.Apply(false);
            RenderTexture.active = previous;
            eye.targetTexture = null;
            File.WriteAllBytes(Path.Combine(folder, $"f{frames:00000}.jpg"), texture.EncodeToJPG(92));
            frames++;
        }

        void OnDestroy()
        {
            if (rt != null) rt.Release();
        }
    }

    [UnityTest, Timeout(5400000)]
    public IEnumerator Film_RendersToFrames()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-filmVideo") < 0)
        {
            Assert.Ignore("Film video runs only with -filmVideo (Tools/pipeline.sh film).");
            yield break;
        }
        var config = AudioSettings.GetConfiguration();
        config.sampleRate = SampleRate;
        config.speakerMode = AudioSpeakerMode.Stereo;
        Assert.IsTrue(AudioSettings.Reset(config), "audio reset to 48 kHz stereo");

        // `-videoDir <dir>`: another disk for the 0.8 GB of frames.
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-videoDir");
        string videoDir = at >= 0 && at + 1 < args.Length ? args[at + 1] : Path.Combine(Application.dataPath, "..", "Logs", "video");
        string folder = Path.GetFullPath(Path.Combine(videoDir, "film"));
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);

        Time.captureDeltaTime = 1f / Fps;
        Time.timeScale = 1f;
        SceneManager.LoadScene("Site");
        yield return null;
        yield return null;

        var director = UnityEngine.Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the Site scene");
        var timeline = director.Timeline;
        var head = GameObject.Find("CenterEyeAnchor").transform;
        foreach (var behaviour in head.root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != null && behaviour.GetType().Name == "OVRCameraRig") behaviour.enabled = false;
        director.UserPresent = () => true;
        director.Settings.interaction = InteractionModel.FixedFilm;

        var eye = head.GetComponent<Camera>();
        Assert.IsNotNull(eye, "camera on the eye");
        // Only the capture draws: every camera off, the eye rendered by hand once the head has moved.
        foreach (var camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) camera.enabled = false;
        eye.fieldOfView = VerticalFov;
        eye.aspect = (float)Width / Height;
        head.gameObject.AddComponent<HeadDriver>().timeline = timeline;

#if UNITY_EDITOR
        bool editorMute = UnityEditor.EditorUtility.audioMasterMute;
        UnityEditor.EditorUtility.audioMasterMute = false;
#endif
        AudioListener.volume = 1f;
        var capture = new GameObject("FilmVideoCapture").AddComponent<Capture>();
        capture.eye = eye;
        capture.folder = folder;
        AudioRenderer.Start();
        eye.targetTexture = new RenderTexture(Width, Height, 24);
        eye.Render();   // warm-up: shaders still compiling on the first render
        eye.targetTexture = null;
        yield return null;
        capture.recordFrames = true;
        director.StartRun();
        bool ran = false;
        while (capture.frames < MaxSeconds * Fps)
        {
            yield return null;
            if (capture.failed) break;
            if (director.Paused) director.ClearInterruptions(0f);
            if (capture.frames % (Fps * 10) == 0) Debug.Log($"[FilmVideo] frame {capture.frames} film t {timeline.Time:0.0}");
            if (director.Current != FilmDirector.Phase.Idle) ran = true;
            else if (ran) break;   // back to Idle after `end`
        }
        int tailEnd = capture.frames + Fps;   // one more second
        while (capture.frames < tailEnd && !capture.failed) yield return null;
        capture.recordFrames = false;
        AudioRenderer.Stop();
#if UNITY_EDITOR
        UnityEditor.EditorUtility.audioMasterMute = editorMute;
#endif
        Assert.IsFalse(capture.failed, "AudioRenderer.Render failed (not in recording mode)");
        WriteFloatWav(Path.Combine(folder, "audio.wav"), capture.samples, 2, SampleRate);
        Debug.Log($"[FilmVideo] wrote {capture.frames} frames ({capture.frames / (float)Fps:0.0} s) and {capture.samples.Count / 2f / SampleRate:0.0} s of audio to {folder}");
        UnityEngine.Object.Destroy(capture.gameObject);
        Assert.IsTrue(ran, "the film ran");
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
