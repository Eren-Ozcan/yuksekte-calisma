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

    Transform cuff;
    Transform watchMount;
    Pose watchRest;

    /// <summary>The cuff bone (its local rotation turns the cuff about the wrist); null until built.</summary>
    public Transform Cuff => cuff;

    /// <summary>How much of the cuff's turn a point of the glove at this z (glove space) takes, 0-1, as the skin does.</summary>
    public static float CuffWeight(float z) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CuffFrom, HandFrom, z));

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

    /// <summary>The cuff bone on this glove, building the skinned meshes the first time.</summary>
    public Transform Build()
    {
        if (cuff != null) return cuff;
        cuff = new GameObject("Cuff").transform;
        cuff.SetParent(transform, false);
        var filters = new List<MeshFilter>(GetComponentsInChildren<MeshFilter>(true));
        foreach (var filter in filters)
        {
            var source = filter.GetComponent<MeshRenderer>();
            if (source == null || filter.sharedMesh == null) continue;
            var mesh = Instantiate(filter.sharedMesh);
            mesh.name = filter.sharedMesh.name + " (cuff skinned)";
            Matrix4x4 toGlove = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            Vector3[] vertices = mesh.vertices;
            var weights = new BoneWeight[vertices.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                float z = toGlove.MultiplyPoint3x4(vertices[v]).z;
                // Eased at both ends: the curve starts gently at the wrist and runs straight into the sleeve.
                float hand = 1f - CuffWeight(z);
                weights[v] = new BoneWeight { boneIndex0 = 0, weight0 = hand, boneIndex1 = 1, weight1 = 1f - hand };
            }
            mesh.boneWeights = weights;
            mesh.bindposes = new[]
            {
                transform.worldToLocalMatrix * filter.transform.localToWorldMatrix,
                cuff.worldToLocalMatrix * filter.transform.localToWorldMatrix,
            };
            var go = new GameObject(filter.name + "Skinned");
            go.transform.SetParent(filter.transform, false);
            var skinned = go.AddComponent<SkinnedMeshRenderer>();
            skinned.sharedMesh = mesh;
            skinned.bones = new[] { transform, cuff };
            skinned.rootBone = transform;
            skinned.sharedMaterials = source.sharedMaterials;
            skinned.shadowCastingMode = source.shadowCastingMode;
            skinned.receiveShadows = source.receiveShadows;
            skinned.lightProbeUsage = source.lightProbeUsage;
            skinned.quality = SkinQuality.Bone2;
            // Bounds in the root bone's space, grown for a cuff turned up to 90 degrees.
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            bool first = true;
            foreach (var p in vertices)
            {
                Vector3 q = toGlove.MultiplyPoint3x4(p);
                if (first) { b = new Bounds(q, Vector3.zero); first = false; }
                else b.Encapsulate(q);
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
                watchRest = new Pose(t.localPosition, t.localRotation);
            }
        }
        return cuff;
    }
}
