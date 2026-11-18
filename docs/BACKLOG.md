# Backlog: parked items

Items the user named and set aside for later. Nothing here is decided or scheduled yet; an item leaves this list
when it is built (note it in PROGRESS.md) or dropped by the user.

## Fixes (from the user's headset run, noted 2026-12-16)

1. **Hands look too basic.** Make the hand visuals better looking.
2. **The watch does not look attached to the wrist.** Still floats on the device run over the editor; unknown
   whether the APK behaves the same. Check on the APK.
3. **No step animation in walk mode.** Real steps move the character forward, but the body/feet show no walking
   animation.
4. **Harness: no pick up, look, put back.** The trainee should be able to take the harness, look at it and put it
   back (narration 30.1 s - 34.8 s; DESIGN / INTERACTION_PLAN already list this action).
5. **Right stick turn is not smooth.** It turns in steps. This is by design today (30 degrees per flick,
   INTERACTION_PLAN slice 2, for comfort). Option if wanted: smooth turn with a comfort vignette while turning.
   Needs a user decision.

6. **Hints can be missed.** The hint (text and arrow) shows in one place and the trainee may not see it. It should
   follow the head and point the right way. Today (`Assets/Scripts/Prototype/HintDisplay.cs`) the panel already
   follows with a 0.35 s lag, but only on yaw: it stays 1.5 m ahead at a fixed 0.25 m below eye height, so a trainee
   looking down at the plank, the hand or the watch, or up at the factory, has it out of view. The arrow is small
   (0.14 m) and sits beside the panel. Direction for the fix: follow pitch too (clamped), keep the panel inside the
   view, make the arrow larger and in the line of sight, and when the target is outside the view put the arrow at
   the edge of the view pointing towards it. Check which build the user ran: the hint came with slice 2
   (2026-12-13).

## Design ideas waiting for a decision

### Replace the transparent walls (user, 2026-12-16: "the transparent wall does not sit right with me")
Proposed mix, not approved yet (INTERACTION_PLAN B3 still describes the walls):
- Backward limit: site props instead of a wall (pallets, rebar bundles, red-white barrier tape, scaffold tubes).
- Sideways limit: fear as the limit: plank creak, a small plank tremor (the plank moves, never the camera), louder
  wind on that side, heartbeat. Must not collide with the timeline's sway and slip, never triggers a fall.
- Forward limit: diegetic step markers on the plank (wet footprints, chalk line, a nailed batten) that appear with
  each narration step; a soft translation gain over the last ~20 cm before the limit (redirected walking, small
  enough to go unnoticed; watch drift between room and plank).
- Last resort for a large overshoot: peripheral darkening and desaturation (tunnel vision) with an arrow back,
  centre of view stays clear.
- Open questions to the user: (1) remove the walls for this mix? (2) a real board on the floor (conflicts with
  VISION "No physical plank" `[flexible]`; suggestion: decide after the Quest test shows how often trainees leave
  the plank sideways) (3) add the soft translation gain?

### Early fall: "you fell before I could even say it" (user, 2026-12-16)
If the trainee steps off the plank (or off the slab edge) before the scripted fall, they fall right away, and the
experience reacts as in "you fell before I even said it".
- **Approved by the user on 2026-12-16**: VISION changed (new item "Early fall" `[test]`, "cannot cause an early fall"
  removed). DESIGN 11.6 carries a note; DESIGN 11.5, 11.6, the case table 11.9, BUILD_BRIEF 10 and INTERACTION_PLAN
  B2/B3 still describe the old rule and get rewritten when this is designed.
- Points to settle when it is taken up:
  - Trigger: real walking only (the stick stays clamped). Head-based detection confuses leaning out to look down
    with stepping off, so the threshold must be well past the plank edge and held for a while; tune on the headset.
  - What plays: the fall (instant black with sound is the safer comfort choice while the trainee is moving), then
    the normal wake-up from "Hayatım, uyan". The skipped lines include the two inner voices (pillar 2).
  - The "you fell before I said it" line is not in the recording: it needs a new line from the same narrator (or
    another solution chosen by the user).
  - Changes the limits design: the sideways walls/markers would warn rather than only block.
