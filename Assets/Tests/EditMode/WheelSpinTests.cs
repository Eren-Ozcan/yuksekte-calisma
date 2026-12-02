// Turning wheels (WheelSpin, Tools/Blender/vehicle_wheels.py): the spin follows the distance driven, stands while the car
// stands, never strobes backwards; the wheeled models are the same car as the single-mesh ones with the wheels on
// their own axle pivots; the scene gives every moving near vehicle turning wheels and keeps the far ones single-mesh.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class WheelSpinTests
{
    readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    WheelSpin Car(float radius, int spokes, out Transform front)
    {
        var car = new GameObject("Car");
        created.Add(car);
        car.transform.SetPositionAndRotation(new Vector3(3f, 0f, -2f), Quaternion.Euler(0f, 30f, 0f));
        front = new GameObject("WheelsFront").transform;
        front.SetParent(car.transform, false);
        front.localPosition = new Vector3(0f, radius, 1.3f);
        var rear = new GameObject("WheelsRear").transform;
        rear.SetParent(car.transform, false);
        rear.localPosition = new Vector3(0f, radius, -1.3f);
        var spin = car.AddComponent<WheelSpin>();
        spin.Configure(new[] { front, rear }, new[] { radius, radius }, spokes);
        spin.Advance();   // first sample records the position only
        return spin;
    }

    static float Delta(float before, float after) => Mathf.DeltaAngle(before, after);

    [Test]
    public void AngleTimesRadius_EqualsDistanceDriven_BelowTheStrobeCap()
    {
        const float radius = 0.305f;
        var spin = Car(radius, 5, out var front);
        // 72 fps at 6, 8 and 9 m/s (the cap is 25.2 degrees a frame: 9.6 m/s on this tyre).
        foreach (float speed in new[] { 6f, 8f, 9f })
        {
            float step = speed / 72f;
            for (int frame = 0; frame < 30; frame++)
            {
                float before = spin.Angle(0);
                spin.transform.position += spin.transform.forward * step;
                float travel = spin.Advance();
                Assert.AreEqual(step, travel, 1e-5f, "travel along the heading");
                Assert.AreEqual(step, Delta(before, spin.Angle(0)) * Mathf.Deg2Rad * radius, 1e-4f, $"angle x radius at {speed} m/s");
            }
        }
        // The transform follows the angle: forward roll carries the top of the wheel forward.
        Vector3 top = front.localRotation * Vector3.up;
        float expected = spin.Angle(0) * Mathf.Deg2Rad;
        Assert.AreEqual(Mathf.Sin(expected), top.z, 1e-4f, "wheel turned about its axle, top forward");
        Assert.AreEqual(Mathf.Cos(expected), top.y, 1e-4f, "wheel turned about its axle");
        Assert.AreEqual(spin.Angle(0), spin.Angle(1), 1e-4f, "both axles of one radius turn alike");
    }

    [Test]
    public void Wheels_StandWhileTheCarIsHeld_AndAStepTakenBackDoesNotTurnThem()
    {
        var spin = Car(0.316f, 5, out _);
        spin.transform.position += spin.transform.forward * 0.1f;
        spin.Advance();
        float held = spin.Angle(0);
        for (int frame = 0; frame < 20; frame++) Assert.AreEqual(0f, spin.Advance(), "held: no travel");
        Assert.AreEqual(held, spin.Angle(0), 0f, "held: the wheels stand");
        // StreetTraffic.SteppedInto: the step into another vehicle is undone within the same Update.
        Vector3 was = spin.transform.position;
        spin.transform.position += spin.transform.forward * 0.15f;
        spin.transform.position = was;
        spin.Advance();
        Assert.AreEqual(held, spin.Angle(0), 0f, "an undone step does not turn the wheels");
        // Sideways only (no travel along the heading): no turn either (float rounding of the projection aside).
        spin.transform.position += spin.transform.right * 0.2f;
        spin.Advance();
        Assert.AreEqual(held, spin.Angle(0), 1e-3f, "sideways shift does not turn the wheels");
    }

    [Test]
    public void TurnPerFrame_StaysUnderHalfTheSpokePeriod_SoTheRimNeverStrobesBackwards()
    {
        const float radius = 0.305f;
        var spin = Car(radius, 5, out _);
        float period = 360f / 5f;
        Assert.AreEqual(WheelSpin.MaxSpokeStep * period, spin.MaxStepDegrees, 1e-4f);
        Assert.Less(spin.MaxStepDegrees, period / 2f, "cap under the strobe limit");
        // 12 m/s at 36 fps (Quest reprojection): 62.6 degrees a frame uncapped, which would read as turning backwards.
        float before = spin.Angle(0);
        spin.transform.position += spin.transform.forward * (12f / 36f);
        spin.Advance();
        Assert.AreEqual(spin.MaxStepDegrees, Delta(before, spin.Angle(0)), 1e-3f, "capped forward turn");
        // Backing up turns them backwards, capped alike.
        before = spin.Angle(0);
        spin.transform.position -= spin.transform.forward * 0.05f;
        spin.Advance();
        Assert.AreEqual(-0.05f, Delta(before, spin.Angle(0)) * Mathf.Deg2Rad * radius, 1e-4f, "reverse roll");
        // No spokes: no cap.
        var plain = Car(radius, 0, out _);
        before = plain.Angle(0);
        plain.transform.position += plain.transform.forward * 0.2f;
        plain.Advance();
        Assert.AreEqual(0.2f, Delta(before, plain.Angle(0)) * Mathf.Deg2Rad * radius, 1e-4f, "uncapped roll");
    }

    [Test]
    public void APlacement_IsNotDriving_AndReEnablingStartsAFreshSample()
    {
        var spin = Car(0.316f, 5, out _);
        float start = spin.Angle(0);
        spin.transform.position += spin.transform.forward * 40f;   // pool reuse: placed at the start of a route
        Assert.AreEqual(0f, spin.Advance(), "a jump is not travel");
        Assert.AreEqual(start, spin.Angle(0), 0f);
        // Retired and enabled again somewhere else, then placed: the first sample only records the position (OnEnable
        // calls ResetSample; edit mode runs no OnEnable, so it is called here).
        spin.ResetSample();
        spin.transform.position += spin.transform.forward * 1.5f;
        Assert.AreEqual(0f, spin.Advance(), "first sample after enabling");
        Assert.AreEqual(start, spin.Angle(0), 0f);
    }

    // ---- The wheeled models (Assets/Models/Vehicles/Wheeled) ----

    [System.Serializable] class AxleEntry { public string mesh; public float[] centre; public float tyreRadius; public float rollingRadius; public int spokes; }
    [System.Serializable] class WheeledEntry { public string name; public AxleEntry[] axles; }
    [System.Serializable] class WheelsFile { public WheeledEntry[] models; }

    const string VehicleFolder = "Assets/Models/Vehicles";
    const string WheeledFolder = VehicleFolder + "/Wheeled";

    static WheelsFile Wheels() => JsonUtility.FromJson<WheelsFile>(File.ReadAllText(WheeledFolder + "/Wheels.json"));

    static Mesh MeshIn(string path, string name = null)
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is Mesh m && (name == null || m.name == name)) return m;
        return null;
    }

    [Test]
    public void EveryCarKindHasAWheeledVersion_WithTwoAxlesOnTheirPivots()
    {
        var file = Wheels();
        foreach (var kind in new[] { "Hatchback_", "Sedan_", "Taxi_", "Van_", "BoxTruck_" })
        {
            var singles = Directory.GetFiles(VehicleFolder, kind + "*.fbx").Select(Path.GetFileNameWithoutExtension).ToList();
            Assert.IsNotEmpty(singles, kind);
            foreach (var name in singles)
            {
                var entry = file.models.FirstOrDefault(m => m.name == name);
                Assert.IsNotNull(entry, $"{name} in Wheels.json");
                Assert.IsTrue(File.Exists($"{WheeledFolder}/{name}.fbx"), $"{name} wheeled FBX");
                Assert.AreEqual(2, entry.axles.Length, $"{name}: two axles");
                Assert.Greater(entry.axles[0].centre[2], entry.axles[1].centre[2], $"{name}: front axle first");
                foreach (var a in entry.axles)
                {
                    var mesh = MeshIn($"{WheeledFolder}/{name}.fbx", a.mesh);
                    Assert.IsNotNull(mesh, $"{name}/{a.mesh}");
                    Assert.AreEqual(0f, a.centre[0], 1e-3f, $"{name}/{a.mesh}: centred across the car");
                    Assert.AreEqual(a.centre[1], a.rollingRadius, 1e-4f, $"{name}/{a.mesh}: rolling radius is the axle height");
                    // Pivot on the axle: the mesh is centred on its origin along the car and in height (the tyre's
                    // outer radius around it), and both wheels lie either side of it.
                    float outer = mesh.vertices.Max(v => new Vector2(v.y, v.z).magnitude);
                    Assert.AreEqual(a.tyreRadius, outer, 0.003f, $"{name}/{a.mesh}: tyre radius around the pivot");
                    Assert.AreEqual(0f, mesh.bounds.center.z, 0.01f, $"{name}/{a.mesh}: pivot on the axle (along)");
                    Assert.AreEqual(0f, mesh.bounds.center.x, 0.02f, $"{name}/{a.mesh}: left and right wheel either side");
                    Assert.GreaterOrEqual(a.tyreRadius, a.rollingRadius - 1e-4f, $"{name}/{a.mesh}: the tyre reaches the ground");
                    Assert.Less(a.tyreRadius - a.rollingRadius, 0.015f, $"{name}/{a.mesh}: tyre at most 15 mm into the ground");
                    Assert.AreEqual(5, a.spokes, $"{name}/{a.mesh}: five-spoke rims");
                }
            }
        }
    }

    [Test]
    public void WheeledModels_AreTheSameCarAsTheSingleMesh_PositionsAndUvs()
    {
        // Every vertex of the body and of each axle (moved to its centre) sits on a vertex of the single-mesh model with
        // the same UV, so the baked texture lines up. Exception: v7 tyre vertices flattened onto the ground were
        // rounded out (up to 11 mm, all below 2 cm height in the single mesh).
        foreach (var entry in Wheels().models)
        {
            var single = MeshIn($"{VehicleFolder}/{entry.name}.fbx");
            Assert.IsNotNull(single, entry.name);
            var lookup = new Dictionary<Vector3Int, List<int>>();
            var sv = single.vertices;
            var su = single.uv;
            for (int i = 0; i < sv.Length; i++)
            {
                var cell = Vector3Int.FloorToInt(sv[i] * 50f);   // 2 cm cells
                if (!lookup.TryGetValue(cell, out var list)) lookup[cell] = list = new List<int>();
                list.Add(i);
            }
            int parts = 0, vertices = 0, rounded = 0, triangles = 0;
            void Check(Mesh part, Vector3 offset)
            {
                parts++;
                triangles += part.triangles.Length / 3;
                var pv = part.vertices;
                var pu = part.uv;
                for (int i = 0; i < pv.Length; i++)
                {
                    vertices++;
                    Vector3 p = pv[i] + offset;
                    float best = float.MaxValue;
                    var c = Vector3Int.FloorToInt(p * 50f);
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dz = -1; dz <= 1; dz++)
                                if (lookup.TryGetValue(c + new Vector3Int(dx, dy, dz), out var list))
                                    foreach (int j in list)
                                        if ((su[j] - pu[i]).sqrMagnitude < 1e-8f) best = Mathf.Min(best, (sv[j] - p).magnitude);
                    if (best <= 0.001f) continue;
                    Assert.Less(p.y, 0.02f, $"{entry.name}: vertex {p} has no matching vertex with its UV (nearest {best:0.0000} m)");
                    Assert.Less(best, 0.012f, $"{entry.name}: rounded-out tyre vertex moved {best:0.000} m");
                    rounded++;
                }
            }
            Check(MeshIn($"{WheeledFolder}/{entry.name}.fbx", "Body"), Vector3.zero);
            foreach (var a in entry.axles)
                Check(MeshIn($"{WheeledFolder}/{entry.name}.fbx", a.mesh), new Vector3(a.centre[0], a.centre[1], a.centre[2]));
            Assert.AreEqual(3, parts, entry.name);
            Assert.AreEqual(single.triangles.Length / 3, triangles, $"{entry.name}: same triangles in all");
            Assert.LessOrEqual(rounded, entry.name.StartsWith("Sedan") || entry.name.StartsWith("Taxi") ? 40 : 0, $"{entry.name}: rounded-out vertices");
        }
    }

    [Test]
    public void MovingNearVehicles_HaveTurningWheels_FarOnesStaySingleMesh()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Site.unity", OpenSceneMode.Single);
        var roots = new List<Transform>();
        foreach (Transform car in GameObject.Find("Traffic").transform) roots.Add(car);
        var truck = Object.FindObjectsByType<ScriptedMover>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(m => m.InTraffic).transform;
        roots.Add(truck);
        Assert.AreEqual(8, roots.Count, "seven plank-street cars and the scripted truck");
        foreach (var car in roots)
        {
            var spin = car.GetComponent<WheelSpin>();
            Assert.IsNotNull(spin, $"{car.name}: WheelSpin");
            Assert.AreEqual(2, spin.Count, $"{car.name}: two axles");
            Assert.AreEqual(5, spin.Spokes, $"{car.name}: strobe cap for five spokes");
            var body = car.Find("Body").GetComponent<MeshRenderer>();
            for (int i = 0; i < spin.Count; i++)
            {
                var wheel = spin.Wheel(i);
                Assert.AreEqual(car, wheel.parent, $"{car.name}: axle under the vehicle root");
                Assert.AreEqual(wheel.localPosition.y, spin.Radius(i), 1e-4f, $"{car.name}: rolling radius is the axle height");
                var r = wheel.GetComponent<MeshRenderer>();
                Assert.AreSame(body.sharedMaterial, r.sharedMaterial, $"{car.name}: wheels share the body's material (one SRP batch)");
                Assert.AreEqual(body.transform, r.probeAnchor, $"{car.name}: wheels lit from the body's probe point");
                Assert.AreEqual(Quaternion.identity, wheel.localRotation, $"{car.name}: saved unturned");
            }
        }
        foreach (var name in new[] { "MainRoadCars", "MainRoadTrucks", "SideStreetTraffic_L0", "CrossStreetTraffic-60" })
            foreach (Transform car in GameObject.Find(name).transform)
            {
                Assert.IsNull(car.GetComponent<WheelSpin>(), $"{name}/{car.name}: far cars do not turn their wheels");
                Assert.AreEqual(1, car.GetComponentsInChildren<MeshFilter>(true).Count(f => f.name != "Shadow"), $"{name}/{car.name}: one mesh");
            }
    }
}
