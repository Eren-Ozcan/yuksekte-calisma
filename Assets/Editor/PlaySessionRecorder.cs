using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor only (headset runs over Virtual Desktop): while the editor is in play mode, saves the Game view every
/// 5 s (every 2 s cost visible hitches) and a state line every 0.5 s (film time, phase, hold, actions, head pose, frame rate) to
/// Logs/playcap/&lt;start time&gt;/. Lets a run be looked at afterwards without a recording on the headset.
/// Off in batch mode, so test runs write nothing. Not part of a build.
/// </summary>
[InitializeOnLoad]
static class PlaySessionRecorder
{
    const double ShotEvery = 5.0;
    const double LogEvery = 0.5;

    static string folder;
    static StreamWriter log;
    static double started, nextShot, nextLog;
    static int framesAtLog;
    static int shots;
    static FilmDirector director;
    static Transform head;

    static PlaySessionRecorder()
    {
        if (Application.isBatchMode) return;
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += Tick;
    }

    static void Changed(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode) Begin();
        else if (change == PlayModeStateChange.ExitingPlayMode) End();
    }

    static void Begin()
    {
        End();
        string root = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "playcap");
        folder = Path.Combine(root, System.DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(folder);
        log = new StreamWriter(Path.Combine(folder, "state.csv"), false, new UTF8Encoding(false));
        log.WriteLine("wall,fps,phase,film,holding,held,head_x,head_y,head_z,pitch,yaw,actions");
        started = EditorApplication.timeSinceStartup;
        nextShot = nextLog = started;
        framesAtLog = Time.frameCount;
        shots = 0;
        director = null;
        head = null;
        Debug.Log($"[PlaySessionRecorder] recording to {folder}");
    }

    static void End()
    {
        if (log == null) return;
        log.Flush();
        log.Dispose();
        log = null;
        Debug.Log($"[PlaySessionRecorder] stopped: {shots} shots in {folder}");
    }

    static void Tick()
    {
        if (log == null || !EditorApplication.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        if (now >= nextLog)
        {
            double span = LogEvery + (now - nextLog);
            float fps = (float)((Time.frameCount - framesAtLog) / span);
            framesAtLog = Time.frameCount;
            nextLog = now + LogEvery;
            WriteState(now - started, fps);
        }
        if (now >= nextShot)
        {
            nextShot = now + ShotEvery;
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"{now - started:0000.0}s.png".Replace(',', '.')));
            shots++;
        }
    }

    static void WriteState(double wall, float fps)
    {
        if (director == null) director = Object.FindFirstObjectByType<FilmDirector>();
        if (head == null)
        {
            var eye = GameObject.Find("CenterEyeAnchor");
            if (eye != null) head = eye.transform;
        }
        var c = CultureInfo.InvariantCulture;
        var line = new StringBuilder();
        line.Append(wall.ToString("0.0", c)).Append(',').Append(fps.ToString("0", c)).Append(',');
        if (director != null && director.Timeline != null)
        {
            var timeline = director.Timeline;
            line.Append(director.Current).Append(',')
                .Append(timeline.Time.ToString("0.00", c)).Append(',')
                .Append(timeline.Holding ? 1 : 0).Append(',')
                .Append(timeline.TotalHeld.ToString("0.0", c)).Append(',');
        }
        else line.Append("none,,,,");
        if (head != null)
        {
            var p = head.position;
            var e = head.eulerAngles;
            float pitch = e.x > 180f ? e.x - 360f : e.x;
            line.Append(p.x.ToString("0.00", c)).Append(',').Append(p.y.ToString("0.00", c)).Append(',')
                .Append(p.z.ToString("0.00", c)).Append(',').Append(pitch.ToString("0", c)).Append(',')
                .Append(e.y.ToString("0", c)).Append(',');
        }
        else line.Append(",,,,,");
        if (director != null && director.Actions != null)
            foreach (var a in director.Actions.Actions)
                if (a.State != ActionState.Pending) line.Append(a.cue).Append('=').Append(a.State).Append(' ');
        log.WriteLine(line.ToString().TrimEnd());
    }
}
