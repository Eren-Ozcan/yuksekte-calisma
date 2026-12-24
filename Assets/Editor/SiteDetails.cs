// Street, building and site details for the site scene, from the Turkish street references
// (C:\Projects\turkey-street-references: drawings/DIMENSIONS.md, */FACTS.md, street-view-notes/NOTES.md):
// curbs and painted curbs, lane markings and zebra crossings, manholes and grates, concrete utility poles with wires
// and lamps, galvanised bins, cars parked half on the sidewalk, poplars; balconies (open and glazed), AC units and
// satellite dishes, hipped tile roofs with solar water heaters and chimneys, ground-floor shops with signs;
// starter bars, hollow-brick infill, props, a plywood stack and a hoarding on the construction site; trim bands,
// signs, a fenced yard with a sliding gate and parked lorries in the OSB.
//
// Small parts are merged into one mesh per (parent, group, material), so hundreds of boxes cost a handful of
// renderers. Merged meshes get the same static and lightmap settings as SiteGreyboxBuilder.Shape gives a box.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class SiteDetails
{
    /// <summary>A block of flats as built by SiteGreyboxBuilder.FlatsRow.</summary>
    public struct Flat
    {
        public Bounds Bounds;
        public int Storeys;
        public Material Facade;
    }

    /// <summary>An OSB hall or office block, for trim bands and signs.</summary>
    public struct Hall
    {
        public Bounds Bounds;
        public bool Office;
    }

    public static readonly List<Flat> Flats = new List<Flat>();
    public static readonly List<Hall> Halls = new List<Hall>();

    class Batch
    {
        public Transform Parent;
        public string Group;
        public Material Material;
        public readonly List<CombineInstance> Parts = new List<CombineInstance>();
    }

    static readonly Dictionary<(Transform, string, Material), Batch> batches = new Dictionary<(Transform, string, Material), Batch>();
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

    /// <summary>Call at the start of a scene build.</summary>
    public static void Begin()
    {
        Flats.Clear();
        Halls.Clear();
        batches.Clear();
        meshes.Clear();
    }

    // ---------------------------------------------------------------- batching

    public static void AddBox(Transform parent, string group, Material material, Vector3 centre, Vector3 size, Quaternion rotation)
        => AddMesh(parent, group, material, SiteLook.BoxMesh(size), Matrix4x4.TRS(centre, rotation, Vector3.one));

    public static void AddBox(Transform parent, string group, Material material, Vector3 centre, Vector3 size)
        => AddBox(parent, group, material, centre, size, Quaternion.identity);

    public static void AddMesh(Transform parent, string group, Material material, Mesh mesh, Matrix4x4 matrix)
    {
        var key = (parent, group, material);
        if (!batches.TryGetValue(key, out var batch))
        {
            batch = new Batch { Parent = parent, Group = group, Material = material };
            batches[key] = batch;
        }
        // Parts are placed in world space; the merged object sits at the world origin under its parent.
        batch.Parts.Add(new CombineInstance { mesh = mesh, transform = matrix });
    }

    /// <summary>Merges every batch into one renderer each. Call once, after all details are added.</summary>
    public static int Flush()
    {
        int count = 0;
        foreach (var batch in batches.Values)
        {
            int vertices = 0;
            foreach (var p in batch.Parts) vertices += p.mesh.vertexCount;
            var mesh = new Mesh { name = $"{batch.Group}_{batch.Material.name}" };
            if (vertices > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.CombineMeshes(batch.Parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            var go = new GameObject($"{batch.Group}_{batch.Material.name}");
            go.transform.SetParent(batch.Parent, false);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = batch.Material;
            if (SiteGreyboxBuilder.ConfigureStatic(go, go.name, batch.Parent)) Unwrapping.GenerateSecondaryUVSet(mesh);
            count++;
        }
        batches.Clear();
        return count;
    }

    // ---------------------------------------------------------------- meshes

    /// <summary>Adds a triangle wound so its front faces along the expected normal.</summary>
    static void Tri(List<int> tris, List<Vector3> v, int a, int b, int c, Vector3 expected)
    {
        var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (Vector3.Dot(n, expected) < 0f) (b, c) = (c, b);
        tris.Add(a); tris.Add(b); tris.Add(c);
    }

    static Mesh Finish(string name, List<Vector3> v, List<Vector2> uv, List<int> tris, bool lightmapUv)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        if (lightmapUv) Unwrapping.GenerateSecondaryUVSet(mesh);
        return mesh;
    }

    /// <summary>A prism of the given number of sides, 1 m across and 1 m tall (y -0.5 to 0.5); topScale shrinks the top.</summary>
    public static Mesh Prism(int sides, float topScale = 1f)
    {
        string key = $"prism{sides}_{topScale:F2}";
        if (meshes.TryGetValue(key, out var cached)) return cached;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f;
            var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f;
            int s = v.Count;
            v.Add(d0 + Vector3.down * 0.5f); v.Add(d1 + Vector3.down * 0.5f);
            v.Add(d1 * topScale + Vector3.up * 0.5f); v.Add(d0 * topScale + Vector3.up * 0.5f);
            float u0 = i * Mathf.PI / sides, u1 = (i + 1) * Mathf.PI / sides;
            uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u1, 0f)); uv.Add(new Vector2(u1, 1f)); uv.Add(new Vector2(u0, 1f));
            var outward = (d0 + d1).normalized;
            Tri(tris, v, s, s + 1, s + 2, outward);
            Tri(tris, v, s, s + 2, s + 3, outward);
        }
        foreach (float y in new[] { -0.5f, 0.5f })
        {
            int centre = v.Count;
            float r = y > 0f ? topScale : 1f;
            v.Add(new Vector3(0f, y, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                v.Add(new Vector3(Mathf.Cos(a) * 0.5f * r, y, Mathf.Sin(a) * 0.5f * r));
                uv.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
            }
            for (int i = 0; i < sides; i++)
                Tri(tris, v, centre, centre + 1 + i, centre + 1 + (i + 1) % sides, y > 0f ? Vector3.up : Vector3.down);
        }
        var mesh = Finish(key, v, uv, tris, false);
        meshes[key] = mesh;
        return mesh;
    }

    /// <summary>A quad w x h facing -z (u to the right as seen from the front), UVs 0..1, for sign faces.</summary>
    public static Mesh Quad(float w, float h)
    {
        string key = $"quad{w:F2}x{h:F2}";
        if (meshes.TryGetValue(key, out var cached)) return cached;
        var v = new List<Vector3> { new Vector3(-w / 2f, -h / 2f, 0f), new Vector3(-w / 2f, h / 2f, 0f), new Vector3(w / 2f, h / 2f, 0f), new Vector3(w / 2f, -h / 2f, 0f) };
        var uv = new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        var tris = new List<int>();
        Tri(tris, v, 0, 1, 2, Vector3.back);
        Tri(tris, v, 0, 2, 3, Vector3.back);
        var mesh = Finish(key, v, uv, tris, false);
        meshes[key] = mesh;
        return mesh;
    }

    /// <summary>
    /// A hipped roof over a sx x sz footprint (overhang included), base at y = 0, rise = pitch x half the short side.
    /// UVs in metres along the eave (u) and up the slope (v), for the clay tile texture. Lightmap UVs included.
    /// </summary>
    public static Mesh HipRoof(float sx, float sz, float pitch)
    {
        bool swap = sx > sz;
        float w = swap ? sz : sx, l = swap ? sx : sz;   // w across the ridge, l along it
        float rise = pitch * w / 2f;
        float ridgeHalf = (l - w) / 2f;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        float slope = Mathf.Sqrt(w * w / 4f + rise * rise);
        // Long sides: trapezoids.
        foreach (int side in new[] { -1, 1 })
        {
            int s = v.Count;
            v.Add(new Vector3(side * w / 2f, 0f, -l / 2f)); uv.Add(new Vector2(-l / 2f, 0f));
            v.Add(new Vector3(side * w / 2f, 0f, l / 2f)); uv.Add(new Vector2(l / 2f, 0f));
            v.Add(new Vector3(0f, rise, ridgeHalf)); uv.Add(new Vector2(ridgeHalf, slope));
            v.Add(new Vector3(0f, rise, -ridgeHalf)); uv.Add(new Vector2(-ridgeHalf, slope));
            var n = new Vector3(side * rise, w / 2f, 0f);
            Tri(tris, v, s, s + 1, s + 2, n);
            Tri(tris, v, s, s + 2, s + 3, n);
        }
        // Ends: hips.
        float hipSlope = Mathf.Sqrt(w * w / 4f + rise * rise);
        foreach (int end in new[] { -1, 1 })
        {
            int s = v.Count;
            v.Add(new Vector3(-w / 2f, 0f, end * l / 2f)); uv.Add(new Vector2(-w / 2f, 0f));
            v.Add(new Vector3(w / 2f, 0f, end * l / 2f)); uv.Add(new Vector2(w / 2f, 0f));
            v.Add(new Vector3(0f, rise, end * ridgeHalf)); uv.Add(new Vector2(0f, hipSlope));
            Tri(tris, v, s, s + 1, s + 2, new Vector3(0f, w / 2f, end * rise));
        }
        // Soffit.
        {
            int s = v.Count;
            v.Add(new Vector3(-w / 2f, 0f, -l / 2f)); v.Add(new Vector3(w / 2f, 0f, -l / 2f));
            v.Add(new Vector3(w / 2f, 0f, l / 2f)); v.Add(new Vector3(-w / 2f, 0f, l / 2f));
            uv.Add(Vector2.zero); uv.Add(new Vector2(w, 0f)); uv.Add(new Vector2(w, l)); uv.Add(new Vector2(0f, l));
            Tri(tris, v, s, s + 1, s + 2, Vector3.down);
            Tri(tris, v, s, s + 2, s + 3, Vector3.down);
        }
        if (swap)
        {
            var r = Quaternion.Euler(0f, 90f, 0f);
            for (int i = 0; i < v.Count; i++) v[i] = r * v[i];
        }
        return Finish($"hiproof{sx:F1}x{sz:F1}", v, uv, tris, true);
    }

    /// <summary>Ridge height of a hipped roof from HipRoof with the same arguments.</summary>
    public static float HipRise(float sx, float sz, float pitch) => pitch * Mathf.Min(sx, sz) / 2f;

    // ---------------------------------------------------------------- materials

    static Material M(string name, Color c, float smoothness = 0.15f) => SiteLook.Mat(name, c, smoothness);

    static readonly Color[] ParkedCarColours =
    {
        // White dominates Turkish streets, then greys, black, a few colours.
        new Color(0.88f, 0.88f, 0.87f), new Color(0.88f, 0.88f, 0.87f), new Color(0.86f, 0.86f, 0.85f),
        new Color(0.6f, 0.61f, 0.62f), new Color(0.42f, 0.43f, 0.45f), new Color(0.1f, 0.1f, 0.11f),
        new Color(0.55f, 0.1f, 0.1f), new Color(0.15f, 0.25f, 0.5f),
    };

    // ---------------------------------------------------------------- the whole site

    /// <summary>Layout numbers the builder passes in.</summary>
    public struct Layout
    {
        public float Ground;            // y of the street (the asphalt top is a few cm above)
        public float Gap;               // street under the plank: z 0..Gap
        public float RowHalf;           // half width of the trainee's row and frames
        public List<float> SideStreets; // side street centres along x
        public float[] CrossStreets;    // cross street centres along z
        public float MainRoadZ, MainRoadWidth, NeighbourhoodFrontZ, NeighbourhoodBackZ;
        public float CrossStreetHalf;   // the cross streets run from -CrossStreetHalf to +CrossStreetHalf along x
    }

    public static void Decorate(Layout layout, Transform surroundings, Transform street, Transform near, Transform far, Transform osb)
    {
        var rng = new System.Random(11);
        Curbs(surroundings, street, rng);
        RoadMarkings(layout, surroundings);
        StreetFurniture(layout, surroundings, street, rng);
        ParkedCars(layout, surroundings, rng);
        Trees(layout, surroundings);
        Apartments(layout, surroundings, rng);
        ConstructionSite(layout, near, far);
        Osb(layout, osb, rng);
        int renderers = Flush();
        Debug.Log($"[SiteDetails] merged detail renderers: {renderers}");
    }

    // ---------------------------------------------------------------- streets

    /// <summary>
    /// A curb along every sidewalk edge that faces asphalt: 15 cm wide, 1 cm proud of the sidewalk (DIMENSIONS:
    /// curbs 15x30, 12-15 cm above the road; the sidewalk boxes already stand 15 cm above it). Some pieces are
    /// painted red-white or yellow-black near junctions (sidewalk-road photos).
    /// </summary>
    static void Curbs(Transform surroundings, Transform street, System.Random rng)
    {
        var curb = M("Curb", new Color(0.62f, 0.62f, 0.6f));
        var redWhite = M("CurbRedWhite", new Color(0.75f, 0.3f, 0.28f));
        var yellowBlack = M("CurbYellowBlack", new Color(0.7f, 0.6f, 0.15f));
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.InstanceID);
        var asphalt = new List<Bounds>();
        foreach (var r in renderers) if (r.sharedMaterial != null && r.sharedMaterial.name == "Asphalt") asphalt.Add(r.bounds);
        bool OnAsphalt(Vector3 p)
        {
            foreach (var b in asphalt)
                if (p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z) return true;
            return false;
        }
        foreach (var r in renderers)
        {
            string n = r.name;
            if (!(n.StartsWith("Sidewalk") || n.StartsWith("SideWalk") || n.StartsWith("MainSidewalk"))) continue;
            var b = r.bounds;
            var parent = r.transform.parent;
            float top = b.max.y;
            // Four edges: (outward direction, edge centre, edge length along the other axis).
            var edges = new[]
            {
                (Vector3.right, new Vector3(b.max.x, top, b.center.z), b.size.z),
                (Vector3.left, new Vector3(b.min.x, top, b.center.z), b.size.z),
                (Vector3.forward, new Vector3(b.center.x, top, b.max.z), b.size.x),
                (Vector3.back, new Vector3(b.center.x, top, b.min.z), b.size.x),
            };
            foreach (var (outward, edge, length) in edges)
            {
                if (!OnAsphalt(edge + outward * 0.5f)) continue;
                var along = Vector3.Cross(Vector3.up, outward).normalized;
                // 8 mm proud of the sidewalk's side face: flush, the two faces z-fought along every street (flicker
                // audit 2026-12-10, Assets/Editor/FlickerAudit.cs); 4 mm until the near clip went to 0.05 m (2026-12-17).
                var centre = edge - outward * 0.067f + Vector3.down * 0.115f;
                var size = new Vector3(Mathf.Abs(along.x) > 0.5f ? length : 0.15f, 0.25f, Mathf.Abs(along.z) > 0.5f ? length : 0.15f);
                double paint = rng.NextDouble();
                if (length > 9f && paint < 0.35)
                {
                    // Painted ends (3 m each), plain in the middle.
                    var painted = paint < 0.25 ? redWhite : yellowBlack;
                    float mid = length - 6f;
                    AddBox(parent, "Curbs", curb, centre, Scale(size, along, mid));
                    // The painted ends a little prouder again: curbs of two sidewalks meeting on one line overlap.
                    var proud = outward * 0.006f + Vector3.up * 0.002f;
                    AddBox(parent, "Curbs", painted, centre + proud + along * (mid / 2f + 1.5f), Scale(size, along, 3f));
                    AddBox(parent, "Curbs", painted, centre + proud - along * (mid / 2f + 1.5f), Scale(size, along, 3f));
                }
                else
                {
                    AddBox(parent, "Curbs", curb, centre, size);
                }
            }
        }
    }

    static Vector3 Scale(Vector3 size, Vector3 along, float length)
        => Mathf.Abs(along.x) > 0.5f ? new Vector3(length, size.y, size.z) : new Vector3(size.x, size.y, length);

    /// <summary>
    /// Main-road markings (DIMENSIONS, KGM): white lines 0.14 m wide; urban lane dashes 3 m with 3 m gaps; solid edge
    /// lines; zebra crossings of 0.5 m bars with 0.5 m gaps at the two nearest side streets. A few dashes are worn
    /// away. Side and cross streets (user feedback 2026-12-10: they had no lane markings, street-view-notes had left
    /// them unmarked): a dashed centre line, 2 m dashes with 4 m gaps, broken at every junction, and a 0.4 m stop line
    /// where a side street meets the main road.
    /// </summary>
    static void RoadMarkings(Layout layout, Transform parent)
    {
        var paint = M("RoadPaint", new Color(0.82f, 0.82f, 0.8f), 0.3f);
        // 6.5 cm over the street (was 2.7, then 4): 1.2 cm over the main road's asphalt z-fought beyond about 100 m, and
        // the eye camera's near clip went from 0.10 to 0.05 m on 2026-12-17, which halves the depth precision (flicker audit).
        float y = layout.Ground + 0.065f;
        float half = layout.MainRoadWidth / 2f;
        float z0 = layout.MainRoadZ;
        var rng = new System.Random(5);
        var zebraXs = new List<float>();
        foreach (float sx in layout.SideStreets) if (Mathf.Abs(sx) < 12f) zebraXs.Add(sx);
        bool NearZebra(float x) { foreach (float zx in zebraXs) if (Mathf.Abs(x - zx) < 3f) return true; return false; }
        // Lane dividers, one per carriageway, in the middle of its two 3.75 m lanes.
        foreach (int side in new[] { -1, 1 })
        {
            float lz = z0 + side * (0.5f + 3.75f);
            for (float x = -199f; x < 199f; x += 6f)
            {
                if (rng.NextDouble() < 0.06 || NearZebra(x + 1.5f)) continue;
                AddBox(parent, "RoadMarkings", paint, new Vector3(x + 1.5f, y, lz), new Vector3(3f, 0.01f, 0.14f));
            }
            // Edge lines 0.25 m in from each edge, broken at the side-street mouths on the neighbourhood side.
            float ez = z0 + side * (half - 0.25f);
            float from = -200f;
            var cuts = new List<float>(layout.SideStreets);
            cuts.Sort();
            if (side < 0)
            {
                foreach (float sx in cuts)
                {
                    AddBox(parent, "RoadMarkings", paint, new Vector3((from + sx - 3.5f) / 2f, y, ez), new Vector3(sx - 3.5f - from, 0.01f, 0.14f));
                    from = sx + 3.5f;
                }
            }
            AddBox(parent, "RoadMarkings", paint, new Vector3((from + 200f) / 2f, y, ez), new Vector3(200f - from, 0.01f, 0.14f));
        }
        SideStreetMarkings(layout, parent, paint, y, rng);
        // Zebra crossings: bars along the road, 0.5 m wide, 3 m long, one every metre across both carriageways.
        foreach (float zx in zebraXs)
        {
            for (float z = z0 - half + 0.6f; z < z0 + half - 0.4f; z += 1f)
            {
                if (Mathf.Abs(z + 0.25f - z0) < 0.8f) continue; // median
                AddBox(parent, "RoadMarkings", paint, new Vector3(zx, y + 0.001f, z + 0.25f), new Vector3(3f, 0.01f, 0.5f));
            }
        }
    }

    /// <summary>Dashed centre lines on the 7 m side and cross streets, broken at the junctions; stop lines at the main road.</summary>
    static void SideStreetMarkings(Layout layout, Transform parent, Material paint, float y, System.Random rng)
    {
        const float dash = 2f, gap = 4f, clear = 4.5f;   // clear: no paint this close to a crossing street's centre line
        float mainEdge = layout.MainRoadZ - layout.MainRoadWidth / 2f;
        // Side streets along z, from the back of the neighbourhood to the main road.
        foreach (float sx in layout.SideStreets)
        {
            var breaks = new List<Vector2>();
            foreach (float c in layout.CrossStreets) breaks.Add(new Vector2(c - clear, c + clear));
            // The plank street joins the two side streets next to the plank.
            if (Mathf.Abs(sx) < layout.RowHalf + 7f) breaks.Add(new Vector2(-1f, layout.Gap + 1f));
            float stopZ = mainEdge - 1.2f;
            for (float z = layout.NeighbourhoodBackZ + 2f; z + dash < stopZ - 2f; z += dash + gap)
            {
                if (Blocked(z, z + dash, breaks) || rng.NextDouble() < 0.05) continue;
                AddBox(parent, "RoadMarkings", paint, new Vector3(sx, y, z + dash / 2f), new Vector3(0.12f, 0.01f, dash));
            }
            AddBox(parent, "RoadMarkings", paint, new Vector3(sx, y, stopZ), new Vector3(6.6f, 0.01f, 0.4f));
        }
        // Cross streets along x, broken where they cross each side street.
        foreach (float cz in layout.CrossStreets)
        {
            var breaks = new List<Vector2>();
            foreach (float sx in layout.SideStreets) breaks.Add(new Vector2(sx - clear, sx + clear));
            for (float x = -layout.CrossStreetHalf + 2f; x + dash < layout.CrossStreetHalf - 2f; x += dash + gap)
            {
                if (Blocked(x, x + dash, breaks) || rng.NextDouble() < 0.05) continue;
                AddBox(parent, "RoadMarkings", paint, new Vector3(x + dash / 2f, y, cz), new Vector3(dash, 0.01f, 0.12f));
            }
        }
    }

    static bool Blocked(float a, float b, List<Vector2> ranges)
    {
        foreach (var r in ranges) if (b > r.x && a < r.y) return true;
        return false;
    }

    /// <summary>
    /// Manholes and grates; concrete utility poles 9 m tall about every 28 m with three sagging wires and a lamp on
    /// every other pole; double-arm lamps on the main-road median; galvanised bins at corners.
    /// (sidewalk-road FACTS: lamps 6-8 m, 22-36 m apart; grate 57x57 cm; bins 1100 l. street-view-notes: poles and
    /// overhead wires in the sidewalk, wheelie bins.)
    /// </summary>
    static void StreetFurniture(Layout layout, Transform parent, Transform street, System.Random rng)
    {
        float g = layout.Ground;
        var iron = M("ManholeIron", new Color(0.34f, 0.33f, 0.32f), 0.35f);   // was 0.16: read as black holes in the road
        var pole = M("PoleConcrete", new Color(0.6f, 0.6f, 0.58f));
        var wire = M("Wire", new Color(0.05f, 0.05f, 0.05f));
        var lamp = M("LampHead", new Color(0.55f, 0.57f, 0.6f), 0.4f);
        var bin = M("BinGalvanised", new Color(0.6f, 0.62f, 0.63f), 0.45f);
        var disc = Prism(12);

        // Manholes on the street under the plank (seen straight down from the slab edge) and along the side streets.
        // Manhole covers 2.2 cm higher than before 2026-12-17 (near clip 0.05 m, flicker audit).
        AddMesh(street, "StreetIron", iron, disc, Matrix4x4.TRS(new Vector3(-1.8f, g + 0.034f, layout.Gap / 2f + 0.4f), Quaternion.identity, new Vector3(0.7f, 0.02f, 0.7f)));
        AddBox(street, "StreetIron", iron, new Vector3(3.2f, g + 0.047f, 1.5f + 0.35f), new Vector3(0.57f, 0.02f, 0.57f));
        foreach (float sx in layout.SideStreets)
        {
            for (float z = layout.NeighbourhoodBackZ + 12f; z < layout.NeighbourhoodFrontZ; z += 26f)
            {
                AddMesh(parent, "StreetIron", iron, disc, Matrix4x4.TRS(new Vector3(sx + 0.4f, g + 0.034f, z), Quaternion.identity, new Vector3(0.7f, 0.02f, 0.7f)));
                AddBox(parent, "StreetIron", iron, new Vector3(sx - 3.2f, g + 0.047f, z + 9f), new Vector3(0.57f, 0.02f, 0.57f));
            }
        }
        for (float x = -190f; x < 190f; x += 33f)
            AddMesh(parent, "StreetIron", iron, disc, Matrix4x4.TRS(new Vector3(x, g + 0.053f, layout.MainRoadZ + 2.3f), Quaternion.identity, new Vector3(0.7f, 0.02f, 0.7f)));

        // Utility poles with wires along the outer sidewalk of each nearby side street.
        // The side streets are one way, alternating from west to east (StreetTraffic.SideStreetIsSouthbound):
        // parked cars face the way the traffic drives (user feedback 2026-12-08: they faced against it).
        foreach (float sx in layout.SideStreets)
        {
            if (Mathf.Abs(sx) > 40f) continue;
            float facing = StreetTraffic.SideStreetIsSouthbound(sx, layout.SideStreets) ? 180f : 0f;
            float px = sx + Mathf.Sign(sx) * 5.5f;     // in the outer sidewalk, clear of cars parked half on it
            var tops = new List<Vector3>();
            int i = 0;
            for (float z = layout.NeighbourhoodFrontZ - 4f; z > layout.NeighbourhoodBackZ; z -= 28f)
            {
                bool inCross = false;
                foreach (float c in layout.CrossStreets) inCross |= Mathf.Abs(z - c) < 5f;
                if (inCross) z -= 8f;
                var basePoint = new Vector3(px, g + 0.15f, z);
                AddBox(parent, "Poles", pole, basePoint + Vector3.up * 4.5f, new Vector3(0.24f, 9f, 0.24f));
                AddBox(parent, "Poles", pole, basePoint + Vector3.up * 8.4f, new Vector3(1.3f, 0.12f, 0.12f));
                if (i++ % 2 == 0)
                {
                    // Lamp arm out towards the road and the lamp head.
                    float dir = -Mathf.Sign(sx);
                    AddBox(parent, "Poles", lamp, basePoint + new Vector3(dir * 1.2f, 7.2f, 0f), new Vector3(2.4f, 0.07f, 0.07f));
                    AddBox(parent, "Poles", lamp, basePoint + new Vector3(dir * 2.3f, 7.12f, 0f), new Vector3(0.55f, 0.12f, 0.25f));
                }
                tops.Add(basePoint + Vector3.up * 8.45f);
            }
            for (int k = 0; k + 1 < tops.Count; k++)
                foreach (float off in new[] { -0.55f, 0f, 0.55f })
                    Wire(parent, wire, tops[k] + Vector3.right * off, tops[k + 1] + Vector3.right * off, 0.45f);
        }

        // Main road: lamp poles on the median, 10 m, double arms, every 30 m.
        for (float x = -180f; x <= 180f; x += 30f)
        {
            var b = new Vector3(x, g + 0.3f, layout.MainRoadZ);
            AddBox(parent, "Poles", lamp, b + Vector3.up * 5f, new Vector3(0.2f, 10f, 0.2f));
            foreach (int s in new[] { -1, 1 })
            {
                AddBox(parent, "Poles", lamp, b + new Vector3(0f, 9.8f, s * 1.1f), new Vector3(0.08f, 0.08f, 2.2f));
                AddBox(parent, "Poles", lamp, b + new Vector3(0f, 9.72f, s * 2.2f), new Vector3(0.28f, 0.14f, 0.6f));
            }
        }

        // Galvanised 1100 l bins at the corners where the side streets meet the main road and the cross streets.
        // The side streets are one way, alternating from west to east (StreetTraffic.SideStreetIsSouthbound):
        // parked cars face the way the traffic drives (user feedback 2026-12-08: they faced against it).
        foreach (float sx in layout.SideStreets)
        {
            if (Mathf.Abs(sx) > 40f) continue;
            float facing = StreetTraffic.SideStreetIsSouthbound(sx, layout.SideStreets) ? 180f : 0f;
            foreach (float z in new[] { layout.NeighbourhoodFrontZ + 0.9f, layout.CrossStreets[0] - 5.2f })
            {
                var c = new Vector3(sx + Mathf.Sign(sx) * 5.2f, g + 0.15f, z);
                AddBox(parent, "Bins", bin, c + Vector3.up * 0.55f, new Vector3(1.37f, 1.1f, 1.07f));
                AddBox(parent, "Bins", iron, c + Vector3.up * 1.14f, new Vector3(1.42f, 0.08f, 1.12f));
            }
        }
    }

    /// <summary>A wire between two points as two straight pieces sagging to the middle.</summary>
    static void Wire(Transform parent, Material material, Vector3 a, Vector3 b, float sag)
    {
        var mid = (a + b) / 2f + Vector3.down * sag;
        foreach (var (p, q) in new[] { (a, mid), (mid, b) })
        {
            var d = q - p;
            AddBox(parent, "Wires", material, (p + q) / 2f, new Vector3(0.025f, 0.025f, d.magnitude), Quaternion.LookRotation(d));
        }
    }

    /// <summary>
    /// Cars parked along the near side streets at the curb, facing the one-way traffic, clear of the moving traffic lane, the junctions and the street under the plank.
    /// </summary>
    /// <summary>Parked cars only on side streets this close to the plank, metres (SCENE_RULES).</summary>
    public const float ParkedCarStreetLimit = 20f;
    /// <summary>Parked cars inside this distance of the street under the plank use the full-detail body, metres.</summary>
    public const float ParkedCarFullDetailRadius = 12.5f;
    /// <summary>Parked cars past this distance use the farthest version (VehicleKit.FarthestMesh), metres.</summary>
    public const float ParkedCarFarRadius = 40f;

    static void ParkedCars(Layout layout, Transform parent, System.Random rng)
    {
        float g = layout.Ground;
        var glass = M("CarGlass", new Color(0.12f, 0.14f, 0.17f), 0.8f);
        var tyre = M("Tyre", new Color(0.06f, 0.06f, 0.06f));
        var paints = new Material[ParkedCarColours.Length];
        for (int i = 0; i < paints.Length; i++) paints[i] = M($"ParkedCar{i}", ParkedCarColours[i], 0.55f);
        // The side streets are one way, alternating from west to east (StreetTraffic.SideStreetIsSouthbound):
        // parked cars face the way the traffic drives (user feedback 2026-12-08: they faced against it).
        foreach (float sx in layout.SideStreets)
        {
            if (Mathf.Abs(sx) > 40f) continue;
            float facing = StreetTraffic.SideStreetIsSouthbound(sx, layout.SideStreets) ? 180f : 0f;
            foreach (int side in new[] { -1, 1 })
            {
                // On the road at the curb, never on the sidewalk (user feedback 2026-12-07): 2.55 m from the street
                // centre on the 7 m one-way side streets, so a car's outer side stays inside the 3.5 m half width and
                // its mirrors (0.95 m beyond the centre line) leave 0.6 m to the cars driving down the middle.
                float x = sx + side * 2.55f;
                for (float z = layout.NeighbourhoodFrontZ - 10f; z > layout.NeighbourhoodBackZ + 5f; z -= 5.6f)
                {
                    bool blocked = false;
                    foreach (float c in layout.CrossStreets) blocked |= Mathf.Abs(z - c) < 9f;
                    if (Mathf.Abs(sx) < 12f && z > -4f && z < layout.Gap + 4f) blocked = true;
                    if (blocked || rng.NextDouble() > 0.6) continue;
                    var paint = paints[rng.Next(paints.Length)];
                    var rot = Quaternion.Euler(0f, facing + (float)(rng.NextDouble() - 0.5) * 3f, 0f);
                    var basePos = new Vector3(x, g, z + (float)rng.NextDouble() * 0.6f);
                    // The outer side streets are never seen from the slab or the plank (audit 2026-12-09: 55 cars,
                    // ~23k triangles). Skipped after the random draws, so the rest of the layout stays where it was.
                    if (Mathf.Abs(sx) > ParkedCarStreetLimit) continue;
                    if (VehicleKit.Available)
                    {
                        // Blender cars, merged into one static mesh with the shared palette material.
                        var models = VehicleKit.Cars();
                        // Picked from the position, not the shared random stream, so the rest of the layout stays put.
                        int pick = Mathf.Abs(Mathf.FloorToInt(basePos.x * 7f + basePos.z * 3f)) % models.Count;
                        // Full detail near the plank street, the far version elsewhere.
                        // 12.5 m (audit 2026-12-09, was 18 m): beyond it the far body is indistinguishable from the slab.
                        float away = new Vector2(basePos.x, basePos.z - layout.Gap / 2f).magnitude;
                        var model = away < ParkedCarFullDetailRadius ? VehicleKit.Mesh(models[pick])
                            : away < ParkedCarFarRadius ? VehicleKit.FarMesh(models[pick]) : VehicleKit.FarthestMesh(models[pick]);
                        AddMesh(parent, "ParkedCars", VehicleKit.Material(models[pick]), model, Matrix4x4.TRS(basePos, rot, Vector3.one));
                        ParkedSpot(parent, basePos, rot, VehicleKit.Mesh(models[pick]).bounds);
                    }
                    else
                    {
                        Car(parent, "ParkedCars", basePos, rot, paint, glass, tyre);
                        ParkedSpot(parent, basePos, rot, new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(1.78f, 1.4f, 4.3f)));
                    }
                }
            }
        }
    }

    /// <summary>
    /// A soft dark patch on the ground: the contact shade the coarse street lightmap is too low for. All in one mesh.
    /// Overcast light: a patch around the foot, no cast shadow with a direction.
    /// </summary>
    static void GroundShade(Transform parent, Vector3 centre, Quaternion rot, float width, float length)
    {
        AddMesh(parent, "GroundShades", SiteGreyboxBuilder.GroundShadeMaterial(), ShadeQuad(), Matrix4x4.TRS(centre, rot, new Vector3(width, 1f, length)));
    }

    /// <summary>Shade around a factory hall's foot, 3 m out on every side; the hall itself hides the middle.</summary>
    static void BuildingShade(Transform parent, Bounds b, float ground)
    {
        AddMesh(parent, "GroundShades", SiteGreyboxBuilder.BuildingShadeMaterial(), ShadeQuad(),
            Matrix4x4.TRS(new Vector3(b.center.x, ground + 0.04f, b.center.z), Quaternion.identity, new Vector3(b.size.x + 6f, 1f, b.size.z + 6f)));
    }

    static Mesh shadeQuad;

    static Mesh ShadeQuad()
    {
        if (shadeQuad != null) return shadeQuad;
        shadeQuad = new Mesh { name = "ShadeQuad" };
        shadeQuad.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) });
        shadeQuad.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
        shadeQuad.SetUVs(0, new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
        shadeQuad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        return shadeQuad;
    }

    /// <summary>
    /// The parked cars are merged into one mesh, so each also leaves an empty marker with its footprint (position =
    /// the full-detail model's bounds centre, rotation, scale = its size), for the check that no traffic lane runs
    /// through a parked car.
    /// </summary>
    static void ParkedSpot(Transform parent, Vector3 basePos, Quaternion rot, Bounds bounds)
    {
        GroundShade(parent, basePos + Vector3.up * 0.075f, rot, bounds.size.x * 1.7f, bounds.size.z * 1.35f);
        var spots = parent.Find("ParkedCarSpots");
        if (spots == null)
        {
            spots = new GameObject("ParkedCarSpots").transform;
            spots.SetParent(parent, false);
        }
        var spot = new GameObject("ParkedCarSpot").transform;
        spot.SetParent(spots, false);
        spot.SetPositionAndRotation(basePos + rot * bounds.center, rot);
        spot.localScale = bounds.size;
    }

    /// <summary>A low-poly car along z: body, cabin glass, roof, four wheels.</summary>
    public static void Car(Transform parent, string group, Vector3 basePos, Quaternion rot, Material paint, Material glass, Material tyre)
    {
        AddBox(parent, group, paint, basePos + rot * new Vector3(0f, 0.62f, 0f), new Vector3(1.78f, 0.62f, 4.3f), rot);
        AddBox(parent, group, glass, basePos + rot * new Vector3(0f, 1.15f, -0.2f), new Vector3(1.6f, 0.46f, 2.2f), rot);
        AddBox(parent, group, paint, basePos + rot * new Vector3(0f, 1.41f, -0.25f), new Vector3(1.5f, 0.07f, 1.9f), rot);
        foreach (int sxw in new[] { -1, 1 })
            foreach (float zw in new[] { -1.35f, 1.35f })
                AddBox(parent, group, tyre, basePos + rot * new Vector3(sxw * 0.8f, 0.31f, zw), new Vector3(0.22f, 0.62f, 0.62f), rot);
    }

    /// <summary>
    /// Poplars along the OSB side of the main road (street-view-notes: poplars and conifers), and street trees on the
    /// neighbourhood side, at the curb of the main-road sidewalk. Blender trees (TreeKit) when present, else cones.
    /// </summary>
    static void Trees(Layout layout, Transform parent)
    {
        float g = layout.Ground;
        var rng = new System.Random(3);
        float z = layout.MainRoadZ + layout.MainRoadWidth / 2f + 1.2f;
        bool kit = TreeKit.Available;
        var trunk = M("TreeTrunk", new Color(0.28f, 0.24f, 0.2f));
        var crown = M("TreeCrown", new Color(0.2f, 0.27f, 0.17f));
        var cone = Prism(7, 0.12f);
        for (float x = -150f; x < 150f; x += 9f)
        {
            if (x > -14f && x < 45f) continue; // the factory yard keeps its fence line clear
            float hgt = 8f + (float)rng.NextDouble() * 4f;
            var b = new Vector3(x + (float)rng.NextDouble(), g + 0.15f, z);
            if (kit)
            {
                float scale = hgt / 12.5f + 0.1f;
                GroundShade(parent, b + Vector3.up * 0.03f, Quaternion.identity, 5f * scale, 5f * scale);
                AddMesh(parent, "Trees", TreeKit.Material(), TreeKit.Mesh("Poplar"),
                    Matrix4x4.TRS(b, Quaternion.Euler(0f, x * 37f, 0f), new Vector3(scale, scale, scale)));
                continue;
            }
            AddBox(parent, "Trees", trunk, b + Vector3.up * 1.2f, new Vector3(0.28f, 2.4f, 0.28f));
            AddMesh(parent, "Trees", crown, cone, Matrix4x4.TRS(b + Vector3.up * (1.8f + hgt / 2f), Quaternion.Euler(0f, x * 17f, 0f), new Vector3(2.4f, hgt, 2.4f)));
        }
        if (!kit) return;
        // Neighbourhood side: one tree every 11-15 m at the curb (z = 13.3), clear of the side-street mouths and of the
        // view straight ahead from the plank (|x| < 9), where the main road and the OSB must stay visible.
        float zc = layout.MainRoadZ - layout.MainRoadWidth / 2f - 0.7f;
        int k = 0;
        for (float x = -140f; x < 140f; x += 11f + (float)rng.NextDouble() * 4f)
        {
            if (Mathf.Abs(x) < 9f) continue;
            bool mouth = false;
            foreach (float sx in layout.SideStreets) if (Mathf.Abs(x - sx) < 7.5f) mouth = true;
            if (mouth) continue;
            float scale = 0.85f + (float)rng.NextDouble() * 0.3f;
            var model = TreeKit.StreetTrees[k++ % TreeKit.StreetTrees.Length];
            GroundShade(parent, new Vector3(x, g + 0.18f, zc), Quaternion.identity, 5f * scale, 5f * scale);
            AddMesh(parent, "Trees", TreeKit.Material(), TreeKit.Mesh(model),
                Matrix4x4.TRS(new Vector3(x, g + 0.15f, zc), Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), Vector3.one * scale));
        }
    }

    // ---------------------------------------------------------------- apartments

    /// <summary>
    /// Street faces of the flats: stacked balconies (open with railings, or glazed above a parapet), AC units and
    /// satellite dishes; on the roofs solar water heaters, dishes and chimneys; shops with signs and shutters on the
    /// ground floor of the blocks at the main road. (apartments FACTS: balconies up to 1.5 m deep, 1.1 m railing;
    /// street-view-notes Patterns 1-3.)
    /// </summary>
    static void Apartments(Layout layout, Transform parent, System.Random rng)
    {
        float g = layout.Ground;
        var slab = M("BalconySlab", new Color(0.88f, 0.87f, 0.84f));
        var railing = M("BalconyRailing", new Color(0.4f, 0.4f, 0.42f));
        var glassM = M("BalconyGlass", new Color(0.2f, 0.25f, 0.3f), 0.85f);
        var ac = M("AcUnit", new Color(0.86f, 0.86f, 0.83f));
        var dishM = M("Dish", new Color(0.82f, 0.82f, 0.8f), 0.3f);
        var solarPanel = M("SolarPanel", new Color(0.08f, 0.11f, 0.22f), 0.75f);
        var solarTank = M("SolarTank", new Color(0.85f, 0.85f, 0.84f), 0.4f);
        var chimney = M("ChimneyBrick", new Color(0.55f, 0.32f, 0.25f));
        var shopGlass = M("ShopGlass", new Color(0.1f, 0.13f, 0.16f), 0.85f);
        var shutter = M("Shutter", new Color(0.62f, 0.63f, 0.64f));
        var disc = Prism(10);
        var tank = Prism(10);
        string[] shopWords = { "BAKKAL", "ECZANE", "KUAFÖR", "EMLAK", "BÜFE", "FIRIN", "MARKET", "TERZİ", "NALBUR", "KIRTASİYE" };
        string[][] signColours = { new[] { "1F4E9A", "FFFFFF" }, new[] { "B3261E", "FFFFFF" }, new[] { "F2C230", "1A1A1A" }, new[] { "1E6B3A", "FFFFFF" }, new[] { "FFFFFF", "B3261E" } };

        float maxX = 0f;
        foreach (var f in Flats) maxX = Mathf.Max(maxX, Mathf.Abs(f.Bounds.max.x), Mathf.Abs(f.Bounds.min.x));

        foreach (var f in Flats)
        {
            var b = f.Bounds;
            int style = rng.Next(100) < 15 ? 0 : rng.Next(100) < 55 ? 1 : 2; // none, open, mixed open and glazed
            int pattern = rng.Next(2);
            foreach (int side in new[] { -1, 1 })
            {
                float faceX = side > 0 ? b.max.x : b.min.x;
                if (Mathf.Abs(faceX) > maxX - 0.1f) continue; // the outermost faces look at nothing
                float len = b.size.z;
                // Same bays as the facade texture (SiteLook.BoxMesh wholeBays): a whole number stretched to the wall.
                int bays = Mathf.Max(1, Mathf.RoundToInt(len / 3f));
                float bayWidth = len / bays;
                float bw = Mathf.Min(2.7f, bayWidth - 0.15f);   // balcony length along the wall
                for (int bay = 0; bay < bays; bay++)
                {
                    float zc = b.min.z + (bay + 0.5f) * bayWidth;
                    bool hasBalcony = style != 0 && (bay + pattern) % 2 == 0;
                    bool stackGlazed = style == 2 && rng.NextDouble() < 0.5;
                    for (int s = 1; s < f.Storeys; s++)
                    {
                        float floor = g + s * 3f;
                        if (hasBalcony)
                        {
                            bool glazed = stackGlazed || (style == 2 && rng.NextDouble() < 0.25);
                            float x0 = faceX + side * 0.65f;
                            AddBox(parent, "Balconies", slab, new Vector3(x0, floor - 0.02f, zc), new Vector3(1.3f, 0.16f, bw));
                            if (glazed)
                            {
                                AddBox(parent, "Balconies", f.Facade, new Vector3(x0 + side * 0.02f, floor + 0.55f, zc), new Vector3(1.26f, 0.95f, bw));
                                AddBox(parent, "Balconies", glassM, new Vector3(x0, floor + 1.8f, zc), new Vector3(1.22f, 1.55f, bw - 0.04f));
                            }
                            else
                            {
                                AddBox(parent, "Balconies", railing, new Vector3(faceX + side * 1.28f, floor + 0.56f, zc), new Vector3(0.04f, 1.0f, bw));
                                foreach (int e in new[] { -1, 1 })
                                    AddBox(parent, "Balconies", railing, new Vector3(x0, floor + 0.56f, zc + e * (bw / 2f - 0.02f)), new Vector3(1.26f, 1.0f, 0.04f));
                                if (rng.NextDouble() < 0.25)
                                    AddMesh(parent, "Balconies", dishM, disc, Matrix4x4.TRS(new Vector3(faceX + side * 1.45f, floor + 1.25f, zc + 1.0f),
                                        Quaternion.Euler(0f, 0f, side * -60f), new Vector3(0.6f, 0.05f, 0.6f)));
                            }
                        }
                        // AC outdoor unit beside the window or balcony.
                        if (rng.NextDouble() < 0.18)
                        {
                            float dz = bay % 2 == 0 ? 1.15f : -1.15f;
                            if (hasBalcony)
                                AddBox(parent, "Balconies", ac, new Vector3(faceX + side * 0.3f, floor + 0.35f, zc + dz * 0.85f), new Vector3(0.29f, 0.54f, 0.79f));   // 1 cm under the wall/slab grid: flush faces z-fought
                            else
                                AddBox(parent, "Balconies", ac, new Vector3(faceX + side * 0.16f, floor + 1.7f, zc + dz), new Vector3(0.29f, 0.54f, 0.79f));   // 1 cm under the wall/slab grid: flush faces z-fought
                        }
                    }
                }
            }

            // Roof: chimney, solar water heater, dish. The roof's eave is at the block top.
            float top = b.max.y;
            float rise = HipRise(b.size.x + 1f, b.size.z + 1f, RoofPitch);
            float ridgeX = b.center.x;
            {
                float cz = b.center.z + (float)(rng.NextDouble() - 0.5) * b.size.z * 0.4f;
                float cx = ridgeX + (rng.NextDouble() < 0.5 ? -1 : 1) * b.size.x * 0.15f;
                AddBox(parent, "RoofDetails", chimney, new Vector3(cx, top + rise * 0.6f, cz), new Vector3(0.45f, rise * 0.9f + 1.2f, 0.45f));
            }
            if (rng.NextDouble() < 0.45)
            {
                // Collector on a frame on the slope facing -z, tank across its top.
                float sz = b.center.z + (float)(rng.NextDouble() - 0.5) * b.size.z * 0.5f;
                var c = new Vector3(ridgeX + (rng.NextDouble() < 0.5 ? -1.5f : 1.5f), top + rise * 0.8f + 0.5f, sz);
                AddBox(parent, "RoofDetails", solarPanel, c, new Vector3(1.0f, 0.06f, 2.0f), Quaternion.Euler(-40f, 0f, 0f));
                AddMesh(parent, "RoofDetails", solarTank, tank, Matrix4x4.TRS(c + new Vector3(0f, 0.75f, 0.85f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.5f, 1.6f, 0.5f)));
            }
            if (rng.NextDouble() < 0.55)
            {
                var c = new Vector3(ridgeX + (float)(rng.NextDouble() - 0.5) * 2f, top + rise + 0.4f, b.center.z + (float)(rng.NextDouble() - 0.5) * 4f);
                AddMesh(parent, "RoofDetails", dishM, disc, Matrix4x4.TRS(c, Quaternion.Euler(-60f, 0f, 0f), new Vector3(0.8f, 0.06f, 0.8f)));
                AddBox(parent, "RoofDetails", dishM, c + Vector3.down * 0.45f, new Vector3(0.05f, 0.9f, 0.05f));
            }

            // Shops on the ground floor of every block, along its whole street faces (user request 2026-12-07: ground
            // floors are shops), and on the front face of the blocks at the main road.
            if (b.max.z > layout.NeighbourhoodFrontZ - 0.5f)
                Shopfront(parent, b, Vector3.forward, g, rng, shopWords, signColours, shopGlass, shutter, maxX);
            if (Mathf.Abs(b.max.x) < maxX - 0.1f) Shopfront(parent, b, Vector3.right, g, rng, shopWords, signColours, shopGlass, shutter, maxX, fullLength: true);
            if (Mathf.Abs(b.min.x) < maxX - 0.1f) Shopfront(parent, b, Vector3.left, g, rng, shopWords, signColours, shopGlass, shutter, maxX, fullLength: true);
            if (Mathf.Abs(b.max.x) < maxX - 0.1f) StreetPeople(parent, layout, b, 1, g);
            if (Mathf.Abs(b.min.x) < maxX - 0.1f) StreetPeople(parent, layout, b, -1, g);
        }
    }

    public const float RoofPitch = 0.33f;

    /// <summary>
    /// People on the shop sidewalk of a block face (Blender figures, PeopleKit): a shopkeeper in a doorway and a few
    /// passers-by, only on blocks within 45 m of the plank street, where they can be told apart. Still, so they are
    /// merged and baked like the rest of the street.
    /// </summary>
    static void StreetPeople(Transform parent, Layout layout, Bounds b, int side, float g)
    {
        if (!PeopleKit.Available) return;
        var centre = new Vector2(b.center.x, b.center.z - layout.Gap / 2f);
        if (centre.magnitude > 45f) return;
        var material = PeopleKit.Material();
        float faceX = side > 0 ? b.max.x : b.min.x;
        // Deterministic from the block position, not the shared random stream.
        int seed = Mathf.Abs(Mathf.RoundToInt(b.center.x * 13f + b.center.z * 7f));
        var local = new System.Random(seed);
        float y = g + 0.15f;
        // Shopkeeper in a doorway, facing the street.
        float zk = Mathf.Lerp(b.min.z + 1.5f, b.max.z - 1.5f, (float)local.NextDouble());
        // Full figures near the plank street, the reduced ones farther along.
        System.Func<string, float, float, Mesh> mesh = (name, x, z) =>
            new Vector2(x, z - layout.Gap / 2f).magnitude < 15f ? PeopleKit.Mesh(name) : PeopleKit.FarMesh(name);
        AddMesh(parent, "People", material, mesh("Shopkeeper", faceX, zk),
            Matrix4x4.TRS(new Vector3(faceX + side * 0.45f, y, zk), Quaternion.LookRotation(new Vector3(side, 0f, 0f)), Vector3.one));
        int others = 1 + local.Next(2);
        for (int i = 0; i < others; i++)
        {
            float z = Mathf.Lerp(b.min.z + 1f, b.max.z - 1f, (float)local.NextDouble());
            if (Mathf.Abs(z - zk) < 1.2f) z += 2.4f;
            var model = PeopleKit.Standing[local.Next(PeopleKit.Standing.Length)];
            // Facing along the sidewalk or towards the shop window, a little turned; within 0.45 m of the shop face: the
            // parked cars take the curb half of the sidewalk and the walkers pass between them and these people.
            float yaw = local.NextDouble() < 0.5 ? (local.NextDouble() < 0.5 ? 0f : 180f) : (side > 0 ? -90f : 90f);
            yaw += (float)(local.NextDouble() - 0.5) * 40f;
            AddMesh(parent, "People", material, mesh(model, faceX, z),
                Matrix4x4.TRS(new Vector3(faceX + side * (0.3f + (float)local.NextDouble() * 0.15f), y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one));
        }
    }

    /// <summary>The Blender shop interior for a sign word.</summary>
    static string ShopKind(string word)
    {
        switch (word)
        {
            case "ECZANE": return "eczane";
            case "KUAFÖR": case "TERZİ": case "BERBER": return "kuafor";
            case "FIRIN": case "LOKANTA": case "PASTANE": case "BÜFE": return "cafe";
            case "EMLAK": case "SİGORTA": case "OPTİK": case "TELEFONCU": return "emlak";
            default: return "market";
        }
    }

    static void Shopfront(Transform parent, Bounds b, Vector3 normal, float g, System.Random rng, string[] words, string[][] colours,
        Material glass, Material shutter, float maxX, bool fullLength = false)
    {
        bool alongX = Mathf.Abs(normal.z) > 0.5f;
        float width = alongX ? b.size.x : fullLength ? b.size.z : Mathf.Min(b.size.z, 10f);
        float faceCoord = alongX ? b.max.z : (normal.x > 0f ? b.max.x : b.min.x);
        // Along the face: from its start (the main-road end for the side faces).
        float a0 = alongX ? b.min.x : b.max.z - width;
        int shops = Mathf.Max(1, Mathf.RoundToInt(width / 6.5f));
        float w = width / shops;
        for (int i = 0; i < shops; i++)
        {
            float a = a0 + w * (i + 0.5f);
            Vector3 P(float along, float y, float outward) => alongX
                ? new Vector3(along, y, faceCoord + outward)
                : new Vector3(faceCoord + normal.x * outward, y, along);
            Vector3 S(float along, float y, float depth) => alongX ? new Vector3(along, y, depth) : new Vector3(depth, y, along);
            // Rendered signs (Tools/signs.py) when present: real typefaces and varied layouts (user feedback
            // 2026-12-08: the pixel-font signs looked uniform). The word picks the shop interior.
            var signs = SiteLook.ShopSigns();
            SiteLook.SignEntry signEntry = signs != null ? signs[rng.Next(signs.Length)] : null;
            string word = signEntry != null ? signEntry.word : words[rng.Next(words.Length)];
            // Heights: everything stays under the first-floor balcony slab (its bottom is 2.90 m above the street;
            // user feedback 2026-12-08: balconies sat over the signs). Glass 0.15-2.15, shutter box 2.25-2.43,
            // sign board 2.45-2.88.
            AddBox(parent, "Shops", glass, P(a, g + 0.15f + 1.0f, 0.04f), S(w - 0.6f, 2.0f, 0.08f));
            // The lit interior rendered in Blender, on a quad just in front of the glass.
            var window = SiteLook.ShopWindowMat(ShopKind(word));
            if (window != null)
                AddMesh(parent, "ShopWindows", window, Quad(w - 0.6f, 1.95f),
                    Matrix4x4.TRS(P(a, g + 0.15f + 0.98f, 0.11f), Quaternion.LookRotation(-normal), Vector3.one));   // 3 cm off the glass: 5 mm z-fought past 100 m
            // Roller shutter, rolled up into its box with only its bottom slat showing: every shop is open, the
            // interior must be seen (user feedback 2026-12-07: a closed shutter read as a shop without an inside).
            float down = 0.06f + (float)rng.NextDouble() * 0.06f;
            rng.NextDouble();   // keeps the random stream the same length as before
            AddBox(parent, "Shops", shutter, P(a, g + 2.25f - down / 2f, 0.1f), S(w - 0.5f, down, 0.04f));
            AddBox(parent, "Shops", shutter, P(a, g + 2.34f, 0.14f), S(w - 0.4f, 0.18f, 0.22f));
            // Sign board above: a board box in the sign's colour and the face on it (12:1, centred, as wide as fits).
            const float boardH = 0.43f;
            var boardCentre = P(a, g + 2.665f, 0.2f);
            if (signEntry != null)
            {
                ColorUtility.TryParseHtmlString("#" + signEntry.board, out var boardColour);
                AddBox(parent, "Shops", M("SignBoard" + signEntry.board, boardColour, 0.3f), boardCentre - normal * 0.05f, S(w - 0.3f, boardH, 0.1f));
                float faceW = Mathf.Min(w - 0.4f, 12f * (boardH - 0.03f));
                float faceH = faceW / 12f;
                AddMesh(parent, "ShopSigns", SiteLook.SignFaceMat(signEntry), Quad(faceW, faceH),
                    Matrix4x4.TRS(boardCentre + normal * 0.035f, Quaternion.LookRotation(-normal), Vector3.one));   // 3.5 cm proud (was 1.5; near clip 0.05)
                if (!string.IsNullOrEmpty(signEntry.accent))
                {
                    ColorUtility.TryParseHtmlString("#" + signEntry.accent, out var accent);
                    AddBox(parent, "Shops", M("SignAccent" + signEntry.accent, accent, 0.3f),
                        P(a, g + 2.465f, 0.21f), S(w - 0.3f, 0.035f, 0.02f));
                }
            }
            else
            {
                var col = word == "ECZANE" ? new[] { "B3261E", "FFFFFF" } : colours[rng.Next(colours.Length)];
                var sign = SiteLook.SignMat($"Sign_{word}_{col[0]}", word, col[0], col[1]);
                var back = M("SignBack", new Color(0.2f, 0.2f, 0.22f));
                AddBox(parent, "Shops", back, boardCentre - normal * 0.05f, S(w - 0.3f, boardH, 0.1f));
                AddMesh(parent, "ShopSigns", sign, Quad(w - 0.3f, boardH),
                    Matrix4x4.TRS(boardCentre + normal * 0.035f, Quaternion.LookRotation(-normal), Vector3.one));   // 3.5 cm proud (was 1.5; near clip 0.05)
            }
        }
    }

    // ---------------------------------------------------------------- construction site

    /// <summary>
    /// The two frames (construction-site FACTS and street-view-notes 13): rusty starter bars on the top slabs (none
    /// at the plank ends), orange hollow-brick infill on the lower floors of the trainee's building, steel props under
    /// the opposite top slab, a plywood stack and a brick pallet at the back of the trainee's slab (well clear of the
    /// walk to the plank), and a blue metal hoarding with a banner around both sites at street level.
    /// </summary>
    static void ConstructionSite(Layout layout, Transform near, Transform far)
    {
        float g = layout.Ground;
        var rebar = M("Rebar", new Color(0.36f, 0.2f, 0.12f), 0.25f);
        var brick = M("Brick", new Color(0.72f, 0.42f, 0.29f));
        var prop = M("PropSteel", new Color(0.35f, 0.42f, 0.55f), 0.35f);
        var plywood = M("Plywood", new Color(0.78f, 0.6f, 0.25f));
        var pallet = M("Pallet", new Color(0.5f, 0.38f, 0.24f));
        var hoarding = M("Hoarding", new Color(0.22f, 0.33f, 0.5f), 0.3f);
        var banner = SiteLook.SignMat("Sign_KentselDonusum", "KENTSEL DÖNÜŞÜM PROJESİ", "F4F1E8", "1F4E9A");
        var safety = SiteLook.SignMat("Sign_IsGuvenligi", "BARET TAKMADAN GİRMEYİNİZ", "F2C230", "1A1A1A");
        float columnX = layout.RowHalf - 0.4f;

        // Starter bars: on the top slab of both frames, except the middle front column of each (the plank rests
        // there). The Blender starters and the DESIGN 14 slab props when they are in the project, else boxes.
        var rng = new System.Random(21);
        if (ScenePropKit.Available) SlabProps(layout, near, far);
        else foreach (var (root, zFront, zBack) in new[] { (near, 0f, -12f), (far, layout.Gap, layout.Gap + 5f) })
        {
            float inward = Mathf.Sign(zBack - zFront) * 0.2f;
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = 0; iz <= 2; iz++)
                {
                    if (ix == 0 && iz == 0) continue;
                    float z = Mathf.Lerp(zFront, zBack, iz / 2f) + (iz == 0 ? inward : iz == 2 ? -inward : 0f);
                    float x = ix * columnX;
                    foreach (var (dx, dz) in new[] { (-0.13f, -0.13f), (0.13f, -0.13f), (-0.13f, 0.13f), (0.13f, 0.13f) })
                    {
                        float hgt = 0.8f + (float)rng.NextDouble() * 0.45f;
                        var tilt = Quaternion.Euler((float)(rng.NextDouble() - 0.5) * 8f, 0f, (float)(rng.NextDouble() - 0.5) * 8f);
                        AddBox(root, "StarterBars", rebar, new Vector3(x + dx, hgt / 2f, z + dz), new Vector3(0.022f, hgt, 0.022f), tilt);
                    }
                }
        }

        // Brick infill: the ground floor of the trainee's building on its back and both sides (a door left open on
        // one side), and half-built courses on the first floor's back wall.
        float groundTop = g + 2.75f;
        AddBox(near, "Infill", brick, new Vector3(0f, g + 1.375f, -11.9f), new Vector3(2f * columnX - 0.4f, 2.75f, 0.2f));
        foreach (int s in new[] { -1, 1 })
        {
            float x = s * columnX;
            AddBox(near, "Infill", brick, new Vector3(x, g + 1.375f, -8.9f), new Vector3(0.2f, 2.75f, 5.6f));
            if (s > 0) AddBox(near, "Infill", brick, new Vector3(x, g + 1.375f, -3.4f), new Vector3(0.2f, 2.75f, 5f));
            else
            {
                AddBox(near, "Infill", brick, new Vector3(x, g + 1.375f, -4.5f), new Vector3(0.2f, 2.75f, 2.8f));
                AddBox(near, "Infill", brick, new Vector3(x, groundTop - 0.35f, -1.8f), new Vector3(0.2f, 0.7f, 2.6f));
            }
        }
        AddBox(near, "Infill", brick, new Vector3(0f, g + 3f + 0.6f, -11.9f), new Vector3(2f * columnX - 0.4f, 1.2f, 0.2f));

        bool kit = PropKit.Available;
        // Props under the opposite frame's top slab (it was poured last), on a grid.
        for (float x = -2.8f; x <= 2.81f; x += 1.4f)
            for (float z = layout.Gap + 0.9f; z < layout.Gap + 4.3f; z += 1.2f)
            {
                if (kit)
                {
                    // Blender steel prop, 2.75 m from the floor slab top (-3 m) to under the top slab (-0.25 m).
                    float turn = (x * 37f + z * 11f) % 360f;
                    AddMesh(far, "Props", PropKit.Material(), PropKit.Mesh("SteelProp"),
                        Matrix4x4.TRS(new Vector3(x, -3f, z), Quaternion.Euler(0f, turn, 0f), Vector3.one));
                    continue;
                }
                AddBox(far, "Props", prop, new Vector3(x, -3f + 1.375f, z), new Vector3(0.06f, 2.75f, 0.06f));
                AddBox(far, "Props", prop, new Vector3(x, -0.27f, z), new Vector3(0.15f, 0.04f, 0.15f));
            }

        if (kit)
        {
            // Blender props. At the back of the trainee's slab (at least 6 m behind the start spot), and on the opposite
            // slab where the trainee looks while crossing, clear of the plank's landing (x = 0, first metre).
            var m = PropKit.Material();
            void Put(Transform root, string model, float x, float z, float yaw)
                => AddMesh(root, "SiteProps", m, PropKit.Mesh(model), Matrix4x4.TRS(new Vector3(x, 0f, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one));
            Put(near, "PlywoodStack", -2.4f, -9.6f, 3f);
            Put(near, "BrickPallet", 2.5f, -10.2f, -4f);
            Put(near, "CementBags", 2.3f, -8.6f, 9f);
            Put(far, "BrickPallet", 2.4f, layout.Gap + 3.7f, 7f);
            Put(far, "CementBags", -2.3f, layout.Gap + 3.9f, -6f);
            Put(far, "RebarBundle", 0.2f, layout.Gap + 4.55f, 90f);
            Put(far, "MortarTub", -1.5f, layout.Gap + 2.0f, 0f);
        }
        else
        {
            // Materials at the back of the trainee's slab, at least 6 m behind the start spot.
            AddBox(near, "SlabStock", plywood, new Vector3(-2.4f, 0.18f, -9.6f), new Vector3(1.22f, 0.36f, 2.44f));
            AddBox(near, "SlabStock", pallet, new Vector3(2.5f, 0.06f, -10.2f), new Vector3(1.1f, 0.12f, 1.1f));
            AddBox(near, "SlabStock", brick, new Vector3(2.5f, 0.57f, -10.2f), new Vector3(1.0f, 0.9f, 1.0f));
        }

        // Hoarding at street level: blue profiled sheet, 2.2 m, on the street fronts and the side-street faces.
        foreach (var (root, zFront, zBack, faceSign) in new[] { (near, -0.05f, -12f, 1), (far, layout.Gap + 0.05f, layout.Gap + 5f, -1) })
        {
            float hz = zFront;
            AddBox(root, "Hoarding", hoarding, new Vector3(0f, g + 1.1f, hz), new Vector3(2f * layout.RowHalf, 2.2f, 0.05f));
            foreach (int s in new[] { -1, 1 })
            {
                float zc = (zFront + zBack) / 2f;
                AddBox(root, "Hoarding", hoarding, new Vector3(s * (layout.RowHalf + 0.03f), g + 1.1f, zc), new Vector3(0.05f, 2.2f, Mathf.Abs(zBack - zFront)));
            }
            var n = new Vector3(0f, 0f, faceSign);
            AddMesh(root, "HoardingSigns", banner, Quad(4.6f, 0.9f), Matrix4x4.TRS(new Vector3(-0.8f, g + 1.35f, hz + faceSign * 0.035f), Quaternion.LookRotation(-n), Vector3.one));
            AddMesh(root, "HoardingSigns", safety, Quad(1.8f, 0.45f), Matrix4x4.TRS(new Vector3(2.6f, g + 1.5f, hz + faceSign * 0.035f), Quaternion.LookRotation(-n), Vector3.one));
        }
    }

    /// <summary>
    /// DESIGN 14 on the slabs (Tools/Blender/scene_props.py models): rebar starters on the column tops, capped and bare,
    /// one column already cast a little higher (`weather`); a torn plastic sheet snagged on a bar end, flapping
    /// (`weather`); the work left behind - a helmet, a stopped mixer, a wheelbarrow, a shovel, a trowel, a hammer and a
    /// rubber bucket (`alone`); a blue tarp tied between two steel props behind the trainee (`dirty`); torn hazard tape
    /// at the slab edge beside the plank start, its loose end flapping (`must_cross`). Still props are merged into one
    /// static, baked mesh per slab; the cloth strips are their own renderers with the vertex wind. Nothing stands in
    /// the 2.4 m walk lane (<see cref="ClearOfLane"/> moves a prop sideways if its footprint would reach it).
    /// </summary>
    static void SlabProps(Layout layout, Transform near, Transform far)
    {
        var palette = ScenePropKit.Material();
        float columnX = layout.RowHalf - 0.4f;
        var rng = new System.Random(21);
        var bareStarters = ScenePropKit.Mesh("RebarStarters_Bare");
        Vector3 snag = Vector3.zero;
        foreach (var (root, zFront, zBack) in new[] { (near, 0f, -12f), (far, layout.Gap, layout.Gap + 5f) })
        {
            float inward = Mathf.Sign(zBack - zFront) * 0.2f;
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = 0; iz <= 2; iz++)
                {
                    if (ix == 0 && iz == 0) continue;
                    float z = Mathf.Lerp(zFront, zBack, iz / 2f) + (iz == 0 ? inward : iz == 2 ? -inward : 0f);
                    float x = ix * columnX;
                    bool nearSlab = root == near;
                    // Left front column on the trainee's slab: bare, the plastic sheet hangs on it. Right back-middle:
                    // a column stub cast 0.4 m higher, capped starters on its top.
                    bool snagColumn = nearSlab && ix == -1 && iz == 0;
                    bool stub = nearSlab && ix == 1 && iz == 1;
                    bool capped = !snagColumn && (stub || (ix + iz + (nearSlab ? 0 : 1)) % 2 == 0);
                    float top = 0f;
                    float yaw = (rng.Next(2) * 90f) + (float)(rng.NextDouble() - 0.5) * 10f;
                    if (stub)
                    {
                        top = 0.4f;
                        AddMesh(root, "SlabProps", palette, ScenePropKit.Mesh("ColumnStub_30x50"), Matrix4x4.TRS(new Vector3(x, top, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one));
                    }
                    var matrix = Matrix4x4.TRS(new Vector3(x, top, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one);
                    AddMesh(root, "StarterBars", palette, capped ? ScenePropKit.Mesh("RebarStarters_Capped") : bareStarters, matrix);
                    if (snagColumn) snag = BarEnd(bareStarters, matrix, towardsX: 1f);
                }
        }

        // `alone`: work left behind, beside and behind the start spot, all outside the walk lane.
        void Put(string model, float x, float z, float yaw)
        {
            var mesh = ScenePropKit.Mesh(model);
            var matrix = ClearOfLane(mesh, Matrix4x4.TRS(new Vector3(x, 0f, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one));
            AddMesh(near, "SlabProps", palette, mesh, matrix);
        }
        Put("WorkHelmet_OnSide", -1.75f, -1.4f, 30f);
        Put("RubberBucket", -2.5f, -2.1f, 0f);
        Put("Trowel", -2.1f, -2.65f, 60f);
        Put("Wheelbarrow", -2.7f, -3.9f, 200f);
        Put("ConcreteMixer_Small", 2.9f, -4.3f, -110f);
        Put("Shovel", 2.1f, -3.3f, 80f);
        Put("Hammer", 1.8f, -1.9f, 20f);

        // `must_cross`: the hazard tape ran across the plank start; it is torn there. What is left runs from a stake
        // beside the plank (x = 1.7, just behind the edge) back along the slab to a stake 3 m away; the loose end
        // hangs from the stake at the plank (the model's +x stake, 2 cm out from its top).
        Vector3 nearStake = new Vector3(1.7f, 0f, -0.3f), farStake = new Vector3(3.6f, 0f, -2.6f);
        Vector3 along = (nearStake - farStake).normalized;   // the model's +x
        var tapeRotation = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
        Vector3 tapeCentre = (nearStake + farStake) / 2f;
        AddMesh(near, "SlabProps", palette, ScenePropKit.Mesh("HazardTape_Run"), Matrix4x4.TRS(tapeCentre, tapeRotation, Vector3.one));
        WindProp("HazardTapeLooseEnd", "HazardTape_LooseEnd", near, tapeCentre + tapeRotation * new Vector3(1.52f, 0.92f, 0f), tapeRotation);

        // `weather`: the torn plastic sheet, snagged on a bar end of the bare starters at the left front column.
        WindProp("PlasticSheet", "PlasticSheet_Torn", near, snag, Quaternion.Euler(0f, 180f, 0f));

        // `dirty`: the blue tarp behind the trainee, its top corners tied to two steel props, the lower left corner
        // to a bar of a bare starter cage; the torn lower right corner flaps free. It faces the trainee's back.
        Vector3 tarp = new Vector3(0f, 2.1f, -7.3f);
        var tarpRotation = Quaternion.identity;
        WindProp("BlueTarp", "BlueTarp_Tied", near, tarp, tarpRotation);
        foreach (var tie in new[] { new Vector3(-1.24f, 0.10f, -0.02f), new Vector3(1.26f, 0.02f, -0.02f) })
        {
            Vector3 post = tarp + tarpRotation * tie;
            AddMesh(near, "SlabProps", PropKit.Material(), PropKit.Mesh("SteelProp"), Matrix4x4.TRS(new Vector3(post.x, 0f, post.z - 0.04f), Quaternion.identity, Vector3.one));
        }
        Vector3 lowTie = tarp + tarpRotation * new Vector3(-1.10f, -1.63f, 0.42f);
        AddMesh(near, "StarterBars", palette, bareStarters, Matrix4x4.TRS(new Vector3(lowTie.x + 0.1f, 0f, lowTie.z + 0.2f), Quaternion.Euler(0f, 90f, 0f), Vector3.one));
    }

    /// <summary>The top of the bar end farthest along x (sign of towardsX) of a starter cage placed by the matrix.</summary>
    static Vector3 BarEnd(Mesh mesh, Matrix4x4 matrix, float towardsX)
    {
        var vertices = mesh.vertices;
        float top = float.MinValue;
        foreach (var v in vertices) top = Mathf.Max(top, matrix.MultiplyPoint3x4(v).y);
        Vector3 best = matrix.MultiplyPoint3x4(vertices[0]);
        float bestX = float.MinValue;
        foreach (var v in vertices)
        {
            var p = matrix.MultiplyPoint3x4(v);
            if (p.y < top - 0.03f) continue;
            if (p.x * towardsX > bestX) { bestX = p.x * towardsX; best = p; }
        }
        return best;
    }

    /// <summary>
    /// Moves a prop sideways, if needed, so its footprint stays out of the walk lane (|x| under 1.25 m from 5.2 m behind
    /// the slab edge to the far slab; the test allows 1.2 m).
    /// </summary>
    static Matrix4x4 ClearOfLane(Mesh mesh, Matrix4x4 matrix)
    {
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue;
        foreach (var v in mesh.vertices)
        {
            var p = matrix.MultiplyPoint3x4(v);
            minX = Mathf.Min(minX, p.x);
            maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.z);
        }
        const float lane = 1.25f;
        if (maxX <= -lane || minX >= lane) return matrix;
        Vector3 centre = matrix.GetColumn(3);
        float shift = centre.x >= 0f ? lane - minX : -lane - maxX;
        return Matrix4x4.Translate(new Vector3(shift, 0f, 0f)) * matrix;
    }

    /// <summary>A cloth strip with the vertex wind: its own renderer (it moves), no shadows, lit by light probes.</summary>
    static void WindProp(string name, string model, Transform parent, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation);
        go.AddComponent<MeshFilter>().sharedMesh = ScenePropKit.Mesh(model);
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ScenePropKit.WindMaterial();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        GameObjectUtility.SetStaticEditorFlags(go, 0);
    }

    // ---------------------------------------------------------------- OSB

    /// <summary>
    /// OSB details (osb-industrial FACTS, street-view-notes 3, 10-12): coloured trim bands at the top of the halls,
    /// ribbon windows on the office blocks, company signs facing the neighbourhood, and in front of the lit factory a
    /// yard with a concrete plinth and mesh fence, a blue sliding gate, a guard booth and two parked lorries.
    /// </summary>
    static void Osb(Layout layout, Transform osb, System.Random rng)
    {
        float g = layout.Ground;
        var trimRed = M("OsbTrimRed", new Color(0.69f, 0.19f, 0.16f));
        var trimBlue = M("OsbTrimBlue", new Color(0.18f, 0.37f, 0.66f));
        var officeGlass = M("OfficeGlass", new Color(0.12f, 0.2f, 0.32f), 0.85f);
        var concrete = M("Concrete", new Color(0.55f, 0.55f, 0.53f));
        var fence = M("FenceMesh", new Color(0.36f, 0.45f, 0.38f));
        var post = M("FencePost", new Color(0.3f, 0.38f, 0.32f));
        var gate = M("GateBlue", new Color(0.18f, 0.37f, 0.66f), 0.35f);
        var booth = M("BoothWhite", new Color(0.85f, 0.85f, 0.83f));
        var trailer = M("TruckWhite", new Color(0.85f, 0.86f, 0.88f));
        var cab = M("TruckCabRed", new Color(0.6f, 0.12f, 0.1f), 0.5f);
        var tyre = M("Tyre", new Color(0.06f, 0.06f, 0.06f));
        string[] companies = { "METAL SANAYİ", "PLASTİK", "AMBALAJ", "LOJİSTİK", "TEKSTİL", "OTOMOTİV YAN SANAYİ", "MAKİNA", "KABLO" };
        string[][] colours = { new[] { "FFFFFF", "1F4E9A" }, new[] { "1F4E9A", "FFFFFF" }, new[] { "B3261E", "FFFFFF" }, new[] { "2B2B2B", "F2C230" } };

        foreach (var h in Halls)
        {
            var b = h.Bounds;
            if (h.Office)
            {
                for (float y = g + 1.2f; y < b.max.y - 1.5f; y += 3.6f)
                    AddBox(osb, "HallDetails", officeGlass, new Vector3(b.center.x, y + 0.8f, b.min.z - 0.03f), new Vector3(b.size.x - 1.2f, 1.6f, 0.08f));
                continue;
            }
            if (rng.NextDouble() < 0.7)
                AddBox(osb, "HallDetails", rng.NextDouble() < 0.5 ? trimRed : trimBlue, new Vector3(b.center.x, b.max.y - 0.45f, b.center.z), new Vector3(b.size.x + 0.16f, 0.9f, b.size.z + 0.16f));   // 8 cm proud: 4 cm z-fought at 150 m
            if (rng.NextDouble() < 0.55 && b.size.x > 18f)
            {
                string word = companies[rng.Next(companies.Length)];
                var col = colours[rng.Next(colours.Length)];
                var sign = SiteLook.SignMat($"Sign_{word.Replace(' ', '_')}_{col[0]}", word, col[0], col[1]);
                float sw = Mathf.Min(b.size.x * 0.6f, 14f);
                AddMesh(osb, "HallSigns", sign, Quad(sw, sw / 4f),
                    Matrix4x4.TRS(new Vector3(b.center.x, b.max.y - 1.4f - sw / 8f, b.min.z - 0.06f), Quaternion.LookRotation(Vector3.forward), Vector3.one));
            }
        }

        // The factory yard in front of the lit factory: fence line just behind the far sidewalk, gate opposite the trainee.
        float fz = layout.MainRoadZ + layout.MainRoadWidth / 2f + 3.3f;
        float gateFrom = 6f, gateTo = 13f;
        foreach (var (from, to) in new[] { (-11f, gateFrom), (gateTo + 3f, 42f) })
        {
            AddBox(osb, "YardFence", concrete, new Vector3((from + to) / 2f, g + 0.25f, fz), new Vector3(to - from, 0.5f, 0.22f));
            AddBox(osb, "YardFence", fence, new Vector3((from + to) / 2f, g + 1.3f, fz), new Vector3(to - from, 1.6f, 0.02f));
            for (float x = from; x <= to + 0.01f; x += 2.5f)
                AddBox(osb, "YardFence", post, new Vector3(x, g + 1.05f, fz), new Vector3(0.07f, 2.1f, 0.07f));
        }
        // Sliding gate, half open (it slides behind the fence towards +x), and the guard booth beside the opening.
        AddBox(osb, "YardFence", gate, new Vector3(gateFrom + 5.5f, g + 1.0f, fz + 0.25f), new Vector3(7f, 1.8f, 0.06f));
        AddBox(osb, "YardFence", booth, new Vector3(gateTo + 1.5f, g + 1.3f, fz + 2f), new Vector3(2.4f, 2.6f, 2.4f));
        AddBox(osb, "YardFence", officeGlass, new Vector3(gateTo + 1.5f, g + 1.7f, fz + 0.78f), new Vector3(2f, 0.9f, 0.04f));
        AddBox(osb, "YardFence", trimBlue, new Vector3(gateTo + 1.5f, g + 2.7f, fz + 2f), new Vector3(2.8f, 0.2f, 2.8f));

        // Bars over the lit factory's window band (SiteGreyboxBuilder "FactoryWindows": 40 x 3.5 m, front at z 69.85):
        // without them it read as a blank yellow board.
        var bar = M("FactoryWindowBars", new Color(0.2f, 0.21f, 0.23f), 0.3f);
        const float bandX = 14f, bandWidth = 40f, bandY = 13f, bandHeight = 3.5f, barZ = 69.8f;
        for (int i = 0; i <= 16; i++)
            AddBox(osb, "FactoryBars", bar, new Vector3(bandX - bandWidth / 2f + i * bandWidth / 16f, g + bandY, barZ), new Vector3(i % 4 == 0 ? 0.3f : 0.12f, bandHeight, 0.12f));
        foreach (float y in new[] { -bandHeight / 2f, bandHeight * 0.18f, bandHeight / 2f })
            AddBox(osb, "FactoryBars", bar, new Vector3(bandX, g + bandY + y, barZ - 0.02f), new Vector3(bandWidth + 0.3f, 0.14f, 0.12f));

        foreach (var hall in Halls) BuildingShade(osb, hall.Bounds, g);
        BuildingShade(osb, new Bounds(new Vector3(14f, g + 9f, 84f), new Vector3(46f, 18f, 28f)), g);   // the lit factory
        GroundShade(osb, new Vector3(-42f, g + 0.05f, 62f), Quaternion.identity, 6f, 6f);                // the water tower

        // Two lorries parked in the yard.
        foreach (var (x, z) in new[] { (4f, 52f), (24f, 50f) })
        {
            var rot = Quaternion.Euler(0f, 90f, 0f);
            var p = new Vector3(x, g, z);
            GroundShade(osb, p + rot * new Vector3(0f, 0.05f, 0f), rot, 5.4f, 21f);
            AddBox(osb, "YardLorries", trailer, p + rot * new Vector3(0f, 2.3f, -1.5f), new Vector3(2.5f, 3.2f, 13.6f), rot);
            AddBox(osb, "YardLorries", cab, p + rot * new Vector3(0f, 1.75f, 6.6f), new Vector3(2.45f, 2.7f, 2.3f), rot);
            for (float wz = -6f; wz <= 7f; wz += 2.6f)
                foreach (int s in new[] { -1, 1 })
                    AddBox(osb, "YardLorries", tyre, p + rot * new Vector3(s * 1.1f, 0.5f, wz), new Vector3(0.35f, 1f, 1f), rot);
        }
    }
}
