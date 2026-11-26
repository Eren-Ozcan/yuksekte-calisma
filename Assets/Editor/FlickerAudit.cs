// Flicker audit (user feedback 2026-12-10: some assets flicker when looking around). Scans the built Site scene for
// faces of different renderers that lie in the same plane, or so close to it that the depth buffer cannot tell them
// apart at their distance from the trainee (z-fighting), and for very thin objects that shimmer (aliasing).
// Run: Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod FlickerAudit.Run -logFile Logs/FlickerAudit.log
// [-flickerNear 0.1] checks another near clip than the eye camera's (RigPlacement.EyeNearClip).
// Output: Logs/flicker_audit.md and a copy named by the near clip (Logs/flicker_audit_near0.05.md); it also lists the
// farthest geometry from the trainee's spots (for the far clip).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FlickerAudit
{
    // The trainee's eye on the plank, where most of the looking around happens.
    static readonly Vector3 Eye = new Vector3(0f, 1.65f, 1.5f);
    static float Near = RigPlacement.EyeNearClip;
    const float DepthSteps = 16777216f; // 24-bit depth
    const float Cell = 2f;              // grid cell for overlap tests, metres

    struct Face
    {
        public int renderer;
        public Vector3 normal;
        public float offset;            // plane: dot(normal, p) = offset
        public Vector2 min, max;        // bounds in the plane's 2D axes
        public Vector3 centre;
        public float area;
    }

    static string RendererName(Renderer r)
    {
        var parent = r.transform.parent;
        return parent != null ? $"{parent.name}/{r.name}" : r.name;
    }

    /// <summary>Smallest depth difference the buffer resolves at distance d (standard projection, fixed point).</summary>
    public static float DepthResolution(float d) => d * d / (Near * DepthSteps);

    public static void Run()
    {
        Near = RigPlacement.EyeNearClip;
        var args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "-flickerNear");
        if (at >= 0 && at + 1 < args.Length)
            Near = float.Parse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture);
        EditorSceneManager.OpenScene("Assets/Scenes/Site.unity");
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(r => r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null).ToList();
        var faces = new List<Face>();
        var thin = new List<(string name, float size, float distance)>();
        for (int ri = 0; ri < renderers.Count; ri++)
        {
            var r = renderers[ri];
            // Moving things are left out: in the saved scene the pooled cars all wait at the origin, one inside another.
            if (r.GetComponentInParent<OVRCameraRig>() != null || r.GetComponentInParent<StreetTraffic>() != null
                || r.GetComponentInParent<ScriptedMover>() != null || r.GetComponentInParent<SidewalkWalker>() != null
                || r.GetComponentInParent<FeetStandIn>() != null) continue;
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh.isReadable && !Application.isEditor) continue;
            var m = r.localToWorldMatrix;
            Vector3[] v;
            int[] tris;
            try { v = mesh.vertices; tris = mesh.triangles; } catch { continue; }
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(v[tris[t]]), b = m.MultiplyPoint3x4(v[tris[t + 1]]), c = m.MultiplyPoint3x4(v[tris[t + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a);
                float area = n.magnitude * 0.5f;
                if (area < 1e-4f) continue;
                n /= area * 2f;
                // Axis-aligned faces only: the boxes, slabs, walls, roads and markings the scene is built from.
                Vector3 axis;
                if (Mathf.Abs(n.y) > 0.999f) axis = new Vector3(0f, Mathf.Sign(n.y), 0f);
                else if (Mathf.Abs(n.x) > 0.999f) axis = new Vector3(Mathf.Sign(n.x), 0f, 0f);
                else if (Mathf.Abs(n.z) > 0.999f) axis = new Vector3(0f, 0f, Mathf.Sign(n.z));
                else continue;
                Vector2 P(Vector3 p) => axis.y != 0f ? new Vector2(p.x, p.z) : axis.x != 0f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                // A face turned away from the trainee is culled and cannot flicker (the undersides on the ground).
                if (Vector3.Dot(axis, Eye - a) <= 0f) continue;
                Vector2 pa = P(a), pb = P(b), pc = P(c);
                faces.Add(new Face
                {
                    renderer = ri, normal = axis, offset = Vector3.Dot(axis, a),
                    min = Vector2.Min(pa, Vector2.Min(pb, pc)), max = Vector2.Max(pa, Vector2.Max(pb, pc)),
                    centre = (a + b + c) / 3f, area = area,
                });
            }
            var size = r.bounds.size;
            float smallest = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            float largest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            if (smallest < 0.03f && largest > 1f) thin.Add((RendererName(r), smallest, Vector3.Distance(r.bounds.ClosestPoint(Eye), Eye)));
        }
        Debug.Log($"[FlickerAudit] {renderers.Count} renderers, {faces.Count} axis-aligned faces");

        // Group by facing direction, sort by plane offset, compare faces whose planes are within the depth
        // resolution at their distance (times two) and whose 2D bounds overlap.
        var pairs = new Dictionary<(int, int), (int count, float area, float minDistance, float gap, Vector3 at)>();
        foreach (var group in faces.GroupBy(f => f.normal))
        {
            var list = group.OrderBy(f => f.offset).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var f = list[i];
                float dist = Vector3.Distance(f.centre, Eye);
                float tol = Mathf.Max(0.0005f, 2f * DepthResolution(dist));
                for (int j = i + 1; j < list.Count && list[j].offset - f.offset <= tol; j++)
                {
                    var g = list[j];
                    if (g.renderer == f.renderer) continue;
                    float ox = Mathf.Min(f.max.x, g.max.x) - Mathf.Max(f.min.x, g.min.x);
                    float oy = Mathf.Min(f.max.y, g.max.y) - Mathf.Max(f.min.y, g.min.y);
                    if (ox <= 0.01f || oy <= 0.01f) continue;
                    var key = f.renderer < g.renderer ? (f.renderer, g.renderer) : (g.renderer, f.renderer);
                    pairs.TryGetValue(key, out var p);
                    float d = Mathf.Min(dist, Vector3.Distance(g.centre, Eye));
                    pairs[key] = (p.count + 1, p.area + ox * oy, p.count == 0 ? d : Mathf.Min(p.minDistance, d),
                        p.count == 0 ? g.offset - f.offset : Mathf.Min(p.gap, g.offset - f.offset), p.count == 0 || d < p.minDistance ? f.centre : p.at);
                }
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("# Flicker audit");
        sb.AppendLine();
        sb.AppendLine($"Eye {Eye}, near {Near} m, 24-bit depth: resolves {DepthResolution(10f) * 1000f:0.0} mm at 10 m, " +
                      $"{DepthResolution(50f) * 1000f:0.0} mm at 50 m, {DepthResolution(150f) * 1000f:0.0} mm at 150 m.");
        sb.AppendLine();
        sb.AppendLine("## Coplanar or too-close overlapping faces (z-fighting), nearest first");
        sb.AppendLine();
        sb.AppendLine("| A | B | gap mm | overlap m² | nearest m | at |");
        sb.AppendLine("|---|---|---|---|---|---|");
        string Label(Renderer r) => $"{RendererName(r)} ({r.sharedMaterial?.name})";
        var byName = new Dictionary<(string, string), (float area, float minDistance, float gap, Vector3 at)>();
        foreach (var kv in pairs)
        {
            string a = Label(renderers[kv.Key.Item1]), b = Label(renderers[kv.Key.Item2]);
            var key = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
            byName.TryGetValue(key, out var p);
            bool first = p.area == 0f;
            byName[key] = (p.area + kv.Value.area, first ? kv.Value.minDistance : Mathf.Min(p.minDistance, kv.Value.minDistance),
                first ? kv.Value.gap : Mathf.Min(p.gap, kv.Value.gap), first || kv.Value.minDistance < p.minDistance ? kv.Value.at : p.at);
        }
        foreach (var kv in byName.OrderBy(k => k.Value.minDistance))
        {
            if (kv.Value.area < 0.01f) continue;
            sb.AppendLine($"| {kv.Key.Item1} | {kv.Key.Item2} | {kv.Value.gap * 1000f:0.0} | {kv.Value.area:0.00} | {kv.Value.minDistance:0} | {kv.Value.at:F1} |");
        }
        sb.AppendLine();
        sb.AppendLine("## Thin objects (under 3 cm across, over 1 m long): shimmer at a distance");
        sb.AppendLine();
        foreach (var t in thin.OrderBy(t => t.distance))
            sb.AppendLine($"- {t.name}: {t.size * 1000f:0} mm, nearest {t.distance:0} m");
        // The far clip: the farthest corner of any scene renderer's bounds from the trainee's spots (start, plank
        // middle, plank end), the moving things and the rig left out as above.
        sb.AppendLine();
        sb.AppendLine("## Farthest geometry from the trainee (bounds corners, for the far clip)");
        sb.AppendLine();
        var spots = new[] { new Vector3(0f, 1.65f, -0.6f), Eye, new Vector3(0f, 1.65f, 6.6f) };
        var farthest = new List<(string name, float distance)>();
        foreach (var r in renderers)
        {
            if (r.GetComponentInParent<OVRCameraRig>() != null || r.GetComponentInParent<StreetTraffic>() != null
                || r.GetComponentInParent<ScriptedMover>() != null || r.GetComponentInParent<SidewalkWalker>() != null
                || r.GetComponentInParent<FeetStandIn>() != null || r.transform.root.name == "Bedroom") continue;
            var b = r.bounds;
            float most = 0f;
            for (int c = 0; c < 8; c++)
            {
                var corner = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                foreach (var spot in spots) most = Mathf.Max(most, Vector3.Distance(corner, spot));
            }
            farthest.Add((RendererName(r), most));
        }
        foreach (var f in farthest.OrderByDescending(f => f.distance).Take(8)) sb.AppendLine($"- {f.name}: {f.distance:0} m");
        sb.AppendLine($"- fog end {RenderSettings.fogEndDistance:0} m");
        string named = $"Logs/flicker_audit_near{Near.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}.md";
        File.WriteAllText("Logs/flicker_audit.md", sb.ToString());
        File.WriteAllText(named, sb.ToString());
        Debug.Log($"[FlickerAudit] near {Near} m: {pairs.Count} pairs, {thin.Count} thin objects -> Logs/flicker_audit.md, {named}");
    }
}
