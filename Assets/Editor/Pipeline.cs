// One Unity process for the scene steps that used to start Unity once each (about a minute of start-up per step):
// build the site, bake the lighting, render snapshots, and optionally make the desktop preview scene.
// Run through Tools/pipeline.sh (modes quick / test / ship), or directly:
//   Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod Pipeline.Scene
//     [-shots none|all|audit|<name prefix>,<name prefix>...] [-previewScene] -logFile Logs/Pipeline.log
// -shots: "all" (default) renders the main and audit views; "none" skips them; otherwise only the views whose names
// start with one of the given prefixes (e.g. -shots 13_,audit_05).
using System;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

public static class Pipeline
{
    public static void Scene()
    {
        var args = Environment.GetCommandLineArgs();
        string shots = Arg(args, "-shots") ?? "all";
        bool previewScene = Array.IndexOf(args, "-previewScene") >= 0;
        var clock = Stopwatch.StartNew();
        void Step(string name, Action action)
        {
            var t = clock.Elapsed;
            action();
            Debug.Log($"[Pipeline] {name} done in {(clock.Elapsed - t).TotalSeconds:0} s");
        }

        Step("BuildSite", XrSetup.BuildSite);
        Step("Bake", SiteLighting.Bake);
        if (shots != "none")
        {
            SceneSnapshots.Only = shots == "all" || shots == "audit" ? null : shots.Split(',');
            if (shots != "audit") Step("Snapshots", SceneSnapshots.Run);
            Step("Audit snapshots", SceneSnapshots.RunAudit);
            SceneSnapshots.Only = null;
        }
        // -partnerShots: the partner seen from the trainee's eye (Logs/wife-integration; user decision 2026-12-23).
        if (Array.IndexOf(args, "-partnerShots") >= 0) Step("Partner snapshots", SceneSnapshots.RunPartner);
        if (previewScene) Step("Desktop preview scene", DesktopBuild.MakePreviewScene);
        Debug.Log($"[Pipeline] Scene done in {clock.Elapsed.TotalSeconds:0} s");
    }

    static string Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
