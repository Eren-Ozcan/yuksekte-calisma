using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks a person the street traffic stops for (user check 2026-12-10: cars must never drive through pedestrians).
/// StreetTraffic cars brake for any active one in their path, with no give-up timer, unlike car-to-car waiting.
/// </summary>
public class TrafficYield : MonoBehaviour
{
    static readonly List<TrafficYield> registry = new List<TrafficYield>();

    /// <summary>The people to stop for: the enabled ones in play, every active one in the scene in the editor.</summary>
    public static IEnumerable<TrafficYield> All =>
        Application.isPlaying ? registry : (IEnumerable<TrafficYield>)FindObjectsByType<TrafficYield>(FindObjectsSortMode.None);

    /// <summary>
    /// The vehicle this person stands and waits beside (ScriptedMover). That vehicle does not stop for them in turn,
    /// or the two would wait for each other for good.
    /// </summary>
    public Transform WaitingFor { get; set; }

    void OnEnable() => registry.Add(this);
    void OnDisable() => registry.Remove(this);
}
