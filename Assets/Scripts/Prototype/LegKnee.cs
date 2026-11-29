using UnityEngine;

/// <summary>
/// A trouser leg with a knee (user headset verdict 2026-12-20: "the legs look like sticks", each leg one straight tube
/// from the hem to the hip, so a step opened them like a pair of compasses). The leg model (Tools/Blender/boots.py
/// build_leg: a unit-length leg along +y from the hem at 0 to the hip joint at 1, the knee section at 0.50, front +z)
/// is skinned at runtime to two bones, as <see cref="GloveCuff"/> does for the glove: the shin (hem to knee) and the
/// thigh (knee to hip), blended over <see cref="Blend"/> either side of the knee. The bones are children of the body
/// root (unscaled), each stretched along its own +y to its segment's length, so the mesh keeps its girth. The knee comes
/// from a two-bone solve (<see cref="SolveKnee"/>): bent forward along the boot's heading, segment lengths from the
/// standing leg (slightly bent at rest), with a soft limit near full reach (the leg straightens smoothly and then
/// stretches a little; it never bends backwards or snaps straight). The LegLeft/LegRight transform itself keeps its
/// straight hem-to-hip pose (its renderer is switched off with forceRenderingOff, so <see cref="FeetStandIn.Hidden"/>
/// cannot bring the straight leg back). Built once, on first use, only when the leg has a mesh.
/// </summary>
public sealed class LegKnee
{
    /// <summary>The knee's height on the unit leg model (boots.py: the knee section, standing forward, at 0.50).</summary>
    public const float KneeAt = 0.5f;
    /// <summary>Half the skin blend at the knee, unit leg heights (about 4 cm on a 0.8 m leg).</summary>
    public const float Blend = 0.05f;
    /// <summary>
    /// The two segments together are this much longer than the standing leg's hem-to-hip distance: about 12 degrees of
    /// knee bend standing (a person standing relaxed does not lock the knee), straight a little before a long stride.
    /// </summary>
    public const float RestSlack = 1.004f;
    /// <summary>Soft IK (A. Nicholas, "Soft IK"): past this part of the full length the reach eases in exponentially, so
    /// the knee straightens without the snap of a plain two-bone solve; beyond full length both segments stretch.</summary>
    public const float Soft = 0.99f;

    public Transform Thigh { get; private set; }
    public Transform Shin { get; private set; }
    public SkinnedMeshRenderer Renderer { get; private set; }

    /// <summary>
    /// Skins the leg's mesh to a shin and a thigh bone under the body root, or returns null when the leg has no mesh (the
    /// test stand-ins) or the mesh cannot be read.
    /// </summary>
    public static LegKnee Build(Transform leg, Transform body, string name)
    {
        if (leg == null || body == null) return null;
        var filter = leg.GetComponent<MeshFilter>();
        var source = leg.GetComponent<MeshRenderer>();
        if (filter == null || source == null || filter.sharedMesh == null) return null;
        var sharedMesh = filter.sharedMesh;
        if (Application.isPlaying && !sharedMesh.isReadable) return null;   // Leg.fbx is imported readable for this
        var mesh = Object.Instantiate(sharedMesh);
        mesh.name = sharedMesh.name + " (knee skinned)";
        Vector3[] vertices = mesh.vertices;
        if (vertices.Length == 0)
        {
            if (Application.isPlaying) Object.Destroy(mesh); else Object.DestroyImmediate(mesh);
            return null;
        }
        var weights = new BoneWeight[vertices.Length];
        for (int v = 0; v < vertices.Length; v++)
        {
            float shin = ShinWeight(vertices[v].y);
            weights[v] = new BoneWeight { boneIndex0 = 0, weight0 = shin, boneIndex1 = 1, weight1 = 1f - shin };
        }
        mesh.boneWeights = weights;
        // Bind space = the unit leg's own space: the shin bone at the hem, the thigh bone at the knee, both along +y.
        mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(new Vector3(0f, -KneeAt, 0f)) };

        var knee = new LegKnee();
        knee.Shin = new GameObject(name + "Shin").transform;
        knee.Thigh = new GameObject(name + "Thigh").transform;
        knee.Shin.SetParent(body, false);
        knee.Thigh.SetParent(body, false);
        var go = new GameObject(name + "Skinned");
        go.transform.SetParent(body, false);
        var skinned = go.AddComponent<SkinnedMeshRenderer>();
        skinned.sharedMesh = mesh;
        skinned.bones = new[] { knee.Shin, knee.Thigh };
        skinned.rootBone = body;
        skinned.sharedMaterials = source.sharedMaterials;
        skinned.shadowCastingMode = source.shadowCastingMode;
        skinned.receiveShadows = source.receiveShadows;
        skinned.lightProbeUsage = source.lightProbeUsage;
        skinned.quality = SkinQuality.Bone2;
        // In the body's space: the legs reach at most a stride and a hip height from the root.
        skinned.localBounds = new Bounds(new Vector3(0f, 0.55f, 0f), new Vector3(1.4f, 1.4f, 1.6f));
        skinned.enabled = source.enabled;
        source.forceRenderingOff = true;
        knee.Renderer = skinned;
        return knee;
    }

    /// <summary>How much of a vertex at this unit leg height follows the shin, 0-1 (smooth over the knee).</summary>
    public static float ShinWeight(float y) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(KneeAt - Blend, KneeAt + Blend, y));

    /// <summary>Poses the bones: the shin from the hem to the knee, the thigh from the knee to the hip, fronts along `forward`.</summary>
    public void Pose(Vector3 hem, Vector3 knee, Vector3 hip, Vector3 forward)
    {
        PoseBone(Shin, hem, knee, forward, KneeAt);
        PoseBone(Thigh, knee, hip, forward, 1f - KneeAt);
    }

    static void PoseBone(Transform bone, Vector3 from, Vector3 to, Vector3 forward, float unitLength)
    {
        Vector3 up = to - from;
        float length = up.magnitude;
        up = length > 1e-5f ? up / length : Vector3.up;
        Vector3 front = Vector3.ProjectOnPlane(forward, up);
        if (front.sqrMagnitude < 1e-6f) front = Vector3.ProjectOnPlane(Vector3.forward, up);
        bone.SetPositionAndRotation(from, Quaternion.LookRotation(front.normalized, up));
        bone.localScale = new Vector3(1f, Mathf.Max(1e-3f, length / unitLength), 1f);
    }

    /// <summary>
    /// The knee for a hip and a hem point (any one space): two segments of `thigh` and `shin` metres, bent towards
    /// `forward` (taken square to the hip-hem line). Near full reach the reach eases in (<see cref="Soft"/>) and beyond
    /// it both segments stretch by `stretch` so the hem still meets the boot. Public for tests.
    /// </summary>
    public static Vector3 SolveKnee(Vector3 hip, Vector3 hem, Vector3 forward, float thigh, float shin, out float stretch)
    {
        Vector3 d = hip - hem;
        float c = d.magnitude;
        float total = thigh + shin;
        stretch = 1f;
        if (c < 1e-5f || total < 1e-5f) return hem + Vector3.up * shin;
        Vector3 dir = d / c;
        float soft = Soft * total;
        float reach = c;
        if (c > soft) reach = soft + (total - soft) * (1f - Mathf.Exp(-(c - soft) / (total - soft)));
        stretch = c / reach;
        float a = thigh * stretch, b = shin * stretch;
        // From the hem along the line, and out towards the front (law of cosines with the stretched segments).
        float along = (b * b - a * a + c * c) / (2f * c);
        float out2 = b * b - along * along;
        float h = out2 > 0f ? Mathf.Sqrt(out2) : 0f;
        Vector3 front = Vector3.ProjectOnPlane(forward, dir);
        if (front.sqrMagnitude < 1e-6f) front = Vector3.ProjectOnPlane(Vector3.forward, dir);
        return hem + dir * along + front.normalized * h;
    }
}
