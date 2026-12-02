// Edit mode checks of harness v3 (2026-12-17; docs/INTERACTION_PLAN.md W3 as changed for v3, docs/PROGRESS.md
// "Harness v3"): the real models from Assets/Models/Harness (Harness_Resting, the heap; Harness_Held, the skinned harness
// hanging from its GripPoint with 14 strap bones) on a stand-in pallet stack box (1.2 x 0.864 x 0.8 m), the slab top at
// y = 0, the start spot 0.6 m before the edge, the gap and the plank along +z as in the scene. Hands and triggers are the
// HarnessGrab test hooks, stepped at 72 Hz. Expected numbers written out here: 0.2 m reach, 35 degrees turn, 0.4 m put
// back, 0.3 s settle, swing settled within 2 s.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class HarnessV3Tests
{
    const float Dt = 1f / 72f;
    const float StackTop = 0.864f;
    const float Reach = 0.2f;
    const float Turn = 35f;
    const float StrapRadius = 0.012f;
    static readonly Vector3 StackAt = new Vector3(0.77f, 0f, -0.72f);
    static readonly Vector3 HarnessOnStack = new Vector3(0f, StackTop, 0.10f);
    const string Folder = "Assets/Models/Harness/";

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    CueTable table;
    CueTimeline timeline;
    HarnessGrab grab;
    Transform stack, heap, held, heldGrip, heapGrip, startSpot;
    PlankMotion plank;
    Vector3 restPosition;
    Quaternion restRotation;

    bool rightPresent, leftPresent;
    HandFrame rightFrame, leftFrame;
    HarnessGrab.GrabInput rightInput, leftInput;

    [SetUp]
    public void SetUp()
    {
        rightPresent = leftPresent = false;
        rightInput = leftInput = default;
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);
        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;

        startSpot = new GameObject("StartSpot").transform;
        created.Add(startSpot.gameObject);
        startSpot.position = new Vector3(0f, 0f, -0.6f);

        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        created.Add(plankObject);
        plankObject.name = "Plank";
        plankObject.transform.SetPositionAndRotation(new Vector3(0f, 0.04f, 3f), Quaternion.identity);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;

        // The stack turned as in the scene (its long side towards the trainee).
        stack = new GameObject("PalletStack").transform;
        created.Add(stack.gameObject);
        stack.SetPositionAndRotation(StackAt, Quaternion.Euler(0f, -90f, 0f));
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.transform.SetParent(stack, false);
        box.transform.localPosition = new Vector3(0f, StackTop / 2f, 0f);
        box.transform.localScale = new Vector3(1.2f, StackTop, 0.8f);

        heap = Load("Harness_Resting", stack);
        heap.localPosition = HarnessOnStack;
        heap.name = "Harness";
        restPosition = heap.position;
        restRotation = heap.rotation;
        heapGrip = heap.Find("GripPoint");
        Assert.IsNotNull(heapGrip, "the heap's GripPoint");

        held = Load("Harness_Held", null);
        held.position = new Vector3(3f, 2f, -3f);
        heldGrip = held.GetComponentsInChildren<Transform>(true).First(t => t.name == "GripPoint");
        Assert.IsNotNull(held.GetComponentInChildren<SkinnedMeshRenderer>(true),
            "Harness_Held must import as a skinned mesh (Generic rig): rebuild the scene once (HarnessKit.InstantiateHeld sets the importer)");

        grab = Make<HarnessGrab>("HarnessGrab");
        grab.Settings = settings;
        grab.Timeline = timeline;
        grab.Target = heap;
        grab.HeldModel = held;
        grab.StartSpot = startSpot;
        grab.Plank = plank;
        grab.Allowed = true;
        grab.HandOverride = right => right ? (rightPresent, rightFrame) : (leftPresent, leftFrame);
        grab.InputOverride = right => right ? rightInput : leftInput;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    Transform Load(string name, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".fbx");
        Assert.IsNotNull(asset, Folder + name + ".fbx");
        var go = Object.Instantiate(asset, parent, false);
        if (parent == null) created.Add(go);
        return go.transform;
    }

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    /// <summary>A hand frame whose palm centre is at the point, turned by the rotation (identity: fingers +z, palm down).</summary>
    static HandFrame Hand(Vector3 palm, Quaternion turn, bool right)
    {
        float side = right ? 1f : -1f;
        Vector3 toIndex = turn * new Vector3(-0.035f * side, 0f, 0.09f), toLittle = turn * new Vector3(0.035f * side, 0f, 0.08f);
        Vector3 down = turn * Vector3.down;
        Vector3 wrist = palm - 0.55f * 0.5f * (toIndex + toLittle) - down * 0.015f;
        return HandFrame.From(wrist, wrist + toIndex, wrist + toLittle, right);
    }

    void RightAt(Vector3 palm, Quaternion turn)
    {
        rightPresent = true;
        rightFrame = Hand(palm, turn, true);
    }

    void Frame()
    {
        timeline.Tick(Dt);
        grab.Step(Dt);
    }

    void RunFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++) Frame();
    }

    void OpenWindow()
    {
        timeline.Play();
        int frames = 0;
        while (timeline.Time < table.TimeOf("harness") + 0.5f)
        {
            if (frames++ > 40000) Assert.Fail("the clock never reached `harness`");
            Frame();
        }
    }

    /// <summary>The middle of the heap mesh's top face, plus this far up.</summary>
    Vector3 AboveTheHeap(float distance)
    {
        var b = heap.GetComponent<MeshFilter>().sharedMesh.bounds;
        return heap.TransformPoint(new Vector3(b.center.x, b.max.y, b.center.z)) + Vector3.up * distance;
    }

    void TakeRight()
    {
        RightAt(AboveTheHeap(0.03f), Quaternion.identity);
        rightInput = default;
        Frame();
        rightInput = new HarnessGrab.GrabInput(false, true);
        Frame();
        Assert.IsTrue(grab.Held, "test setup: taken");
    }

    /// <summary>Moves the held hand to a point (turn kept) over some frames.</summary>
    void MoveRight(Vector3 palm, Quaternion turn, int frames)
    {
        Vector3 from = rightFrame.PalmCentre;
        for (int i = 1; i <= frames; i++)
        {
            RightAt(Vector3.Lerp(from, palm, i / (float)frames), turn);
            Frame();
        }
    }

    bool HeapShown => heap.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled);
    bool HeldDrawn => held.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled);

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

    /// <summary>Every free strap point (tips included); the first of each chain rides on Root, at the hand.</summary>
    IEnumerable<Vector3> StrapPoints()
    {
        var straps = grab.Straps;
        for (int k = 0; k < straps.ChainCount; k++)
            for (int i = 1; i < straps.PointCount(k); i++) yield return straps.Point(k, i);
    }

    /// <summary>
    /// The strap bones but the first of each chain (the bones keep their rig lengths, so where a surface stops a point
    /// they may sit a few millimetres off it; the strap radius, 12 mm, covers that).
    /// </summary>
    IEnumerable<Vector3> StrapBones()
    {
        foreach (var t in held.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Strap_") && !t.name.EndsWith("_01")) yield return t.position;
    }

    /// <summary>Inside the stand-in pallet stack by more than the tolerance.</summary>
    bool InsideStack(Vector3 p, float tolerance)
    {
        Vector3 local = stack.InverseTransformPoint(p);
        return Mathf.Abs(local.x) < 0.6f - tolerance && Mathf.Abs(local.z) < 0.4f - tolerance && local.y < StackTop - tolerance && local.y > 0f;
    }

    /// <summary>Largest distance of a chain tip from where it would hang at rest, metres.</summary>
    float TipSwing()
    {
        var straps = grab.Straps;
        float max = 0f;
        for (int k = 0; k < straps.ChainCount; k++)
        {
            int last = straps.PointCount(k) - 1;
            max = Mathf.Max(max, Vector3.Distance(straps.Point(k, last), straps.RestPoint(k, last)));
        }
        return max;
    }

    struct StrapFrame { public Matrix4x4 toLocal; public Vector3 grip; public Vector3[] points; }

    StrapFrame Snapshot() => new StrapFrame { toLocal = held.worldToLocalMatrix, grip = heldGrip.position, points = StrapPoints().ToArray() };

    /// <summary>
    /// The fastest strap point over the last frame that neither stays where it was nor moves with the harness body
    /// (a whip): per point the smaller of its world speed and its speed against the held model, m/s.
    /// </summary>
    float RelativeSpeed(StrapFrame before)
    {
        var now = StrapPoints().ToArray();
        Matrix4x4 toWorld = held.localToWorldMatrix;
        float max = 0f;
        for (int i = 0; i < now.Length && i < before.points.Length; i++)
        {
            Vector3 carried = toWorld.MultiplyPoint3x4(before.toLocal.MultiplyPoint3x4(before.points[i]));
            float against = Vector3.Distance(now[i], carried), world = Vector3.Distance(now[i], before.points[i]);
            max = Mathf.Max(max, Mathf.Min(against, world) / Dt);
        }
        return max;
    }

    /// <summary>
    /// How deep the held harness's skinned mesh (every vertex, the back pad and buckles included) goes into the stand-in
    /// pallet stack, metres below its top (0 when nothing is inside); and how many vertices are deeper than 1 cm.
    /// </summary>
    float DeepestInStack(out int deeperThan1cm)
    {
        var smr = held.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        Matrix4x4 toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        float deepest = 0f;
        deeperThan1cm = 0;
        var verts = baked.vertices;
        var bw = smr.sharedMesh.boneWeights;
        var byBone = new Dictionary<string, int>();
        for (int j = 0; j < verts.Length; j++)
        {
            Vector3 local = stack.InverseTransformPoint(toWorld.MultiplyPoint3x4(verts[j]));
            if (Mathf.Abs(local.x) >= 0.6f || Mathf.Abs(local.z) >= 0.4f || local.y <= 0f || local.y >= StackTop) continue;
            float depth = Mathf.Min(StackTop - local.y, Mathf.Min(0.6f - Mathf.Abs(local.x), 0.4f - Mathf.Abs(local.z)));
            deepest = Mathf.Max(deepest, depth);
            if (depth > 0.01f)
            {
                deeperThan1cm++;
                string name = smr.bones[bw[j].boneIndex0].name + (bw[j].weight0 < 0.9f ? "~" + smr.bones[bw[j].boneIndex1].name : "");
                byBone[name] = byBone.TryGetValue(name, out int c) ? c + 1 : 1;
            }
        }
        if (byBone.Count > 0) TestContext.WriteLine("[HarnessV3] deep by bone: " + string.Join(", ", byBone.OrderByDescending(e => e.Value).Take(8).Select(e => $"{e.Key}={e.Value}")));
        Object.DestroyImmediate(baked);
        return deepest;
    }

    /// <summary>The held harness's lowest skinned vertex, world y.</summary>
    float LowestVertex()
    {
        var smr = held.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        Matrix4x4 toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        float lowest = float.PositiveInfinity;
        var verts = baked.vertices;
        var bw = smr.sharedMesh.boneWeights;
        var byBone = new Dictionary<string, int>();
        for (int j = 0; j < verts.Length; j++)
        {
            float y = toWorld.MultiplyPoint3x4(verts[j]).y;
            lowest = Mathf.Min(lowest, y);
            if (y < -0.01f)
            {
                string name = smr.bones[bw[j].boneIndex0].name;
                byBone[name] = byBone.TryGetValue(name, out int c) ? c + 1 : 1;
            }
        }
        if (byBone.Count > 0) TestContext.WriteLine("[HarnessV3] under the slab by bone: " + string.Join(", ", byBone.OrderByDescending(e => e.Value).Take(8).Select(e => $"{e.Key}={e.Value}")));
        Object.DestroyImmediate(baked);
        return lowest;
    }

    // ---------------------------------------------------------------- the tests

    [Test]
    public void Models_HeapIsAPlainMesh_HeldIsSkinnedWith14StrapBonesInTwoChains_HiddenUntilTaken()
    {
        Assert.IsNotNull(heap.GetComponent<MeshFilter>(), "the heap: a plain mesh");
        var skinned = held.GetComponentInChildren<SkinnedMeshRenderer>(true);
        Assert.AreEqual(14, skinned.bones.Count(b => b.name.StartsWith("Strap_")), "14 strap bones");
        Assert.IsNotNull(grab.Straps, "the strap chains are found");
        Assert.AreEqual(2, grab.Straps.ChainCount, "two chains (left and right: shoulder then leg straps)");
        Assert.AreEqual(14, grab.Straps.BoneCount, "14 bones driven");
        Assert.IsTrue(HeapShown, "the heap is shown");
        Assert.IsFalse(HeldDrawn, "the held harness is hidden until taken");
        Assert.Less(Vector3.Distance(grab.Centre, heap.TransformPoint(heap.GetComponent<MeshFilter>().sharedMesh.bounds.center)), 1e-4f,
            "resting: the hint and the look aim at the heap's box");
    }

    [Test]
    public void Take_SwapsToTheHeldHarness_GripPointInThePalm_Upright_YawFromTheHandTurned35()
    {
        OpenWindow();
        // Taken with the palm at the heap's box centre (under the pallet top: the box takes in the straps down the face).
        RightAt(grab.Centre + Vector3.up * 0.06f, Quaternion.identity);
        Frame();
        rightInput = new HarnessGrab.GrabInput(false, true);
        Frame();
        Assert.IsTrue(grab.Held, "taken");
        float fastest = 0f;
        for (int i = 0; i < 36; i++) { Frame(); fastest = Mathf.Max(fastest, grab.Straps.MaxSpeed); }
        Assert.Less(fastest, 1.5f, $"taken off the heap the straps lie on the pallets and stay calm (no burst; {fastest:0.00} m/s)");
        Assert.Greater(Vector3.Angle(held.up, Vector3.up), 45f, $"low over the pallets it lies down, as the heap lies ({Vector3.Angle(held.up, Vector3.up):0} degrees)");
        Assert.IsTrue(grab.HeldShown, "the held harness is the one shown");
        Assert.IsFalse(HeapShown, "the heap is hidden");
        Assert.IsTrue(HeldDrawn, "the held harness is drawn");
        float deep = DeepestInStack(out int deepCount);
        TestContext.WriteLine($"[HarnessV3] just taken off the heap: mesh {deep * 1000f:0} mm into the pallets at most, {deepCount} vertices deeper than 1 cm");
        Assert.Less(deep, 0.015f, $"taken off the heap, lying low, its mesh stays out of the pallets ({deep * 1000f:0} mm in)");

        var poses = new[]
        {
            (new Vector3(0.3f, 1.3f, -0.2f), Quaternion.identity),
            (new Vector3(0.2f, 1.4f, -0.1f), Quaternion.Euler(-35f, 20f, 50f)),
            (new Vector3(0.0f, 1.2f, -0.3f), Quaternion.Euler(40f, -60f, -80f)),
            (new Vector3(-0.2f, 1.5f, -0.4f), Quaternion.Euler(10f, 150f, 120f)),
        };
        foreach (var (palm, turn) in poses)
        {
            MoveRight(palm, turn, 10);
            Assert.Less(Vector3.Distance(heldGrip.position, rightFrame.PalmCentre), 1e-4f, $"{turn.eulerAngles}: the GripPoint in the palm");
            Assert.Less(Vector3.Angle(held.up, Vector3.up), 0.01f, $"{turn.eulerAngles}: upright (pitch and roll of the hand do not tilt it)");
            float yaw = Vector3.SignedAngle(Flat(rightFrame.Forward), Flat(held.forward), Vector3.up);
            Assert.AreEqual(Turn, yaw, 0.5f, $"{turn.eulerAngles}: its front along the fingers, turned 35 degrees (its back to the trainee, a 3/4 view)");
        }
        Assert.Less(grab.Centre.y, heldGrip.position.y - 0.2f, "the hint and the look aim at the hanging harness, below the hand");
    }

    [Test]
    public void Take_Within20cmOfTheHeap_NotAt21cm_AndTheOtherHandTakesTheHeldOneOver()
    {
        OpenWindow();
        RightAt(AboveTheHeap(0.21f), Quaternion.identity);
        Assert.AreEqual(0.21f, grab.DistanceTo(rightFrame.PalmCentre), 1e-3f, "test setup: 0.21 m from the heap's box");
        rightInput = new HarnessGrab.GrabInput(false, true);
        Frame();
        Assert.IsFalse(grab.Held, "0.21 m: out of reach");
        rightInput = default;
        Frame();
        RightAt(AboveTheHeap(0.19f), Quaternion.identity);
        rightInput = new HarnessGrab.GrabInput(false, true);
        Frame();
        Assert.IsTrue(grab.Held, "0.19 m: a fresh press takes it");

        MoveRight(new Vector3(0.2f, 1.4f, -0.3f), Quaternion.identity, 20);
        // The held harness's own (skinned) box: the left palm beside its lower straps, 0.15 m off.
        Vector3 nearStraps = held.TransformPoint(new Vector3(-0.176f - 0.15f, -0.5f, 0.08f));
        leftPresent = true;
        leftFrame = Hand(nearStraps, Quaternion.identity, false);
        Assert.Less(grab.DistanceTo(leftFrame.PalmCentre), Reach, "test setup: the left palm in reach of the held harness's box");
        // A grip already squeezed as the other hand comes near does not take it over, however long (only a fresh press).
        leftFrame = Hand(nearStraps + Vector3.left * 0.6f, Quaternion.identity, false);
        leftInput = new HarnessGrab.GrabInput(true, false);
        Frame();
        leftFrame = Hand(held.TransformPoint(new Vector3(-0.176f - 0.15f, -0.5f, 0.08f)), Quaternion.identity, false);
        RunFor(0.6f);
        Assert.IsTrue(grab.HeldInRight, "held 0.6 s in reach with the grip already down: the right hand keeps it");
        leftInput = default;
        Frame();
        leftFrame = Hand(held.TransformPoint(new Vector3(-0.176f - 0.15f, -0.5f, 0.08f)), Quaternion.identity, false);
        leftInput = new HarnessGrab.GrabInput(true, false);
        Frame();
        Assert.IsTrue(grab.Held && !grab.HeldInRight, "the left hand takes the held harness over");
        Assert.Less(Vector3.Distance(heldGrip.position, leftFrame.PalmCentre), 1e-4f, "its GripPoint now in the left palm");
        RunFor(0.5f);
        Assert.IsFalse(grab.HeldInRight, "the right trigger still down does not take it back (it must be let go first)");
    }

    [Test]
    public void Straps_SwingWhenTheHandMovesSidewaysOrTurns_AndSettleWithin2s()
    {
        OpenWindow();
        TakeRight();
        Vector3 at = new Vector3(-0.4f, 1.45f, -0.9f);
        MoveRight(at, Quaternion.identity, 20);
        RunFor(2f);
        Assert.Less(TipSwing(), 0.01f, $"held still for 2 s: hanging at rest ({TipSwing() * 1000f:0.0} mm off, {grab.Straps.MaxSpeed:0.000} m/s)");
        var tipBone = held.GetComponentsInChildren<Transform>(true).First(t => t.name == "Strap_LegL_03");
        Vector3 boneRest = held.InverseTransformPoint(tipBone.position);

        // 0.3 m to the side in 0.25 s, then still.
        MoveRight(at + new Vector3(0.3f, 0f, 0f), Quaternion.identity, 18);
        float swing = 0f, boneSwing = 0f;
        for (int i = 0; i < 36; i++)
        {
            Frame();
            swing = Mathf.Max(swing, TipSwing());
            boneSwing = Mathf.Max(boneSwing, Vector3.Distance(held.InverseTransformPoint(tipBone.position), boneRest));
        }
        Assert.Greater(swing, 0.05f, $"the strap tips swing after a sideways move ({swing * 100f:0.0} cm)");
        Assert.Greater(boneSwing, 0.04f, $"and the bones follow the swing ({boneSwing * 100f:0.0} cm)");
        Assert.Less(swing, 0.45f, "a swing, not a flip");
        RunFor(2f - 0.5f);
        Assert.Less(TipSwing(), 0.01f, $"settled within 2 s of the stop ({TipSwing() * 1000f:0.0} mm)");
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, "and at rest");

        // A quick 70 degree turn of the hand about the vertical.
        Quaternion turned = Quaternion.Euler(0f, 70f, 0f);
        for (int i = 1; i <= 14; i++)
        {
            RightAt(rightFrame.PalmCentre, Quaternion.Slerp(Quaternion.identity, turned, i / 14f));
            Frame();
        }
        float turnSwing = 0f;
        for (int i = 0; i < 36; i++) { Frame(); turnSwing = Mathf.Max(turnSwing, TipSwing()); }
        Assert.Greater(turnSwing, 0.03f, $"turning the hand swings the straps ({turnSwing * 100f:0.0} cm)");
        RunFor(2f - 0.5f);
        Assert.Less(TipSwing(), 0.01f, "settled within 2 s of the turn");

        // Never through the harness itself: every chain point stays below the strap's top (no fold over the D-ring).
        MoveRight(at + new Vector3(-0.5f, 0.1f, 0.3f), Quaternion.Euler(0f, -40f, 0f), 6);
        for (int i = 0; i < 72; i++)
        {
            Frame();
            var straps = grab.Straps;
            for (int k = 0; k < straps.ChainCount; k++)
                for (int j = 2; j < straps.PointCount(k); j++)
                    Assert.Less(straps.Point(k, j).y, heldGrip.position.y, "no strap point rises over the D-ring (no flip)");
        }
    }

    [Test]
    public void Straps_RestOnThePalletTopAndTheSlab_NeverBelowThem()
    {
        OpenWindow();
        TakeRight();
        // The hand 0.25 m over the pallet top, moving about: the 0.75 m hang lies on the pallets.
        Vector3 over = stack.TransformPoint(new Vector3(0.1f, StackTop + 0.25f, 0.05f));
        MoveRight(over, Quaternion.identity, 10);
        for (int i = 0; i < 108; i++)
        {
            RightAt(over + new Vector3(Mathf.Sin(i * 0.15f) * 0.15f, 0f, 0f), Quaternion.Euler(0f, i * 2f, 0f));
            Frame();
            foreach (var p in StrapPoints()) Assert.IsFalse(InsideStack(p, 2e-3f), $"frame {i}: a strap point inside the pallets at {p}");
            foreach (var p in StrapBones()) Assert.IsFalse(InsideStack(p, StrapRadius), $"frame {i}: a strap bone inside the pallets at {p}");
        }
        Assert.Less(grab.Straps.Lowest, StackTop + 0.03f, "test: the straps do reach the pallet top (they lie on it)");
        float deep = DeepestInStack(out int deepCount);
        TestContext.WriteLine($"[HarnessV3] hand 0.25 m over the pallets: mesh {deep * 1000f:0} mm into them at most, {deepCount} vertices deeper than 1 cm");
        RightAt(over, Quaternion.identity);
        RunFor(2f);
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, $"the hand still 0.25 m over the pallets: after 2 s the straps lie still ({grab.Straps.MaxSpeed:0.000} m/s)");

        // Low over the slab, clear of the stack: on the slab, not through it.
        Vector3 low = new Vector3(-0.5f, 0.35f, -1.2f);
        MoveRight(low, Quaternion.identity, 30);
        for (int i = 0; i < 72; i++)
        {
            Frame();
            foreach (var p in StrapPoints()) Assert.GreaterOrEqual(p.y, -2e-3f, $"frame {i}: a strap point under the slab at {p}");
            foreach (var p in StrapBones()) Assert.GreaterOrEqual(p.y, -StrapRadius, $"frame {i}: a strap bone under the slab at {p}");
        }
        Assert.Less(grab.Straps.Lowest, 0.03f, "test: the straps do reach the slab (they lie on it)");
        RunFor(1f);
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, $"low over the slab: after 2 s the straps lie still ({grab.Straps.MaxSpeed:0.000} m/s)");

        // The hand pushed into the slab: the harness stays on it.
        MoveRight(new Vector3(-0.5f, -0.2f, -1.2f), Quaternion.identity, 10);
        Assert.GreaterOrEqual(heldGrip.position.y, 0.029f, "the grip stays above the slab when the hand goes under it");
    }

    [Test]
    public void PutBack_SettlesOntoThePallets_AndLiesThere_WithoutASwapOrAJump_TheStrapsWithoutAWhip()
    {
        OpenWindow();
        TakeRight();
        Vector3 over = stack.TransformPoint(new Vector3(-0.2f, StackTop + 0.3f, 0.1f));
        MoveRight(over, Quaternion.Euler(0f, 30f, 0f), 30);
        RunFor(1f);
        Assert.Less(grab.DistanceToPalletTop(grab.GripPosition), 0.4f, "test setup: the grip within 0.4 m of the pallet top");
        rightInput = default;
        Vector3 last = heldGrip.position;
        float whip = 0f;
        StrapFrame before = Snapshot();
        Frame();
        Assert.AreEqual(HarnessGrab.Pose.Settling, grab.Current, "let go near the pallets: it settles");
        whip = Mathf.Max(whip, RelativeSpeed(before));
        float biggestStep = Vector3.Distance(last, heldGrip.position);
        last = heldGrip.position;
        int frames = 0;
        while (grab.Current == HarnessGrab.Pose.Settling)
        {
            if (frames++ > 72) Assert.Fail("never settled");
            before = Snapshot();
            Frame();
            whip = Mathf.Max(whip, RelativeSpeed(before));
            biggestStep = Mathf.Max(biggestStep, Vector3.Distance(before.grip, heldGrip.position));
            last = heldGrip.position;
            foreach (var p in StrapPoints()) Assert.IsFalse(InsideStack(p, 2e-3f), $"settling: a strap point inside the pallets at {p}");
        }
        Assert.LessOrEqual((frames + 1) * Dt, 0.35f, "back within 0.35 s");
        Assert.Less(biggestStep, 0.06f, $"a settle, not a jump ({biggestStep * 100f:0.0} cm in a frame at most)");
        Assert.AreEqual(HarnessGrab.Pose.Resting, grab.Current, "resting");
        // Round 2: no swap to the heap's other shape; the held harness lies where the heap lay.
        Assert.IsTrue(grab.HeldShown && HeldDrawn && !HeapShown, "the held harness lies there, the heap stays hidden");
        Assert.Less(Vector3.Distance(heap.position, restPosition), 1e-5f, "the (hidden) heap at its place");
        Assert.Less(Vector3.Distance(heapGrip.position, last), 1e-3f, "the held GripPoint lies where the heap's lies");
        // Flat, back pad down: its straps' line level, its front (local +z, where the shoulder arch stands) up.
        Assert.Less(Mathf.Abs(Vector3.Dot(held.up, Vector3.up)), 0.01f, "lying flat");
        Assert.Greater(Vector3.Dot(held.forward, Vector3.up), 0.99f, "back pad down");
        // The straps stay laid there, never inside, never whipped.
        for (int i = 0; i < Mathf.RoundToInt(2f / Dt); i++)
        {
            before = Snapshot();
            Frame();
            whip = Mathf.Max(whip, RelativeSpeed(before));
            foreach (var p in StrapPoints()) Assert.IsFalse(InsideStack(p, 2e-3f), $"lying: a strap point inside the pallets at {p}");
        }
        // User feedback 2026-12-19: put back, the straps lie folded on the pallets' top, none hanging over its edge.
        float highest = float.NegativeInfinity, outside = float.NegativeInfinity;
        for (int k = 0; k < grab.Straps.ChainCount; k++)
            for (int i = 1; i < grab.Straps.PointCount(k); i++)
            {
                Vector3 local = stack.InverseTransformPoint(grab.Straps.Point(k, i));
                outside = Mathf.Max(outside, Mathf.Max(Mathf.Abs(local.x) - 0.6f, Mathf.Abs(local.z) - 0.4f));
                highest = Mathf.Max(highest, local.y - StackTop);
            }
        TestContext.WriteLine($"[HarnessV3] put back: straps folded, highest point {highest * 100f:0.0} cm over the top, nearest the edge {-outside * 100f:0.0} cm in");
        Assert.Less(outside, -0.02f, $"no strap point over the pallets' edge ({outside * 100f:0.0} cm past it)");
        Assert.Less(highest, 0.10f, $"the folded straps lie low ({highest * 100f:0.0} cm over the top)");
        TestContext.WriteLine($"[HarnessV3] put back: fastest strap point {whip:0.00} m/s (neither still nor carried)");
        Assert.Less(whip, 2.5f, $"no strap shoots out as it is laid down ({whip:0.00} m/s (neither still nor carried))");
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, "after 2 s the straps lie still");
        float deep = DeepestInStack(out int deepCount);
        TestContext.WriteLine($"[HarnessV3] lying after the put back: mesh {deep * 1000f:0} mm into the pallets at most, {deepCount} vertices deeper than 1 cm");
        Assert.Less(deep, 0.015f, $"the lying harness's mesh stays out of the pallets ({deep * 1000f:0} mm in, {deepCount} vertices over 1 cm)");
        foreach (var b in held.GetComponentsInChildren<Transform>(true))
            if (b.name.StartsWith("Strap_")) Assert.IsFalse(InsideStack(b.position, HarnessGrab.StrapRadius), $"lying: the bone {b.name} inside the pallets at {b.position}");
        RunFor(0.1f);
        Vector3 tip = grab.Straps.Point(0, grab.Straps.PointCount(0) - 1);
        RunFor(0.5f);
        Assert.AreEqual(tip, grab.Straps.Point(0, grab.Straps.PointCount(0) - 1), "then they stop (no cost at rest)");

        // Taken again from there, and restart shows the heap.
        RightAt(grab.Centre + Vector3.up * 0.05f, Quaternion.identity);
        rightInput = default;
        Frame();
        rightInput = new HarnessGrab.GrabInput(true, false);
        Frame();
        Assert.IsTrue(grab.Held && grab.HeldShown, "taken again off the pallets");
        float fastest = 0f;
        for (int i = 0; i < 57; i++) { Frame(); fastest = Mathf.Max(fastest, grab.Straps.MaxSpeed); }
        // Taken up from lying folded, the straps unfold and hang down slowly: at most 0.9 m/s until they hang (they swung
        // down at up to 3 m/s before 2026-12-22, "too fast").
        TestContext.WriteLine($"[HarnessV3] taken again from lying on the pallets: fastest strap {fastest:0.00} m/s in 0.8 s");
        Assert.Less(fastest, 0.95f, $"taken again from lying there the straps come down slowly ({fastest:0.00} m/s)");
        // Lifted 0.45 m over 0.4 s (the hand's own motion, about 1.1 m/s, carries them; their swing stays slow), then
        // held still: nothing drops faster than the lift plus the slow swing.
        Vector3 low = rightFrame.PalmCentre;
        fastest = 0f;
        Vector3 from = rightFrame.PalmCentre;
        for (int i = 1; i <= 29; i++)
        {
            RightAt(Vector3.Lerp(from, low + Vector3.up * 0.45f, i / 29f), Quaternion.identity);
            Frame();
            fastest = Mathf.Max(fastest, grab.Straps.MaxSpeed);
        }
        for (int i = 0; i < 144; i++) { Frame(); fastest = Mathf.Max(fastest, grab.Straps.MaxSpeed); }
        TestContext.WriteLine($"[HarnessV3] lifted and held: fastest strap {fastest:0.00} m/s over the lift and the 2 s after");
        Assert.Less(fastest, 2.5f, $"lifted from there it tips up gently and no strap whips (before: 3.02 m/s, the cap; now {fastest:0.00} m/s)");
        // (Longer and the film's clock reaches must_cross, where the harness slips from the hand.)
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, $"2 s after the lift they hang still ({grab.Straps.MaxSpeed:0.000} m/s)");
        rightInput = default;
        Frame();
        grab.ResetHarness();
        Assert.IsTrue(HeapShown && !HeldDrawn, "restart: the heap on the pallets");
    }

    [Test]
    public void TurnSnap_OfTheHand_CarriesTheStrapsRound_NoWhip()
    {
        OpenWindow();
        TakeRight();
        Vector3 at = new Vector3(-0.4f, 1.45f, -0.9f);
        MoveRight(at, Quaternion.identity, 20);
        RunFor(2f);
        // Tracking snaps the hand 90 degrees round in one frame.
        RightAt(at, Quaternion.Euler(0f, 90f, 0f));
        float whip = 0f, swing = 0f;
        for (int i = 0; i < 20; i++)
        {
            StrapFrame before = Snapshot();
            Frame();
            whip = Mathf.Max(whip, RelativeSpeed(before));
            swing = Mathf.Max(swing, TipSwing());
        }
        TestContext.WriteLine($"[HarnessV3] turn snap: {whip:0.00} m/s (neither still nor carried), tip swing {swing * 100f:0.0} cm");
        Assert.Less(whip, 0.5f, $"a 90 degree snap does not whip the straps ({whip:0.00} m/s)");
        Assert.Less(swing, 0.03f, $"they hang as before, turned with it ({swing * 100f:0.0} cm off)");
    }

    [Test]
    public void Dropped_OverTheSlab_FallsStraightDown_AndLiesThere_BackDown_NoHeapSwap()
    {
        OpenWindow();
        TakeRight();
        MoveRight(new Vector3(-0.7f, 1.3f, -1.1f), Quaternion.Euler(0f, 50f, 0f), 30);
        Vector3 at = heldGrip.position;
        rightInput = default;
        Frame();
        Assert.AreEqual(HarnessGrab.Pose.Falling, grab.Current, "let go away from the pallets: it falls");
        Assert.AreEqual(HarnessGrab.Surface.Slab, grab.LandsOn);
        int frames = 0;
        while (grab.Current == HarnessGrab.Pose.Falling)
        {
            if (frames++ > 144) Assert.Fail("never landed");
            Frame();
            if (grab.HeldShown)
            {
                Assert.Less(Vector3.Distance(new Vector3(at.x, 0f, at.z), new Vector3(heldGrip.position.x, 0f, heldGrip.position.z)), 1e-4f, "straight down");
                foreach (var p in StrapPoints()) Assert.GreaterOrEqual(p.y, -2e-3f, "falling: the straps pile on the slab, not through it");
            }
        }
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "landed");
        Assert.Less(frames * Dt, Mathf.Sqrt(2f * at.y / 9.8f) + 0.1f, "in about the free-fall time");
        // Round 3: the held harness lies there (no pop to the heap's coiled shape), flat, back pad down.
        Assert.IsTrue(HeldDrawn && !HeapShown && grab.HeldShown, "the held harness lies there, the heap stays hidden");
        Assert.Less(Vector3.Distance(new Vector3(at.x, 0f, at.z), new Vector3(heldGrip.position.x, 0f, heldGrip.position.z)), 1e-3f,
            "its GripPoint where it came down");
        Assert.Less(Mathf.Abs(Vector3.Dot(held.up, Vector3.up)), 0.01f, "lying flat");
        Assert.Greater(Vector3.Dot(held.forward, Vector3.up), 0.99f, "back pad down");
        Assert.AreEqual(0f, heap.position.y, 1e-4f, "the (hidden) heap's pivot on the slab under it");
        RunFor(2f);
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, "after 2 s the straps lie still");
        foreach (var p in StrapPoints()) Assert.GreaterOrEqual(p.y, -2e-3f, "lying: no strap point in the slab");
        float lowest = LowestVertex();
        TestContext.WriteLine($"[HarnessV3] fallen onto the slab: lowest vertex {lowest * 1000f:0} mm, lowest strap point {grab.Straps.Lowest * 1000f:0} mm");
        Assert.Greater(lowest, -0.015f, $"its mesh stays out of the slab ({lowest * 1000f:0} mm)");

        // Taken again from the slab: the held harness comes back in the hand.
        RightAt(AboveTheHeap(0.05f), Quaternion.identity);
        rightInput = default;
        Frame();
        rightInput = new HarnessGrab.GrabInput(true, false);
        Frame();
        Assert.IsTrue(grab.Held && grab.HeldShown, "taken again from the slab");
        float fastest = 0f;
        for (int i = 0; i < 36; i++) { Frame(); fastest = Mathf.Max(fastest, grab.Straps.MaxSpeed); }
        Assert.Less(fastest, 1.5f, $"taken again from the slab the straps stay calm ({fastest:0.00} m/s)");
        rightInput = default;
        grab.ResetHarness();
        Assert.IsTrue(HeapShown && !HeldDrawn && grab.Current == HarnessGrab.Pose.Resting, "reset: the heap on the pallets");
        Assert.Less(Vector3.Distance(heap.position, restPosition), 1e-5f);
    }

    [Test]
    public void Dropped_HighOverThePallets_LandsOnThem_AndLiesThere_BackDown_NoHeapSwap_NotInThePallets()
    {
        OpenWindow();
        TakeRight();
        Vector3 over = stack.TransformPoint(new Vector3(0.25f, StackTop + 0.6f, 0f));
        MoveRight(over, Quaternion.identity, 30);
        RunFor(1.5f);
        Assert.Greater(grab.DistanceToPalletTop(grab.GripPosition), 0.4f, "test setup: more than 0.4 m above the pallet top");
        rightInput = default;
        Frame();
        Assert.AreEqual(HarnessGrab.Pose.Falling, grab.Current, "it falls");
        Assert.AreEqual(HarnessGrab.Surface.Stack, grab.LandsOn, "onto the pallets");
        int frames = 0;
        while (grab.Current == HarnessGrab.Pose.Falling)
        {
            if (frames++ > 144) Assert.Fail("never landed");
            Frame();
        }
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "landed");
        Assert.IsTrue(HeldDrawn && !HeapShown, "the held harness lies on the pallets, no heap swap");
        float whip = 0f;
        for (int i = 0; i < Mathf.RoundToInt(2f / Dt); i++)
        {
            StrapFrame before = Snapshot();
            Frame();
            whip = Mathf.Max(whip, RelativeSpeed(before));
            foreach (var p in StrapPoints()) Assert.IsFalse(InsideStack(p, 2e-3f), $"lying: a strap point inside the pallets at {p}");
        }
        Assert.Less(grab.Straps.MaxSpeed, 0.03f, "after 2 s the straps lie still");
        Assert.Less(whip, 2.5f, $"landing, no strap shoots out ({whip:0.00} m/s)");
        float deep = DeepestInStack(out int deepCount);
        TestContext.WriteLine($"[HarnessV3] fallen onto the pallets: mesh {deep * 1000f:0} mm into them at most, {deepCount} vertices deeper than 1 cm, fastest strap {whip:0.00} m/s");
        Assert.Less(deep, 0.015f, $"its mesh stays out of the pallets ({deep * 1000f:0} mm in)");
    }

    [Test]
    public void Dropped_OverTheGap_IsGone_BothModelsHidden()
    {
        OpenWindow();
        TakeRight();
        MoveRight(new Vector3(0.75f, 1.2f, 0.35f), Quaternion.identity, 20);
        rightInput = default;
        Frame();
        Assert.AreEqual(HarnessGrab.Surface.Street, grab.LandsOn, "over the gap: to the street");
        RunFor(2.1f);
        Assert.IsTrue(grab.Gone, "gone after 2 s");
        Assert.IsFalse(HeapShown || HeldDrawn || grab.Shown, "both hidden");
    }

    [Test]
    public void Held_WithAHead_TurnsItsBackToTheEye_LeansInwards_NotAlongTheFingers_AndKeepsItsHeadingRightUnderTheEye()
    {
        OpenWindow();
        var head = new GameObject("Head").transform;
        created.Add(head.gameObject);
        head.position = new Vector3(0f, 1.65f, -0.6f);
        grab.Head = head;
        TakeRight();
        // A natural hold: fingers across to the left (the right hand), the palm 0.35 m under the eye, 0.4 m ahead.
        var poses = new[]
        {
            (new Vector3(0.08f, 1.30f, -0.2f), Quaternion.Euler(0f, -90f, 0f)),
            (new Vector3(0.30f, 1.25f, -0.3f), Quaternion.Euler(20f, -120f, 30f)),
            (new Vector3(-0.2f, 1.40f, -0.1f), Quaternion.Euler(-10f, 60f, 0f)),
        };
        foreach (var (palm, turn) in poses)
        {
            MoveRight(palm, turn, 20);
            Vector3 toPalm = Flat(rightFrame.PalmCentre - head.position);
            // The heading before the lean (the lean turns the model's forward out of the horizontal).
            float yaw = Vector3.SignedAngle(toPalm, Flat(grab.HeldUpright * Vector3.forward), Vector3.up);
            Assert.AreEqual(Turn, yaw, 0.5f, $"{turn.eulerAngles}: its back to the eye, turned 35 degrees (a 3/4 view), whatever the fingers do");
            Assert.Less(Quaternion.Angle(held.rotation, grab.HeldUpright), 20.5f, $"{turn.eulerAngles}: the shown pose is that one leaned, nothing more");
            // Its lower end leans 20 degrees towards the body's middle: left of the eye-to-palm heading for the right hand.
            Assert.AreEqual(20f, Vector3.Angle(held.up, Vector3.up), 0.5f, $"{turn.eulerAngles}: leaning 20 degrees");
            Vector3 left = Vector3.Cross(toPalm, Vector3.up);
            Assert.Greater(Vector3.Dot(-held.up, left), 0.25f, $"{turn.eulerAngles}: its lower end towards the body's middle");
        }
        // Right under the eye (closer than 12 cm horizontally) the heading from the eye is not used: it keeps the last one.
        Vector3 before = Flat(grab.HeldUpright * Vector3.forward);
        // One frame (a jump: the heading must not follow the palm on the way there).
        MoveRight(new Vector3(-0.05f, 1.25f, -0.55f), Quaternion.Euler(0f, 90f, 0f), 1);
        Frame();
        Assert.Less(Vector3.Angle(before, Flat(grab.HeldUpright * Vector3.forward)), 0.5f, "right under the eye it keeps its heading (no spin)");
    }

    [Test]
    public void Look_AtANaturalHold_HandAt13m_04mAhead_LookingDown35_CountsAsLookingAtIt()
    {
        OpenWindow();
        TakeRight();
        Vector3 eye = new Vector3(0f, 1.65f, -0.6f);
        MoveRight(new Vector3(0.1f, 1.3f, -0.2f), Quaternion.identity, 30);
        RunFor(2f);
        Vector3 gaze = Quaternion.Euler(35f, 0f, 0f) * Vector3.forward;
        float line = grab.LookAngle(eye, gaze), centre = Vector3.Angle(gaze, grab.Centre - eye);
        TestContext.WriteLine($"[HarnessV3] natural hold, gaze 35 down: {line:0.0} deg off the hanging line, {centre:0.0} deg off the centre");
        Assert.Less(line, 30f, $"looking 35 degrees down at the held harness counts (off its hanging line {line:0.0}, off its centre {centre:0.0})");
        Vector3 away = Quaternion.Euler(-10f, 60f, 0f) * Vector3.forward;
        Assert.Greater(grab.LookAngle(eye, away), 30f, "looking 60 degrees aside does not");
    }

    [Test]
    public void HandJump_TheStrapsStartAgainHanging_NoBurst()
    {
        OpenWindow();
        TakeRight();
        MoveRight(new Vector3(-0.4f, 1.45f, -0.9f), Quaternion.identity, 20);
        RunFor(1f);
        RightAt(new Vector3(0.6f, 1.45f, -1.6f), Quaternion.identity);
        float fastest = 0f;
        for (int i = 0; i < 10; i++) { Frame(); fastest = Mathf.Max(fastest, grab.Straps.MaxSpeed); }
        Assert.Less(fastest, 1f, $"a 1.2 m jump of the hand (tracking) does not fling the straps ({fastest:0.00} m/s)");
        Assert.Less(TipSwing(), 0.05f, "they hang again under the hand");
    }

    [Test]
    public void Straps_TickAllocatesNothing()
    {
        OpenWindow();
        TakeRight();
        var straps = grab.Straps;
        straps.Tick(Dt);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) straps.Tick(Dt);
        long after = System.GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0, after - before, "no allocation per frame");
    }
}
