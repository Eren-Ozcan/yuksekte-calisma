using UnityEngine;

/// <summary>
/// A tracked hand's frame from three skeleton joints: the wrist and the proximal joints of the index and little fingers.
/// Built from joint positions only, so it does not depend on the bone axis conventions, which differ between Meta's
/// OVR hand skeleton and the OpenXR one (Interaction SDK: OVRHandPrimitives vs OpenXRHandPrimitives).
/// </summary>
public struct HandFrame
{
    public Vector3 Wrist;
    /// <summary>Centre of the palm, between the wrist and the knuckles.</summary>
    public Vector3 PalmCentre;
    /// <summary>Unit vector from the wrist towards the fingers.</summary>
    public Vector3 Forward;
    /// <summary>Unit vector out of the palm (the palmar side).</summary>
    public Vector3 PalmNormal;
    /// <summary>Unit vector across the hand towards the little finger.</summary>
    public Vector3 LittleSide;

    public static HandFrame From(Vector3 wrist, Vector3 indexProximal, Vector3 littleProximal, bool rightHand)
    {
        Vector3 knuckles = (indexProximal + littleProximal) * 0.5f;
        Vector3 toIndex = indexProximal - wrist, toLittle = littleProximal - wrist;
        // Right hand, palm down, fingers ahead: the index is on the left, so index x little points up, out of the back.
        Vector3 normal = Vector3.Cross(toIndex, toLittle).normalized;
        if (rightHand) normal = -normal;
        Vector3 forward = (knuckles - wrist).normalized;
        Vector3 littleSide = Vector3.ProjectOnPlane(littleProximal - indexProximal, forward).normalized;
        return new HandFrame
        {
            Wrist = wrist,
            PalmCentre = Vector3.Lerp(wrist, knuckles, 0.55f) + normal * 0.015f,
            Forward = forward,
            PalmNormal = normal,
            LittleSide = littleSide,
        };
    }

    /// <summary>Palm facing up within the given angle of straight up.</summary>
    public bool PalmUp(float maxAngle) => Vector3.Angle(PalmNormal, Vector3.up) <= maxAngle;

    /// <summary>
    /// Reads the frame from a hand skeleton. False when the hand is not tracked or the data is not valid; then the
    /// frame is not touched. Joint ids depend on the skeleton type (their numbers overlap between the two types).
    /// </summary>
    public static bool TryRead(OVRHand hand, OVRSkeleton skeleton, bool rightHand, out HandFrame frame)
    {
        frame = default;
        if (hand == null || skeleton == null || !hand.IsTracked || !skeleton.IsInitialized || !skeleton.IsDataValid) return false;
        bool openXr = skeleton.GetSkeletonType().IsOpenXRHandSkeleton();
        var wristId = openXr ? OVRSkeleton.BoneId.XRHand_Wrist : OVRSkeleton.BoneId.Hand_WristRoot;
        var indexId = openXr ? OVRSkeleton.BoneId.XRHand_IndexProximal : OVRSkeleton.BoneId.Hand_Index1;
        var littleId = openXr ? OVRSkeleton.BoneId.XRHand_LittleProximal : OVRSkeleton.BoneId.Hand_Pinky1;
        Transform wrist = null, index = null, little = null;
        // Indexed: a foreach over the IList allocates its enumerator, several times a frame.
        var bones = skeleton.Bones;
        for (int i = 0; i < bones.Count; i++)
        {
            var bone = bones[i];
            if (bone == null || bone.Transform == null) continue;
            if (bone.Id == wristId) wrist = bone.Transform;
            else if (bone.Id == indexId) index = bone.Transform;
            else if (bone.Id == littleId) little = bone.Transform;
        }
        if (wrist == null || index == null || little == null) return false;
        frame = From(wrist.position, index.position, little.position, rightHand);
        return true;
    }
}
