using System.Collections;
using UnityEngine;

/// <summary>
/// Temporary driver for prototype step 2 (BUILD_BRIEF): carries the trainee onto the plank in the two film-mode
/// glides so the user can judge height and comfort before the timeline exists. Replaced by the cue system in step 4.
///
/// Runs by itself: start spot, glide 1, glide 2, wait, fade to black, start again.
/// Controller A (or right-hand pinch held 1 s): next glide now. Controller B: back to the start.
/// In the desktop preview (no headset) <see cref="DesktopPreview"/> turns the headset input off and calls
/// <see cref="RequestNext"/> and <see cref="RequestRestart"/> from the keyboard instead.
/// </summary>
public class PlankFeelDemo : MonoBehaviour
{
    [SerializeField] PrototypeSettings settings;
    [SerializeField] RigPlacement placement;
    [SerializeField] OVRScreenFade fade;
    [SerializeField] OVRHand rightHand;

    int stage;          // 0 = on the slab, 1 = after glide 1, 2 = after glide 2
    float stageTimer;
    float pinchHeld;
    bool busy;
    bool nextRequested;
    bool restartRequested;

    /// <summary>0 = on the slab, 1 = after glide 1, 2 = after glide 2 (on the plank).</summary>
    public int Stage => stage;

    /// <summary>False when something else ends the loop (the desktop preview's falling character).</summary>
    public bool AutoRestart { get; set; } = true;

    /// <summary>False in the desktop preview: no controller or hand input is read.</summary>
    public bool UseHeadsetInput { get; set; } = true;

    /// <summary>Next glide now, as if controller A was pressed.</summary>
    public void RequestNext() => nextRequested = true;

    /// <summary>Back to the start, as if controller B was pressed.</summary>
    public void RequestRestart() => restartRequested = true;

    IEnumerator Start()
    {
        // Give tracking a moment to deliver a real head pose before placing the head on the start spot.
        yield return new WaitForSeconds(0.5f);
        yield return Restart();
    }

    void Update()
    {
        if (busy)
        {
            nextRequested = false;
            restartRequested = false;
            return;
        }
        stageTimer += Time.deltaTime;

        bool next = nextRequested;
        bool reset = restartRequested;
        nextRequested = false;
        restartRequested = false;
        if (UseHeadsetInput)
        {
            next |= OVRInput.GetDown(OVRInput.Button.One) || PinchHeld();
            reset |= OVRInput.GetDown(OVRInput.Button.Two);
        }

        if (reset || (AutoRestart && stage == 2 && stageTimer > settings.debugResetDelay))
        {
            StartCoroutine(Restart());
            return;
        }

        if (stage == 0 && (next || stageTimer > settings.debugFirstGlideDelay))
        {
            Glide(settings.glide1Target);
        }
        else if (stage == 1 && (next || stageTimer > settings.debugSecondGlideDelay))
        {
            Glide(settings.glide2Target);
        }
    }

    bool PinchHeld()
    {
        if (rightHand == null || !rightHand.IsTracked) { pinchHeld = 0f; return false; }
        pinchHeld = rightHand.GetFingerIsPinching(OVRHand.HandFinger.Index) ? pinchHeld + Time.deltaTime : 0f;
        if (pinchHeld < 1f) return false;
        pinchHeld = 0f;
        return true;
    }

    void Glide(float target)
    {
        if (placement.StartAdvance(RigPlacement.Motion.Glide, target, settings.glideSpeed, () => { stage++; stageTimer = 0f; busy = false; }))
        {
            busy = true;
        }
        else
        {
            // Already at or past the target (the trainee stepped forward): count the stage as done.
            stage++;
            stageTimer = 0f;
        }
    }

    IEnumerator Restart()
    {
        busy = true;
        if (fade != null)
        {
            fade.FadeOut();
            yield return new WaitForSeconds(fade.fadeTime + 0.1f);
        }
        placement.ResetAll();
        stage = 0;
        stageTimer = 0f;
        if (fade != null) fade.FadeIn();
        busy = false;
    }
}
