using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A glove whose cuff follows the forearm (user feedback 2026-12-19: "the wrists look broken"). The glove models
/// (Tools/Blender/gloves_v8.py) are one rigid mesh with an 8 cm knit cuff behind the wrist; with the cuff fixed to the
/// hand, a bent wrist bent at the sleeve's hem, 8 cm up the forearm. Here the glove's meshes are skinned to two bones
/// at the wrist (the glove's origin): the hand (the glove root itself) and the cuff (a child "Cuff" at the origin), the
/// vertices from <see cref="HandFrom"/> forward on the hand, from <see cref="CuffFrom"/> back on the cuff, blended
/// over the visible cuff, so a bent wrist reads as a curve. The arm (<see cref="ArmRig"/>) turns the cuff onto the forearm's line each frame
/// (<see cref="ControllerHands.SetCuff"/>), so the wrist bends inside the glove at the wrist, and the sleeve's hem stays
/// on the cuff. The glove's empties behind the wrist (SleeveEnd, WatchMount) move onto the cuff, so the watch rides on
/// the forearm like a real one. Built once, on first use, from the glove's own meshes (2 bones, a few thousand
/// vertices a glove on Quest 2).
///
/// Open hand (user request 2026-12-24: "the fingers open while the hand holds nothing"): the glove models carry a blend
/// shape <see cref="OpenShape"/> (gloves_v8.py --open-key; the basis is the fist closed round the grip). Unity imports these
/// models with a MeshFilter and MeshRenderer, which draws no blend shapes; the skinned copy made here keeps the blend
/// shape (a SkinnedMeshRenderer source is skinned the same way and gives its weight), and its bounds cover the open
/// fingers. <see cref="SetOpen"/> sets the weight (ControllerHands, which builds the copy as soon as the glove shows).
/// </summary>
public class GloveCuff : MonoBehaviour
{
    /// <summary>Glove z (metres, +z to the fingers) from which a vertex is wholly on the hand.</summary>
    public const float HandFrom = 0.0f;
    /// <summary>
    /// Glove z from which, going back, a vertex is wholly on the cuff: SleeveEnd's 0.078 less a little, so the bend is
    /// spread over the whole visible cuff as a curve (a 3 cm blend still read as a break at 20 degrees, 2026-12-20).
    /// </summary>
    public const float CuffFrom = -0.07f;
    /// <summary>
    /// How much fatter the knit cuff is drawn than the glove model (user feedback 2026-12-20: "the wrists could be
    /// thicker"): the model's cuff (6.2 x 4.3 cm at the watch) read thin inside the 10 cm sleeve. Applied round the glove's
    /// axis, ramped in behind the wrist (<see cref="ThickFrom"/>) so the hand keeps its shape; the watch grows with it.
    /// </summary>
    public const float CuffThick = 1.2f;
    /// <summary>Glove z back to which the cuff ramps up to <see cref="CuffThick"/> (from 1 at the wrist, z 0).</summary>
    public const float ThickFrom = -0.02f;

    /// <summary>The glove models' blend shape of the relaxed open hand (weight 100: open, 0: the closed fist).</summary>
    public const string OpenShape = "Open";

    [Tooltip("How much fatter the cuff is drawn: CuffThick for a glove, 1 for a bare hand's own wrist.")]
    [SerializeField] float thick = CuffThick;
    public float Thick { get => thick; set => thick = value; }

    Transform cuff;
    Transform watchMount;
    Pose watchRest;

    /// <summary>The cuff bone (its local rotation turns the cuff about the wrist); null until built.</summary>
    public Transform Cuff => cuff;

    /// <summary>How much of the cuff's turn a point of the glove at this z (glove space) takes, 0-1, as the skin does.</summary>
    public static float CuffWeight(float z) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CuffFrom, HandFrom, z));

    /// <summary>The cuff's widening at this glove z: 1 on the hand, <see cref="CuffThick"/> from ThickFrom back.</summary>
    public static float Thickness(float z) => Mathf.Lerp(1f, CuffThick, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, ThickFrom, z)));

    /// <summary>A point of the glove model (glove space, rest) where the thickened cuff puts it: out from the glove's axis.</summary>
    public static Vector3 Thicken(Vector3 p) => Thicken(p, CuffThick);

    static Vector3 Thicken(Vector3 p, float thick)
    {
        float k = Mathf.LerpUnclamped(1f, Thickness(p.z), (thick - 1f) / (CuffThick - 1f));
        return new Vector3(p.x * k, p.y * k, p.z);
    }

    /// <summary>
    /// A pose on the glove's surface (glove space, rest) moved as the skin moves it for this cuff turn: the position
    /// blended between rest and fully turned by its CuffWeight (linear blend, like the skin), the rotation slerped.
    /// The watch rides on it (WatchMount sits half way along the blend).
    /// </summary>
    public static Pose OnCuff(Vector3 position, Quaternion rotation, Quaternion turn)
    {
        float w = CuffWeight(position.z);
        return new Pose(Vector3.Lerp(position, turn * position, w), Quaternion.Slerp(Quaternion.identity, turn, w) * rotation);
    }

    /// <summary>Turns the cuff about the wrist (glove space), and the glove's WatchMount with the skin under it.</summary>
    public void Turn(Quaternion turn)
    {
        Build().localRotation = turn;
        if (watchMount == null) return;
        Pose on = OnCuff(watchRest.position, watchRest.rotation, turn);
        watchMount.localPosition = on.position;
        watchMount.localRotation = on.rotation;
    }

    static readonly List<SkinnedMeshRenderer> skinBuffer = new List<SkinnedMeshRenderer>();

    /// <summary>
    /// Opens (1) or closes (0) the glove under this root: the <see cref="OpenShape"/> weight on each of its skinned meshes
    /// that has it, the source and the cuff's skinned copy alike (the copy takes the source's weight when it is built).
    /// </summary>
    public static void SetOpen(Transform glove, float open)
    {
        if (glove == null) return;
        float weight = Mathf.Clamp01(open) * 100f;
        glove.GetComponentsInChildren(true, skinBuffer);
        foreach (var skin in skinBuffer)
        {
            int shape = skin.sharedMesh != null ? skin.sharedMesh.GetBlendShapeIndex(OpenShape) : -1;
            if (shape >= 0 && skin.GetBlendShapeWeight(shape) != weight) skin.SetBlendShapeWeight(shape, weight);
        }
        skinBuffer.Clear();
    }

    /// <summary>The <see cref="OpenShape"/> weight of the glove's shown skinned mesh, 0-1; -1 when it has none.</summary>
    public static float OpenOf(Transform glove)
    {
        if (glove == null) return -1f;
        foreach (var skin in glove.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!skin.enabled || skin.sharedMesh == null) continue;
            int shape = skin.sharedMesh.GetBlendShapeIndex(OpenShape);
            if (shape >= 0) return skin.GetBlendShapeWeight(shape) / 100f;
        }
        return -1f;
    }

    /// <summary>The cuff bone on this glove, building the skinned meshes the first time.</summary>
    public Transform Build()
    {
        if (cuff != null) return cuff;
        cuff = new GameObject("Cuff").transform;
        cuff.SetParent(transform, false);
        // The glove's meshes: plain (MeshFilter and MeshRenderer) or, for a model with blend shapes, the unskinned
        // SkinnedMeshRenderer Unity imports it with.
        var sources = new List<(Renderer renderer, Mesh mesh)>();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null) sources.Add((r, f.sharedMesh));
            else if (r is SkinnedMeshRenderer s && s.sharedMesh != null && s.bones.Length == 0) sources.Add((r, s.sharedMesh));
        }
        foreach (var (source, sourceMesh) in sources)
        {
            var filter = source.transform;
            var mesh = Instantiate(sourceMesh);     // keeps the blend shapes
            mesh.name = sourceMesh.name + " (cuff skinned)";
            Matrix4x4 toGlove = transform.worldToLocalMatrix * filter.localToWorldMatrix;
            Matrix4x4 fromGlove = toGlove.inverse;
            Vector3[] vertices = mesh.vertices;
            var weights = new BoneWeight[vertices.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                Vector3 onGlove = toGlove.MultiplyPoint3x4(vertices[v]);
                float z = onGlove.z;
                vertices[v] = fromGlove.MultiplyPoint3x4(Thicken(onGlove, thick));
                // Eased at both ends: the curve starts gently at the wrist and runs straight into the sleeve.
                float hand = 1f - CuffWeight(z);
                weights[v] = new BoneWeight { boneIndex0 = 0, weight0 = hand, boneIndex1 = 1, weight1 = 1f - hand };
            }
            mesh.vertices = vertices;
            mesh.boneWeights = weights;
            mesh.bindposes = new[]
            {
                transform.worldToLocalMatrix * filter.localToWorldMatrix,
                cuff.worldToLocalMatrix * filter.localToWorldMatrix,
            };
            var go = new GameObject(filter.name + "Skinned");
            go.transform.SetParent(filter, false);
            var skinned = go.AddComponent<SkinnedMeshRenderer>();
            skinned.sharedMesh = mesh;
            skinned.bones = new[] { transform, cuff };
            skinned.rootBone = transform;
            skinned.sharedMaterials = source.sharedMaterials;
            skinned.shadowCastingMode = source.shadowCastingMode;
            skinned.receiveShadows = source.receiveShadows;
            skinned.lightProbeUsage = source.lightProbeUsage;
            skinned.quality = SkinQuality.Bone2;
            var sourceSkin = source as SkinnedMeshRenderer;
            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
                skinned.SetBlendShapeWeight(shape, sourceSkin != null ? sourceSkin.GetBlendShapeWeight(shape) : 0f);
            // Bounds in the root bone's space, grown for a cuff turned up to 90 degrees, and over every blend shape at
            // full weight (the open fingers reach about 7 cm further than the fist).
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            bool first = true;
            foreach (var p in vertices)
            {
                Vector3 q = toGlove.MultiplyPoint3x4(p);
                if (first) { b = new Bounds(q, Vector3.zero); first = false; }
                else b.Encapsulate(q);
            }
            var deltas = new Vector3[vertices.Length];
            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
            {
                mesh.GetBlendShapeFrameVertices(shape, mesh.GetBlendShapeFrameCount(shape) - 1, deltas, null, null);
                for (int v = 0; v < vertices.Length; v++)
                    if (deltas[v] != Vector3.zero) b.Encapsulate(toGlove.MultiplyPoint3x4(vertices[v] + deltas[v]));
            }
            float back = Mathf.Max(0f, -b.min.z);
            b.Encapsulate(new Vector3(back, back, 0f));
            b.Encapsulate(new Vector3(-back, -back, 0f));
            skinned.localBounds = b;
            source.enabled = false;
        }
        // SleeveEnd rides on the cuff (past CuffFrom, wholly turned); WatchMount, half way along the blend, follows the
        // skin under it (Turn), from directly under the glove root.
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "SleeveEnd") t.SetParent(cuff, true);
            else if (t.name == "WatchMount")
            {
                t.SetParent(transform, true);
                watchMount = t;
                watchRest = new Pose(Thicken(t.localPosition, thick), t.localRotation);
            }
        }
        return cuff;
    }
}
