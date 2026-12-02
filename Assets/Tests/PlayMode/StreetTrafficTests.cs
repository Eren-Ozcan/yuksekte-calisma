// Traffic from different StreetTraffic components shares streets (the plank route, the side-street loops and the main
// road's near lane): a car must keep its distance to any car ahead in its lane, not only to its own route's cars
// (package 7: two cars drove through each other in 19_car_close).
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class StreetTrafficTests
{
    readonly List<Object> created = new List<Object>();

    // An empty scene first: a Site left loaded by an earlier fixture put its street traffic and people into this
    // road's lane (the rules ignore height; see EmptySceneFixture).
    [UnitySetUp]
    public IEnumerator SetUp() => EmptySceneFixture.Enter(nameof(StreetTrafficTests));

    [UnityTest]
    public IEnumerator CarsOfTwoTrafficsOnTheSameRoute_NeverDriveThroughEachOther()
    {
        Assert.AreEqual(0, Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None).Length, "no other traffic in the scene");
        Assert.AreEqual(0, System.Linq.Enumerable.Count(TrafficYield.All), "no people in the scene");
        Time.captureDeltaTime = 1f / 30f;   // with timeScale 2: 6.7 cm per frame at 1 m/s
        Time.timeScale = 2f;
        var settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        var route = new StreetTraffic.Route { points = new[] { new Vector3(0f, 0f, 0f), new Vector3(150f, 0f, 0f), new Vector3(150f, 0f, 60f) } };
        var traffics = new List<StreetTraffic>();
        for (int k = 0; k < 2; k++)
        {
            var road = new GameObject($"Road{k}");
            road.SetActive(false);
            created.Add(road);
            var cars = new List<Transform>();
            for (int i = 0; i < 4; i++)
            {
                var car = new GameObject($"Car{i}").transform;
                car.SetParent(road.transform, false);
                cars.Add(car);
            }
            var traffic = road.AddComponent<StreetTraffic>();
            Set(traffic, "settings", settings);
            Set(traffic, "cars", cars);
            Set(traffic, "routes", new List<StreetTraffic.Route> { route });
            Set(traffic, "intervalMin", 0.5f);
            Set(traffic, "intervalMax", 1.5f);
            traffics.Add(traffic);
        }
        foreach (var t in traffics) t.gameObject.SetActive(true);

        float closest = float.MaxValue;
        int seen = 0;
        for (int frame = 0; frame < 900; frame++)   // 900 frames of 1/15 s: 60 s of traffic
        {
            yield return null;
            var positions = new List<Vector3>();
            foreach (var t in traffics)
                foreach (Transform car in t.transform)
                    if (car.gameObject.activeSelf) positions.Add(car.position);
            seen = Mathf.Max(seen, positions.Count);
            for (int i = 0; i < positions.Count; i++)
                for (int j = i + 1; j < positions.Count; j++)
                    closest = Mathf.Min(closest, Vector3.Distance(positions[i], positions[j]));
        }
        Assert.Greater(seen, 3, "both traffics put several cars on the route at once");
        Assert.Greater(closest, 5f, "no two cars closer than a car length (centre to centre)");
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
        foreach (var o in created) if (o != null) Object.Destroy(o);
        created.Clear();
    }

    static void Set(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }
}
