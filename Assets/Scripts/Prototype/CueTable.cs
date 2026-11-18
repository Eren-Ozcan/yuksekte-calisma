using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cue names and their times in the narration mix, seconds (DESIGN 5, 11, 13.4). The timeline fires them in this order.
/// If the recording is re-timed, edit the asset; `kick` and `cut` must keep their offsets from `jolt` (13.4).
/// </summary>
[CreateAssetMenu(menuName = "Working at Height/Cue Table", fileName = "CueTable")]
public class CueTable : ScriptableObject
{
    [Serializable]
    public struct Cue
    {
        public string name;
        public float time;
    }

    public List<Cue> cues = new List<Cue>();

    /// <summary>Times from docs/narration.md and DESIGN 13.4; harness, dirty, nobody, nightmare and end moved to their
    /// measured line onsets, kick and cut 0.1 s later so the cut lands on the impact in the recording (audit 2026-12-09).</summary>
    public static readonly Cue[] Defaults =
    {
        new Cue { name = "intro", time = 0f },
        new Cue { name = "weather", time = 5.6f },
        new Cue { name = "palm", time = 9.4f },
        new Cue { name = "factory", time = 13.9f },
        new Cue { name = "watch", time = 18.9f },
        new Cue { name = "alone", time = 24.7f },
        new Cue { name = "harness", time = 30.7f },
        new Cue { name = "dirty", time = 35.2f },
        new Cue { name = "must_cross", time = 41.4f },
        new Cue { name = "plank", time = 45.5f },
        new Cue { name = "step_on", time = 50.8f },
        new Cue { name = "nobody", time = 56.6f },
        new Cue { name = "slippery", time = 76.3f },
        new Cue { name = "voices", time = 80.7f },
        new Cue { name = "one_more", time = 97.6f },
        new Cue { name = "cant_stop", time = 99.2f },
        new Cue { name = "sway", time = 103.9f },
        new Cue { name = "jolt", time = 106.6f },
        new Cue { name = "kick", time = 108.4f },
        new Cue { name = "cut", time = 109.3f },
        new Cue { name = "black", time = 109.3f },
        new Cue { name = "wake", time = 113.6f },
        new Cue { name = "nightmare", time = 119.0f },
        new Cue { name = "check_body", time = 121.8f },
        new Cue { name = "end", time = 126.3f },
    };

    public static CueTable CreateDefault()
    {
        var table = CreateInstance<CueTable>();
        table.ResetToDefaults();
        return table;
    }

    public void ResetToDefaults()
    {
        cues = new List<Cue>(Defaults);
    }

    /// <summary>Time of the named cue, or NaN if the table has no such cue.</summary>
    public float TimeOf(string name)
    {
        foreach (var cue in cues)
        {
            if (cue.name == name) return cue.time;
        }
        return float.NaN;
    }
}
