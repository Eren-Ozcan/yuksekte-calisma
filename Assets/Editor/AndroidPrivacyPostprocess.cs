using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

/// <summary>
/// Keeps the Quest build offline (DESIGN: no network, no analytics; audit 2026-12-09). After Unity and the Meta SDK
/// have written the Gradle project, this removes the INTERNET permission (Unity adds it on its own) and the Meta
/// telemetry project id from the merged manifests. The launcher manifest gets a tools:node="remove" entry so a
/// permission declared by any library (AAR) is dropped at manifest merge as well.
/// </summary>
public class AndroidPrivacyPostprocess : IPostGenerateGradleAndroidProject
{
    const string AndroidNs = "http://schemas.android.com/apk/res/android";
    const string ToolsNs = "http://schemas.android.com/tools";
    const string Internet = "android.permission.INTERNET";
    const string TelemetryKey = "com.oculus.telemetry.project_guid";

    // After the Meta SDK's last manifest step (OVRGradleGeneration, order 99999): at 10000 that step ran afterwards
    // and the telemetry id was back in the built manifest (device review 2026-12-13).
    public int callbackOrder => 100000;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string library = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        string launcher = Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml");
        int removed = Strip(library);
        bool blocked = Block(launcher);
        Debug.Log($"[Privacy] Removed {removed} network/telemetry manifest entries; launcher block {(blocked ? "set" : "missing")}.");
    }

    /// <summary>Removes the INTERNET permission and the telemetry id from a manifest. Returns how many went.</summary>
    public static int Strip(string file)
    {
        if (!File.Exists(file)) return 0;
        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.Load(file);
        int removed = 0;
        foreach (XmlElement e in doc.GetElementsByTagName("uses-permission").ToArrayOf())
            if (e.GetAttribute("name", AndroidNs) == Internet && e.GetAttribute("node", ToolsNs) != "remove") { e.ParentNode.RemoveChild(e); removed++; }
        foreach (XmlElement e in doc.GetElementsByTagName("meta-data").ToArrayOf())
            if (e.GetAttribute("name", AndroidNs) == TelemetryKey) { e.ParentNode.RemoveChild(e); removed++; }
        if (removed > 0) doc.Save(file);
        return removed;
    }

    /// <summary>Adds &lt;uses-permission android:name="INTERNET" tools:node="remove"/&gt; to the launcher manifest.</summary>
    public static bool Block(string file)
    {
        if (!File.Exists(file)) return false;
        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.Load(file);
        var root = doc.DocumentElement;
        foreach (XmlElement e in doc.GetElementsByTagName("uses-permission"))
            if (e.GetAttribute("name", AndroidNs) == Internet && e.GetAttribute("node", ToolsNs) == "remove") return true;
        if (!root.HasAttribute("xmlns:tools")) root.SetAttribute("xmlns:tools", ToolsNs);
        var block = doc.CreateElement("uses-permission");
        block.SetAttribute("name", AndroidNs, Internet);
        block.SetAttribute("node", ToolsNs, "remove");
        root.AppendChild(block);
        doc.Save(file);
        return true;
    }
}

static class XmlListExtensions
{
    /// <summary>A snapshot of a live node list, so nodes can be removed while iterating.</summary>
    public static XmlNode[] ToArrayOf(this XmlNodeList list)
    {
        var a = new XmlNode[list.Count];
        for (int i = 0; i < a.Length; i++) a[i] = list[i];
        return a;
    }
}
