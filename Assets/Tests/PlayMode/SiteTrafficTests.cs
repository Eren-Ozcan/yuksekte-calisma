// The whole street of the Site scene, running on its own with the film idle (headset-free review 2026-12-13): no two
// vehicle footprints ever overlap, the scripted truck included, and no vehicle stands still for long. The guard that
// stops a car stepping into another (2026-12-11) made a turning car and a truck block each other for good; a check
// that only counts overlaps passed with a street standing still for 100 s.
// Default: two runs of 300 s of traffic. More from the command line:
//   -trafficRuns "0.05:1;0.1:2;0.0333:3" (frame step in seconds : random seed)  -trafficSeconds 600
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class SiteTrafficTests
{
    /// <summary>The longest a vehicle may stand: waiting for a walker or at a junction takes a few seconds.</summary>
    // A car waiting at a junction for a gap stood up to 27 s (21 runs of 300 s); the two that blocked each other for
    // good stood for minutes (74 to 390 s). The limit sits between the two.
    const float LongestStand = 60f;
    // The truck now keeps its distance to the cars, so it no longer comes to the plank on the second; the narration
    // does not name it, but it belongs to the seconds after `nobody` (DESIGN 13.3). Measured over 91 passes: 3.7 s
    // early to 5.2 s late; later still when it has to stop for the pedestrian. The limit catches a truck that got
    // stuck, not those seconds.
    const float TruckLate = 20f;
    const float PersonRadius = 0.2f;

    [UnityTest, Timeout(3600000)]
    public IEnumerator Vehicles_NeverOverlap_AndNoneStandsForLong()
    {
        var args = System.Environment.GetCommandLineArgs();
        int ri = System.Array.IndexOf(args, "-trafficRuns");
        string[] runs = (ri >= 0 ? args[ri + 1] : "0.05:1;0.1:2").Split(';');
        int si = System.Array.IndexOf(args, "-trafficSeconds");
        float seconds = si >= 0 ? float.Parse(args[si + 1], CultureInfo.InvariantCulture) : 300f;
        var halfSize = typeof(StreetTraffic).GetMethod("HalfSize", BindingFlags.NonPublic | BindingFlags.Static);
        var problems = new List<string>();

        foreach (string run in runs)
        {
            var part = run.Split(':');
            Time.timeScale = 1f;
            Time.captureDeltaTime = float.Parse(part[0], CultureInfo.InvariantCulture);
            Random.InitState(int.Parse(part[1]));
            SceneManager.LoadScene("Site");
            yield return null;
            yield return null;
            var director = Object.FindFirstObjectByType<FilmDirector>();
            director.UserPresent = () => false;   // nobody in the headset: the film stays idle, the street runs
            ScriptedMover truck = null;
            foreach (var mover in Object.FindObjectsByType<ScriptedMover>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (mover.name == "ScriptedTruck") truck = mover;
            Assert.IsNotNull(truck, "the scripted truck");
            ScriptedMover walker = null;
            foreach (var mover in Object.FindObjectsByType<ScriptedMover>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (mover.name == "ScriptedPedestrian") walker = mover;
            Assert.IsNotNull(walker, "the scripted pedestrian");
            var settings = (PrototypeSettings)typeof(FilmDirector)
                .GetField("settings", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(director);

            var vehicles = new List<(Transform t, Vector2 half, string name)>();
            foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None))
                foreach (Transform car in traffic.transform)
                    vehicles.Add((car, (Vector2)halfSize.Invoke(null, new object[] { car }), traffic.name + "/" + car.name));
            vehicles.Add((truck.transform, (Vector2)halfSize.Invoke(null, new object[] { truck.transform }), truck.name));
            Assert.Greater(vehicles.Count, 20, "the scene's pooled vehicles");

            var stoodAt = new Vector3[vehicles.Count];
            var stoodSince = new float[vehicles.Count];
            var wasActive = new bool[vehicles.Count];
            var overlapping = new HashSet<long>();
            var reported = new HashSet<int>();
            float truckStart = 0f, latest = float.MinValue, earliest = float.MaxValue, farthestStart = 0f, walkerAt = float.MaxValue;
            int runOver = 0;
            var under = new HashSet<long>();
            bool truckTimed = true;
            int passes = 0;
            var standing = new List<string>();
            var people = Object.FindObjectsByType<TrafficYield>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            float longest = 0f;
            string longestName = "";
            int pairs = 0, mostActive = 0;
            float t = 0f, nextTruck = 20f;
            while (t < seconds)
            {
                yield return null;
                t += Time.deltaTime;
                // The film's one truck pass, again and again: it drives the main road's truck lane and the plank street.
                if (!truck.Moving && t >= nextTruck)
                {
                    truck.Play();
                    nextTruck = t + 45f;
                    truckStart = t;
                    truckTimed = false;
                    farthestStart = Mathf.Max(farthestStart, truck.StartedAt);
                    // The pedestrian with the umbrella, as late after the truck as in the film (FilmDirector: the truck is
                    // due truckUnderPlank after `nobody`, the pedestrian sets off pedestrianDelay after it).
                    walkerAt = t + truck.LeadTime - settings.truckUnderPlank + settings.pedestrianDelay;
                }
                if (t >= walkerAt) { walkerAt = float.MaxValue; if (!walker.Moving) walker.Play(); }
                if (truck.Moving && !truckTimed && truck.TimeToMark <= 0f)
                {
                    truckTimed = true;
                    float late = t - truckStart - truck.LeadTime;
                    latest = Mathf.Max(latest, late);
                    earliest = Mathf.Min(earliest, late);
                    passes++;
                }

                int activeNow = 0;
                for (int i = 0; i < vehicles.Count; i++)
                {
                    var v = vehicles[i].t;
                    bool on = v.gameObject.activeInHierarchy;
                    if (on) activeNow++;
                    if (!on || !wasActive[i] || (v.position - stoodAt[i]).sqrMagnitude > 0.01f)
                    {
                        stoodAt[i] = v.position;
                        stoodSince[i] = t;
                    }
                    else if (t - stoodSince[i] > longest)
                    {
                        longest = t - stoodSince[i];
                        longestName = $"{vehicles[i].name} at {v.position:F1} from {stoodSince[i]:0.0} s";
                    }
                    // For the log: what is around a vehicle that has stood past the limit (once per stand).
                    if (on && wasActive[i] && t - stoodSince[i] > LongestStand && reported.Add(i * 100000 + (int)stoodSince[i]) && standing.Count < 40)
                    {
                        string near = "";
                        for (int j = 0; j < vehicles.Count; j++)
                            if (j != i && vehicles[j].t.gameObject.activeInHierarchy && (vehicles[j].t.position - v.position).sqrMagnitude < 400f)
                                near += $" | {vehicles[j].name} {vehicles[j].t.position:F1} fwd {vehicles[j].t.forward:F2} stood {t - stoodSince[j]:0.0}";
                        foreach (var person in people)
                            if (person != null && person.isActiveAndEnabled && (person.transform.position - v.position).sqrMagnitude < 400f)
                                near += $" | person {person.name} {person.transform.position:F1}";
                        standing.Add($"run {run}: standing {vehicles[i].name} {v.position:F1} fwd {v.forward:F2} since {stoodSince[i]:0.0}{near}");
                    }
                    wasActive[i] = on;
                }
                mostActive = Mathf.Max(mostActive, activeNow);

                // Nobody on foot is ever inside a vehicle's footprint.
                for (int p = 0; p < people.Length; p++)
                {
                    if (people[p] == null || !people[p].isActiveAndEnabled) continue;
                    Vector3 at = people[p].transform.position;
                    for (int i = 0; i < vehicles.Count; i++)
                    {
                        if (!wasActive[i]) continue;
                        Vector3 local = Quaternion.Inverse(vehicles[i].t.rotation) * (at - vehicles[i].t.position);
                        bool inside = Mathf.Abs(local.x) < vehicles[i].half.x + PersonRadius && Mathf.Abs(local.z) < vehicles[i].half.y + PersonRadius;
                        long key = (long)p * 1000 + i;
                        if (!inside) { under.Remove(key); continue; }
                        if (!under.Add(key)) continue;
                        runOver++;
                        string line = $"run {run}: {vehicles[i].name} drives into {people[p].name} at {t:0.0} s, {vehicles[i].t.position:F1} / {at:F1}";
                        Debug.Log("[SiteTraffic] " + line);
                        if (problems.Count < 12) problems.Add(line);
                    }
                }

                for (int i = 0; i < vehicles.Count; i++)
                {
                    if (!wasActive[i]) continue;
                    for (int j = i + 1; j < vehicles.Count; j++)
                    {
                        if (!wasActive[j]) continue;
                        var a = vehicles[i];
                        var b = vehicles[j];
                        if ((a.t.position - b.t.position).sqrMagnitude > 400f) continue;
                        long key = (long)i * 1000 + j;
                        if (!StreetTraffic.Footprints(a.t.position, a.t.rotation, a.half, b.t.position, b.t.rotation, b.half))
                        {
                            overlapping.Remove(key);
                            continue;
                        }
                        if (!overlapping.Add(key)) continue;
                        pairs++;
                        string line = $"run {run}: {a.name} and {b.name} overlap at {t:0.0} s, {a.t.position:F1} / {b.t.position:F1}";
                        Debug.Log("[SiteTraffic] " + line);
                        if (problems.Count < 12) problems.Add(line);
                    }
                }
            }
            Debug.Log($"[SiteTraffic] run {run}: {seconds:0} s, most vehicles at once {mostActive}, overlaps {pairs}, " +
                      $"longest standing still {longest:0.0} s ({longestName})");
            Assert.Greater(mostActive, 8, "the street is busy");
            Debug.Log($"[SiteTraffic] run {run}: truck passes under the plank {passes}, against its planned time {earliest:0.0} to {latest:0.0} s, " +
                      $"farthest start {farthestStart:0} m along, people driven into {runOver}");
            if (farthestStart > ScriptedMover.StartSearch + 0.5f) problems.Add($"run {run}: the truck started {farthestStart:0} m along its path");
            if (latest > TruckLate) problems.Add($"run {run}: the truck came under the plank {latest:0.0} s late");
            if (passes < 5) problems.Add($"run {run}: the truck came under the plank only {passes} times");
            foreach (string line in standing) Debug.Log("[SiteTraffic] " + line);
            if (longest > LongestStand) problems.Add($"run {run}: {longestName} stood still for {longest:0.0} s");
        }

        // Leave an empty scene behind, so the street does not run on under the tests that follow.
        Time.captureDeltaTime = 0f;
        var site = SceneManager.GetActiveScene();
        var empty = SceneManager.CreateScene("AfterSiteTraffic");
        SceneManager.SetActiveScene(empty);
        yield return SceneManager.UnloadSceneAsync(site);
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }
}
