using UnityEngine;

/// <summary>
/// Work gloves on the trainee's tracked hands during the dream (user decision 2026-12-10). Only the headset's own hand
/// mesh is used (the 2026-12-10 fists and short sleeves were dropped: they looked cut off from the body). Out of the
/// dream (the bedroom, idle) the hands keep their own material. Slice 3 (W2): the held controllers wear the Blender
/// gloves (<see cref="ControllerHands"/>), and the jacket sleeves (<see cref="ArmRig"/>) reach a tracked hand's wrist too.
/// </summary>
public class HandGloves : MonoBehaviour
{
    [SerializeField] OVRHand leftHand, rightHand;
    [SerializeField] Material glove;

    Renderer leftRenderer, rightRenderer;
    OVRMeshRenderer leftMesh, rightMesh;
    Material leftOwn, rightOwn;
    bool dressed, ready;

    /// <summary>Gloves on (the dream) or off. Set by the film.</summary>
    public bool Dressed
    {
        get => dressed;
        set
        {
            dressed = value;
            Init();
            Set(leftRenderer, leftMesh, value ? glove : leftOwn);
            Set(rightRenderer, rightMesh, value ? glove : rightOwn);
        }
    }

    void Awake() => Dressed = false;

    void Init()
    {
        if (ready) return;
        ready = true;
        if (leftHand != null && (leftRenderer = leftHand.GetComponent<SkinnedMeshRenderer>()) != null) leftOwn = leftRenderer.sharedMaterial;
        if (rightHand != null && (rightRenderer = rightHand.GetComponent<SkinnedMeshRenderer>()) != null) rightOwn = rightRenderer.sharedMaterial;
        if (leftHand != null) leftMesh = leftHand.GetComponent<OVRMeshRenderer>();
        if (rightHand != null) rightMesh = rightHand.GetComponent<OVRMeshRenderer>();
    }

    static void Set(Renderer r, OVRMeshRenderer mesh, Material m)
    {
        if (m == null) return;
        // The SDK's hand renderer puts the material it knows back on every frame once the hand is tracked, so it is
        // told as well: set on the renderer alone, the gloves lasted one frame on the headset (device review 2026-12-13).
        if (mesh != null) mesh.SetMaterial(m);
        if (r != null && r.sharedMaterial != m) r.sharedMaterial = m;
    }
}
