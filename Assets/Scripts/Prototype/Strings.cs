/// <summary>
/// Every text the trainee can see, in one table (DESIGN 4, 11). Product language: Turkish only for now.
/// </summary>
public static class Strings
{
    /// <summary>Idle: the run starts with any trigger on a Touch controller (build contract slice 2, A1).</summary>
    public const string IdleFilm = "Hazır olduğunda\nkumandada bir tetiğe bas";
    public const string StayInPlace = "Yerinde kal";
    public const string TakeOffHeadset = "Gözlüğü çıkarabilirsin";
    public const string TrackingLost = "Takip kayboldu";
    /// <summary>Trainer notice in Idle after a change: fall variant, vertigo variant (prototype test only).</summary>
    public const string TrainerSettings = "Düşüş: {0}   ·   Baş dönmesi: {1}";
    public const string TrainerRestart = "Yeniden başlatıldı";

    // Hints while the voice waits (build contract slice 2, A3), by the action's cue.
    public const string HintPalm = "Avucunu yukarı çevir, yağmuru hisset";
    public const string HintFactory = "Fabrikaya bak";
    public const string HintWatch = "Sol bileğindeki saate bak";
    public const string HintAlone = "Etrafına bak";
    /// <summary>Slice 3, W3: take the harness on the right and look at it.</summary>
    public const string HintHarness = "Sağındaki emniyet kemerini al ve incele";
    public const string HintMustCross = "Karşıdaki binaya bak";
    public const string HintPlank = "Aşağıya, kalasa bak";
    public const string HintStepOn = "Kalasa çık";
    public const string HintOneMore = "Bir adım daha at";

    /// <summary>The hint text of a guided action's cue; empty for a cue without one.</summary>
    public static string HintFor(string cue)
    {
        switch (cue)
        {
            case "palm": return HintPalm;
            case "factory": return HintFactory;
            case "watch": return HintWatch;
            case "alone": return HintAlone;
            case "harness": return HintHarness;
            case "must_cross": return HintMustCross;
            case "plank": return HintPlank;
            case "step_on": return HintStepOn;
            case "one_more": return HintOneMore;
            default: return "";
        }
    }
}
