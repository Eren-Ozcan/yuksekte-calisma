# Interaction plan (draft)

Status: **decision 1 taken by the user on 2026-12-13: model B, the voice waits.** The user also said to start
building once the headset-free review is finished. Decisions 2-5 run on the recommended defaults until the user says
otherwise. Slice 1 (framework, palm, watch, gaze beats, the two steps) is built: see the build contract at the end.
The harness, the hints, arms for balance and the bedroom body check are not built yet.

## The request (user, 2026-12-13)
The experience is now asked to be interactive. The same narration recording still leads: when the voice says "take
this", "walk", the trainee does it, for example takes the harness in the hand and puts it back. In short: whatever
the recording says, have the trainee do it, inside tight limits.

## Where this meets the approved vision
These items are `[firm]` in docs/VISION.md and `[decided]` in DESIGN 2. They do not block the request, but two of
them need new wording, which is the user's call:

| Item today | With the request |
|---|---|
| "A film the trainee stands inside, with a little interaction." | Becomes "a film the trainee acts out": every spoken action is offered to the trainee. |
| "Three hand moments, none required ... not doing them changes nothing." | Becomes about ten guided actions. Whether skipping one changes anything is decision 1 below. |
| "The timeline is fixed: the trainee cannot run ahead, cause an early fall or make the film wait." | Stays as it is under model A; changes under model B or C (decision 1). Since 2026-12-16 the early fall (slice 3, W4) is the one way to bring the fall. |
| Never: "No way to win the crossing: the fall always happens." | Stays in every model. No action, done or skipped, delays or avoids the fall; since 2026-12-16 walking off the plank brings it early (slice 3, W4). |

## Principle proposed
**Say, show, do, answer, assist.** The voice says the action (it already does). The scene shows what to do (a
hint on the object or the hand). The trainee does it inside that line's window. The scene answers at once (sound,
touch, sight). If the window ends and it was not done, the film does it for them and goes on. There is no failing,
no score, no retry.

## Decision 1: does the film wait?
| Model | What happens when the trainee does not act | Needs | Effect |
|---|---|---|---|
| A. Fixed recording, assisted | The window ends with the line; the film completes the action itself (the harness lifts into view and drops back; the scene carries the step). | Nothing new from the studio. | Same length and same fall moment for everyone; works with the mix as it is. |
| **B. The voice waits (chosen)** | The line ends, ambience holds, the next line starts when the action is done or after a time limit (about 8 s). | The voice apart from the bed. Correction 2026-12-13: the film already has this. It plays the separated voice stem (`voice_full_leveled.wav`) over our own rain, wind and drone layers (DESIGN 7), and the timeline follows the voice clip's play position, so pausing the voice between lines pauses the timeline while the beds go on. A dry studio recording would only sound cleaner. | Stronger "I did it" feeling; length varies by up to the time limits. |
| C. Waits at two moments only | As A, but the film holds at "take the harness" and "step onto the plank" until done or a time limit. | The same dry recording, for those two joins. | Middle ground. |

### How the waiting works (model B)
- A waiting action has a **hold point**: the end of its spoken line. If the action is not done when the voice
  reaches it, the voice and the timeline pause there; rain, wind, the plank and the traffic go on.
- The hold ends when the action is done, or after the time limit (8 s for hand actions, 6 s for steps and looks),
  when the film does the action itself (the assist). So the film can never get stuck, and the longest possible run
  is the recording plus the sum of the limits.
- An action done early, during its line, means no hold at all.
- Holds exist only up to `one_more`. From "Bir adım daha atıyorsun" on, nothing waits.

In all three the part from "Bir adım daha atıyorsun" to the fall stays fixed: the voice says "durduramıyorsun
kendini", so the scene moving a trainee who refuses is the message itself.

## Actions by narration line (each window opens at its cue; with model B it holds at the end of the line)
| Cue (s) | The voice says | Trainee does | Detected by | Tight limits | Answer | If not done |
|---|---|---|---|---|---|---|
| `palm` 9.4 | Open your right hand, feel the drops | Opens the right hand, palm up | Hand tracking: palm up 0.3 s (built) | Right hand only, only in this window | Drops splash on the palm, sound at the hand (built) | Nothing; rain goes on |
| `factory` 13.9 | You lift your head, the factory is across | Looks up at the factory | Head direction inside a cone around the factory, 0.5 s | Looking elsewhere does nothing | Lightning shows the factory, its lights stand out | The lightning comes anyway at the end of the line |
| `watch` 18.9 | You look at your watch | Raises the left wrist | Wrist near the face (built) | Left wrist only | The watch face is readable (built) | Nothing |
| `alone` 24.7 | You look around: why am I alone | Looks left and right | Head yaw passes 40 degrees to each side | None | Wind and an empty-site sound follow the gaze | Nothing |
| `harness` 30.7 | The harness is next to you, you take it | Reaches and grabs the harness | Hand pinch or grab near it; controller grip | The harness stays within arm's reach of the pallet; it cannot be thrown, worn or carried away | It comes into the hand, has weight, can be turned | It lifts a little and settles back by itself |
| `dirty` 35.2 | Oily, very dirty; wind on your neck | Turns it over, then puts it back | Held and rotated; released near the pallet | It leaves the hand by itself at `must_cross` (41.4) | Grease and dirt show on it and on the glove; the wind gust comes from behind | It slips out of the hand at `must_cross` |
| `must_cross` 41.4 | You have to cross | Looks across to the other building | Head direction | None | The far side stands out for a moment | Nothing |
| `plank` 45.5 | The only thing to help you is a plank | Looks down at the plank | Head direction | None | The plank creaks, rain shines on it | Nothing |
| `step_on` 50.8 | You lift your foot and step onto the plank | Takes one real step forward | Head moves 0.25-0.45 m forward (no foot tracking on Quest) | One step only; more dims the view as today | The boot lands on the plank with a wet thud; the plank dips under the weight | The scene carries them on, as today |
| `slippery` 76.3 | The plank is wet, your sole slips | (nothing; it happens to them) | - | - | The slip (built) | - |
| `one_more` 97.6 | You take one more step | Takes one real step forward | As `step_on` | One step only | Boot lands, plank answers | The scene carries them: "you cannot stop yourself" |
| `sway` 103.9 | Your legs tremble, the plank sways | (optional) spreads the arms for balance | Both hands out to the sides | No effect on the sway or the fall | The trembling eases a little while the arms are out | Nothing |
| `jolt`/`kick` | You put your weight forward, you are shaken | (nothing) | - | Fixed for everyone | The fall (built) | - |
| `check_body` 121.8 | You feel your body | Looks down and touches the chest | Hands within 0.25 m of the chest, head pitched down | None | Soft cloth sound, a calm breath; hands are bare, no gloves | Nothing |

About 8 of these are new; palm and watch exist, and the harness is designed (DESIGN 11.3) but not built.

## Showing what to do (decision 2)
- **Hint on the thing itself** (recommended): the object or target gets a soft outline or glow when its line
  starts; for hand actions a faint "ghost" hand shows the pose for a second. No text, no arrows, no interface
  panels: they would break the nightmare.
- Voice only: no hint at all; trainees who miss the cue just watch the film do it.
- Text prompts: clear, but reads like a game tutorial.

## Tight limits, in general
- An action counts only in its own window. Outside it, hands and steps do nothing.
- Objects are tethered: nothing can be thrown, dropped off the building or carried onto the plank.
- Steps: one real step per stepping line; the existing "stay in place" dim handles anything more. Walk mode keeps
  its own rules (the trainee walks, but only as far as the voice has reached).
- No action changes the timeline after `one_more`, and none can delay or avoid the fall; walking off the plank brings it early (slice 3, W4, since 2026-12-16).
- No score, no count shown to the trainee, no fail state.

## Open decisions for the user
1. Film waits or not: model A, B or C (recommended A).
2. How to show what to do: hint on the thing, voice only, or text (recommended: hint on the thing).
3. Seated trainees: stepping lines are done by the scene for them (recommended), or a lean forward counts as the step.
4. Should the trainer see afterwards which actions the trainee did? Today nothing is stored (VISION, flexible).
5. Controllers: keep them as a fallback for every hand action (recommended), or hands only.
6. Who asked for this and is there a written brief? If the client lists required actions, the table above follows it.

## Building it (after the decisions)
| Step | Content | Checked without a headset by |
|---|---|---|
| I1 | Action framework: window, hint, detection, answer, assist; simulated hands and head for tests | EditMode and PlayMode tests |
| I2 | Harness: grab, turn, dirt on the glove, put back or slip away | Simulated hand; eye-view captures |
| I3 | Gaze beats (factory, alone, must_cross, plank) and the two steps | Simulated head path |
| I4 | Arms for balance, bedroom body check | Simulated hands |
| I5 | Headset pass: reach distances, hand tracking loss in rain and dark, comfort of a real step followed by being carried | Headset only |

Risks: hand tracking drops in a dim, busy scene, so every hand action needs its assist; a real step followed at once
by the scene carrying the trainee may feel odd and has to be felt on the headset; the more the trainee looks at their
hands, the more the body stand-in (looking down) has to hold up.

## Build contract, slice 1 (2026-12-13; framework, hand and gaze beats, the two steps)

Written before any code so that the build and the tests are made from the same text, by different hands.
Slice 2 is the harness (`harness`, `dirty`), the hints, arms for balance and the bedroom body check.

### Switch
`PrototypeSettings.interaction`: `InteractionModel.VoiceWaits` (default) or `InteractionModel.FixedFilm`. FixedFilm is
the film exactly as it was before this slice (no gates, the glide on the `step_on` cue): the way back if waiting
feels wrong on the headset, and what the older tests run under.

### Clock: `CueTimeline`
```csharp
public bool Holding { get; }      // stopped at a closed gate; the narration is paused, the world goes on
public float HeldFor { get; }     // seconds in the current hold, 0 when not holding
public float TotalHeld { get; }   // seconds held since Play
public void AddGate(float time, System.Func<bool> isOpen);
public void Tick(float dt);       // one frame of the clock; Update calls Tick(Time.deltaTime), tests call it directly
```
- The clock never passes a gate whose `isOpen()` is false: it stops exactly at the gate's time (everything due up to
  that time has fired), `Holding` turns true and the narration pauses. `AdvanceTo` obeys gates too.
- While holding, `Time` does not move; `HeldFor` and `TotalHeld` grow by `dt` once the voice has reached the hold
  point (2026-12-23: a voice that lags plays on to the hold point first, so the hint never comes before its line; a
  narration that has not played for `NarrationStallGrace`, 2 s, is no longer waited for and logs one warning). While
  the narration should play and does not, the clock waits for it up to the same grace. When `isOpen()` turns true the clock
  goes on from the gate's time and the narration resumes. A gate that is open when the clock reaches it costs nothing.
- A hold is not a pause: `Paused` (headset off, focus, tracking) stops the hold's timer as well, and resuming from a
  pause does not restart the narration while a gate is still closed.
- `Play` and `Stop` clear the gates and the counters.

### Actions: `GuidedActions` (MonoBehaviour) and `GuidedAction`
```csharp
public enum ActionState { Pending, Open, Done, Assisted, Closed }   // Closed: window over, not done, nothing waited
[System.Serializable] public class GuidedAction
{
    public string cue;        // opens at this cue
    public string until;      // closes, or holds, just before this cue
    public bool waits;        // true: the film holds at the end of the line
    public float limit;       // seconds the film holds before it does the action itself
    public float lead;        // hold point: this long before the `until` cue; 0 means HoldLead
    public ActionState State { get; }
    public float HeldSeconds { get; }   // how long the film waited for this one
}
public IReadOnlyList<GuidedAction> Actions { get; }
public GuidedAction Find(string cue);
public event System.Action<GuidedAction> Opened;
public event System.Action<GuidedAction> Completed;      // State is Done or Assisted when raised
public float WorstCaseHold { get; }                      // sum of `limit` over the waiting actions
public static List<GuidedAction> DefaultActions();       // the table below
public void Begin(CueTimeline timeline, CueTable table); // at the start of a run: resets states, adds the gates
public void ResetAll();
public void Step(float dt);                              // one frame of detection; Update calls it
public System.Func<(bool tracked, HandFrame frame)> RightHandOverride { get; set; }   // tests: simulated hands
public System.Func<(bool tracked, HandFrame frame)> LeftHandOverride { get; set; }
// Serialized and settable for tests: Transform Head, Rig, FactoryTarget, FarSideTarget, PlankTarget.
```
- The head is read from the `Head` transform (tests move it); a real step is the head's movement relative to `Rig`,
  measured along the plank: the forward of the optional serialized `stepAxis` (the scene wires the start spot; on a
  headset the rig's own forward is wherever the room's tracking space points). Without `stepAxis`, as in a test
  fixture, the rig's forward counts.
- The film asks through `FilmDirector.Actions` (get/set; the serialized field `actions`). `FilmDirector.VoiceWaits` is
  fixed at the start of a run: the setting is VoiceWaits and a GuidedActions is there. Without one the fixed film
  plays. After the run goes back to Idle everything reads reset (states Pending, `TotalHeld` 0).
- A gate is added when its window opens, so `Begin` may come before or after the timeline's `Play`.
- The limit is counted on the clock's own hold timer (`HeldFor`), so it runs out without `Step` being called.
- An action counts only while its window is open. `Done` in the window before the hold point means no hold at all.
- At the hold point (`lead` seconds before the `until` cue, `HoldLead` = 0.15 s when 0; it must lie in a silence of
  the voice: measured on the voice track, `factory` holds 0.28 s, `alone` 0.30 s and `step_on` 0.33 s before) a waiting
  action that is not done closes its gate; after `limit` seconds it becomes `Assisted`, the film does the action, and
  the gate opens. `Completed` is raised once, on Done or Assisted.
- No gate at or after `one_more`. `Begin` refuses a table that breaks this (error log, the gate is not added).

| cue | until | waits | limit | Done when | Assist (film does it) |
|---|---|---|---|---|---|
| `palm` | `factory` | yes | 8 | right palm up within 50 degrees for 0.3 s | nothing more; rain goes on |
| `factory` | `watch` | yes | 6 | head forward within 20 degrees of FactoryTarget for 0.5 s | the lightning that shows the factory |
| `watch` | `alone` | yes | 8 | left wrist within 0.45 m of the eyes and within 35 degrees of the view, 0.3 s | nothing |
| `alone` | `harness` | yes | 6 | head yaw passed 40 degrees to each side of where it was when the window opened | nothing |
| `must_cross` | `plank` | yes | 6 | head within 20 degrees of FarSideTarget for 0.5 s | nothing |
| `plank` | `step_on` | yes | 6 | head within 25 degrees of PlankTarget for 0.5 s | nothing |
| `step_on` | `nobody` | yes | 6 | head moved 0.25 m or more forward (the rig's forward) since the window opened | the scene carries them (the glide) |
| `one_more` | `cant_stop` | no | 0 | as `step_on` | the scene carries them at its usual time |

Worst case for this slice: 46 s of holds. With the harness slice (8 + 8): 62 s.

### Film: `FilmDirector`
- `VoiceWaits`: what the film does when the foot lands at `step_on` (glide, the void opening, the dip, the grit) hangs
  on the step action completing (Done or Assisted), not on the cue. After a real step the stay-in-place spot moves
  with the trainee, so the view does not dim. `one_more` keeps its timing; a real step in its window only moves the spot.
- The lightning for `factory` comes when the trainee looks at the factory, or at the assist.
- Going back to Idle (end, trainer restart, headset off too long) clears holds and resets the actions.
- The truck's pacing clock stands still while the film holds (`ScriptedMover.ClockHeld`, set per mover).
- `PlankTarget` sits one metre onto the plank, so looking at it from the start spot is a look down. `FactoryTarget`
  (the factory's face) and `FarSideTarget` (the plank's far end) are within their cones for a level gaze straight
  ahead: a trainee who already looks there has done it. To be judged on the headset.
- The audio mixdown and the desktop self test run as FixedFilm (nobody acts in them).

### Not there yet (slice 2 or later)
- No answer beyond the `Completed` event for `alone` (wind following the gaze) and `must_cross` (the far side standing
  out); `plank` answers with a creak only. No hint of any kind while the voice waits.
- While the voice waits the rain and wind beds come up again (no line duck during a hold), but sounds timed on film
  time (car passes, gusts) stand still.
- The harness line runs straight into "Yağlı, oldukça kirli" (no silence before 35.2 s; the quietest point is
  34.90 s at -41 dB): its hold point needs a decision before the harness slice.

### What the tests must show (written by a second agent from this text, not from the code)
1. Nobody acts: every waiting action ends `Assisted`, the run reaches `end` in the same final state as FixedFilm,
   and `TotalHeld` equals `WorstCaseHold` within a frame.
2. Everybody acts at once (each action done inside its line): `TotalHeld` is 0 and the cue times are the table's.
3. `WorstCaseHold` is at most 65 s for the full table (VISION: about a minute).
4. No gate at or after `one_more`; from `one_more` to `end` the clock is the recording's, whatever the trainee does.
5. A pause during a hold does not use up the limit; the 60 s headset rule still returns to Idle.
6. Each detection: just inside its limits counts, just outside does not, and nothing counts outside its window.
7. The fall happens at `kick` in every case; no action brings, delays (after `one_more`) or avoids it, except the
   early fall in `VoiceWaits` by real walking off the plank (slice 3, W4), which comes at once and goes on at `black`.
8. FixedFilm: the earlier film tests pass unchanged.

## Build contract, slice 2 (user decisions 2026-12-13, after the second headset run)

User decisions from the run over Virtual Desktop (2026-12-13, see PROGRESS):
- **Walk only.** The trainee walks; the carried film mode goes. Walking is real (1:1) and also by thumbstick: the
  left stick walks, the right stick turns the view. A trainee who has room walks, one who has not uses the stick.
- **Start with a trigger.** Any of the four triggers on the Touch controllers (left/right index trigger, left/right
  hand trigger) starts the run. The trainee holds the controllers for the whole run.
- **The voice waits until the trainee does it.** No assist: the film no longer does the action itself. After 6 s
  of waiting a hint (text and an arrow) appears and stays until the action is done.
- **Walk limits are transparent walls**, not the "Yerinde kal" dim.
- Inner voices: the woman (voice A, the warning; 200-370 Hz in the clips) from the right; the man (voice B, the
  shortcut; 100-130 Hz) from the left and from around, harder, so he feels worse and more dangerous.
- Fix: the watch is readable from behind. Wanted (part C): harness to take and put back, a body that holds up when
  leaning far down.

These change DESIGN 6.5, 8, 11.4, 11.5, 12.2 and 12.3 (no application turn, no artificial movement but the listed
ones): the user's decision stands; DESIGN gets the change marked with the date. `FixedFilm` stays as it is (the
mixdown, the desktop self test and the old tests run it).

### Part A: controls, hands on controllers, waiting with hints, inner voices, watch

**A1 Start.** In `VoiceWaits` Idle does not start by itself any more (the `idleStillTime` auto start is for
`FixedFilm` only). Any of the four triggers pressed on a tracked Touch controller starts the run (extend
`TrainerControls`: index or hand trigger, either hand). The desktop preview keeps Space. Idle text
(`Strings.IdleFilm`): "Hazır olduğunda\nkumandada bir tetiğe bas". The trainer's buttons (B/Y held = restart, A/X
and stick clicks in Idle = variants) stay.

**A2 Waiting.** New setting `PrototypeSettings.waitForever = true`. When true, an Open action whose line has ended
holds the clock until it is Done; `limit` no longer ends the hold and nothing becomes `Assisted` by time. When false,
slice 1 behaviour (limits, assist) is unchanged, so the slice 1 tests can set it false. `one_more` gets a hold too
(its window: the step, as in slice 1). **Changed 2026-12-22 (user decision): `one_more` never holds.** Its line "Bir adım
daha atıyorsun" runs into "Durduramıyorsun kendini" with no silence (none from 97.60 to past 99.75 s), so the hold
at 98.35 s split the sentence; a step inside the window (to 99.05 s) still counts, and no hint shows for it. Trainer escape: during a hold, both index triggers held together for 2 s
complete the open action as `Assisted` (desktop preview: key N). `WorstCaseHold` is infinite when waiting forever;
report it as `float.PositiveInfinity`.

**A3 Hints.** New `HintDisplay` (MonoBehaviour). After `hintDelay` (setting, 6 s) of one hold, it shows the
action's text and an arrow until the action completes, then hides at once. Text, Turkish, white on a dark rounded
panel about 1.5 m in front, slightly below the eye line, following the head with a lag (no head lock). The arrow is a
3D arrow beside the panel pointing at the target: the factory, the far side, the plank target, the start of the plank (the s = 0.3 mark in walk mode)
for `step_on`, ahead along the plank for `one_more`, the right glove for `palm`, the watch for `watch`; for
`alone`, to the side (left or right) the trainee has turned less. Texts:

| Action | Text |
|---|---|
| palm | Avucunu yukarı çevir, yağmuru hisset |
| factory | Fabrikaya bak |
| watch | Sol bileğindeki saate bak |
| alone | Etrafına bak |
| must_cross | Karşıdaki binaya bak |
| plank | Aşağıya, kalasa bak |
| step_on | Kalasa çık |
| one_more | Bir adım daha at |

**A4 Hands on the controllers.** With a Touch controller tracked, a glove (the same glove material as the hand
gloves) is shown on that controller's anchor in a holding pose, so the trainee sees hands; with tracked hands instead
(controllers put down) the slice 1 hand path is used. The hand-on-controller pose (where the wrist and palm sit
relative to the anchor) is read from the Meta SDK source in `Library/PackageCache/com.meta.xr.sdk.*` (controller
driven hands, hand-on-controller models), not guessed; anything left assumed is a serialized offset marked
`[test]`. `palm` with a controller: the glove's palm normal (from that pose) within the palm angle of up. `watch`: the
watch sits on the left glove's wrist and is looked at the same way as with a tracked hand.

**A5 Watch from behind.** The watch face and digits are visible only from the front (back faces culled or the face
hidden when the eye is behind its plane); the case and strap stay visible from all sides.

**A6 Inner voices** (`FilmAudio`, placement only, the clips and timing stay). A, the woman: a single source to the
right of the head, about 0.5 m, at ear height, head-locked, dry. B, the man: a main source to the left, about
0.3 m, head-locked, 3 dB louder than now; plus two quieter doubles (6 dB under the main) back-left and front-left at
about 1.5 m with 25 ms and 40 ms delays and a low-pass, so he also comes from around. The line duck and the voices
duck stay as they are.

**What the tests must show (part A)**
1. With `waitForever`, nobody acting: the clock stops at the first hold and stays there for 60 s of film; nothing
   becomes Assisted; the hint is hidden for the first 6 s of the hold and shown after.
2. Doing the action during the hint completes it, hides the hint at once and lets the voice go on.
3. Each action's hint text matches the table; the arrow points at the target (angle between the arrow and the
   direction to the target under 10 degrees) for the targets with a position.
4. Both index triggers held 2 s in a hold complete the open action as Assisted; held 1.5 s they do not.
5. With `waitForever` false, slice 1 behaviour: limits, assist, worst case 46 s.
6. In Idle under `VoiceWaits`, nothing starts by itself after `idleStillTime`; a trigger starts the run.
7. The watch face is not rendered (or not visible) from behind.
8. A sits right of the head, B left; B's doubles exist and are quieter than B.

### Part B: walking (after part A is in)

**B1 Movement.** `VoiceWaits` is walk mode. Real walking moves the view 1:1 (head tracking, as always). Left
thumbstick: walking along the head's horizontal forward and right, up to 0.6 m/s on the slab and 0.35 m/s once
s > 0, dead zone 0.2, no ease longer than 0.2 s; the comfort vignette narrows while the stick moves the trainee.
Right thumbstick: snap turn 30 degrees (flick past 0.7, re-armed below 0.3), turning the rig about the head's vertical
axis; setting `smoothTurn` (false) turns at 60 degrees/s instead. Both are new offsets of `RigPlacement` (DESIGN
12.3): `walk` (horizontal) and `turn` (yaw about the head); reset at Idle while black.

**B2 Limits.** DESIGN 11.5's unlocked range, measured on the head (s, d) in the plank frame including the new
offsets: forward s <= 0.1 from the start, <= 2.0 from `step_on`, <= 3.5 from `one_more`; sideways |d| <= 0.75 on the
slab, <= 0.45 once s > 0.15; backward s >= -1.5, and s >= 0.6 once `one_more` is done and the head has reached s = 0.6 (nobody falls from the slab; after a trainer escape on the slab no wall stands in front of the trainee).
The stick cannot move the head past a limit (clamped). Real walking can: then the wall shows (B3; since 2026-12-23
only the walls over the plank, none on the slab) and nothing else happens, the fall still comes at `kick`, except the early fall (slice 3, W4; user decision 2026-12-16): the head really
off the plank's side over the gap, past 0.55 m from the rest line for 0.6 s before `kick`, falls at once. Forward and
backward limits never cause a fall.
User feedback 2026-12-23 (Quest 2: "you should be able to go further along the plank", "the transparent walls are too
close"): forward 2.0 from `step_on` and 3.5 from `one_more` (were 1.0 and 2.0; the gap is 6 m, so 2.5 m stay clear of
the far side), the plank's sideways limit 0.45 (was 0.35), the early fall past 0.55 (was 0.45, still 0.10 m past the
side wall). From `step_on` a trainee can now stand past `one_more`'s mark (s = 1.2) before its line: the step counts as
done in the first frame of its window (B4), and the backward limit 0.6 follows.

**B3 Transparent walls.** A vertical, light, semi-transparent wall (a faint grid or hazard stripes) from the walking
surface up to 2.5 m, only over the plank: across it at the forward limit (before `step_on` that is s = 0.1, across the
slab's edge), and along the plank's sides at its sideways limit from s = 0.15 to the far end of the gap. No wall on
the slab (user feedback 2026-12-23: "only along the middle of the plank, not in other places"): the slab's side walls,
the backward wall (at -1.5, and at 0.6 after `one_more`) and the step walls where the area narrows at s = 0.15 are
never drawn; their limits still stop the stick, and real walking past them shows nothing. Invisible when the head is
more than 0.10 m from a wall (0.4 m in the first draft, 0.25 m until 2026-12-23: the user found the walls too close;
with the side walls at 0.45 m they now show from 0.35 m off the rest line), rising to about 50 % opacity at the wall
and about 80 % past it. No dim, no text. In `VoiceWaits` this replaces the "Yerinde kal" dim; `FixedFilm` keeps it.
Since slice 3 (W4) the side walls (0.45 m since 2026-12-23, were 0.35 m) are also the warning before the early fall
(0.55 m, was 0.45 m).

**B4 Steps.** `step_on` is done when s >= 0.3; `one_more` when s >= 1.2 (walked or by stick). `step_on` waits forever
with its hint; `one_more` does not wait (2026-12-22): a trainee who does not step stays where they are and falls from
there (user decision: not carried), and from the `one_more` cue the backward limit 0.6 holds once the head is past it,
so nobody walks back onto the slab before the fall. The first time the head crosses s = 0: the plank landing sound and the heartbeat (no dip of the
view, no glide: the dip and the glide after a real step were the "teleport" of the run). Creaks per step stay. No
glide and no ForcedAdvance in `VoiceWaits`.

**B5 Start placement.** When the run starts, while the view is black, the rig is placed so the head's current floor
position is the start spot (s = -0.6, d = 0) and the head's yaw looks along the plank (DESIGN 12.2 allows a
re-placement while black). The trainee needs no marked spot. Real room needed at most: about 4.1 m ahead (2.6 m
until 2026-12-23) and 0.75 m to each side; with the stick none.

**B6 Fall.** At `kick` from wherever the head is; slip and the rest unchanged.

**What the tests must show (part B)**
1. The stick moves the head along its forward at the speeds above and stops at each limit; the right stick turns 30
   degrees per flick and not again until re-armed.
2. Real head movement past a limit shows the wall at the opacities above and changes nothing else. (Since 2026-12-23
   only the forward wall and the plank's side walls are drawn; past the slab's limits nothing shows.)
3. `step_on` completes at s = 0.3 and not before; `one_more` at s = 1.2; after `one_more` the backward limit is 0.6.
4. No rig movement other than walk, turn, drop and slip in a full `VoiceWaits` run; no glide.
5. The start placement puts the head at s = -0.6, d = 0 whatever its room position and yaw.

### Part C: harness, upper body
Replaced by the slice 3 contract below (W3 harness, W2 upper body).

## Build contract, slice 3 (user decisions 2026-12-16, after the third headset run)

User decisions (2026-12-16, the run over Virtual Desktop, docs/BACKLOG.md):
- Do every backlog fix and part C. Agents build, the supervisor audits each, then one general test.
- **Walls stay** (the proposed mix of props, fear cues and footprints was declined).
- **Early fall:** stepping off the plank makes the trainee fall at once; the narrator's "you fell before I said it"
  line is an empty slot for now (recorded later by the same narrator; no TTS).
- **Smooth turn:** the right stick turns smoothly and continuously, like moving a mouse, not in steps.
- Scene rebuilds, bakes and tests may run without preview approval; exe and APK at the end. Asset previews go to the
  desktop progress folder for later review.
- From the run: the hands were the simple primitive gloves on the controllers; the watch strap did not sit on the
  wrist (the watch model is the bedside version: a flat strap lying open on a table).

`FixedFilm` stays as it is. Every new number is a `PrototypeSettings` field; values not measured on a headset are
tagged `[test]` in their tooltip.

### W1: hints that stay in view, smooth turn

**W1.1 Hint panel follows the gaze.** `HintDisplay`: the panel sits 1.5 m along the head's forward, its pitch
following the head's pitch clamped to [-55, +35] degrees, its yaw following the head's yaw, both with the same lag
(about 0.35 s, smoothed, no snapping), facing the eye, 0.12 m below the gaze line. Looking down at the plank, the
hand or the watch, or up at the factory, the panel stays inside the view: its centre within 30 degrees of the head's
forward for any head pitch in [-80, +50] once the lag has settled (1 s).

**W1.2 Arrow in the line of sight.** The arrow is larger (about 0.3 m long) and sits just under the text, inside
the panel's frame. When the target is within 25 degrees of the head's forward it points at the target in 3D. When the
target is further off (behind, far down, far to a side), the arrow moves to the edge of a 20 degree circle around the
gaze centre on the side of the target (the target's direction projected on the view plane; straight behind counts as
the side the trainee turned less, as for `alone`) and points along that direction, so the trainee knows which way to
turn. Visible in both eyes, unlit, drawn over the scene like the text.

**W1.3 Smooth turn by default.** `smoothTurn` true by default (in the .cs default and in the settings asset). The
turn rate follows the stick: zero inside the dead zone (0.15), then rising with the deflection up to
`smoothTurnSpeed` (90 degrees/s at full deflection; a response curve close to linear), the rate itself eased over
about 0.1 s so the start and stop do not jerk. Turning about the head's vertical axis as today. The comfort vignette
narrows while turning, in proportion to the turn rate (the same vignette the stick walk uses). The snap turn stays
available with `smoothTurn` false; slice 2 snap tests set it false and keep passing.

**Tests (W1)**
1. Hint panel centre within 30 degrees of the head forward for head pitch -80, -60, -30, 0, +30, +50 and yaw
   0, 90, 180 after 1 s.
2. Arrow: target within 25 degrees: arrow direction within 10 degrees of the direction to the target. Target behind,
   far left, far down: the arrow is inside 25 degrees of the head forward and its projected direction on the view
   plane is within 20 degrees of the target's projected direction.
3. Smooth turn: no turn inside the dead zone; full deflection held 1 s turns 90 +- 10 degrees; half deflection turns
   less than full; no frame-to-frame turn step above 3 degrees at 72 fps; the vignette is narrower while turning than
   at rest.
4. Snap turn still works with `smoothTurn` false (existing tests).

### W2: hands, watch, upper body, steps in walk mode

**W2.1 Art (Blender, `Tools/Blender/`).** Work gloves holding a Touch controller grip, left and right (mirrored):
fingers wrapped round a grip about 35 mm across, thumb resting up, padded knuckles, seams, a knit or leather cuff
(wet, dirty grey as the current glove colour), 1.5-2.5k triangles each, one shared small texture or the palette.
Origin and axes = the hand frame of `ControllerHands` (origin at the wrist, +z to the fingers, +y out of the back of
the hand). The left glove carries an empty `WatchMount` on the back of the wrist. A worn version of the wristwatch:
the same case and face (keeping the `Face` and digits children and the local frame Wristwatch.cs documents), with the
strap a closed band around the glove cuff. Jacket sleeves as two segments (upper arm, forearm) built to unit length
along +y like `Leg.fbx`, so Unity stretches them, the forearm hem covering the glove cuff. The torso closed at the
top: a collar or shoulder yoke so leaning far down never shows inside it; shoulders for the sleeves to start from.
Previews from the trainee's eye (pitch 45 / 70 / 88) and close-ups, in `Logs/blender/slice3/`, copied to the desktop
progress folder.

**W2.2 Gloves in the scene.** `ControllerHands` shows the new glove models instead of the primitive ones. The watch
in the controller case sits on the left glove's `WatchMount` (it moves with the glove, cannot drift from it); with a
tracked hand, as today on the wrist joint, with the worn model.

**W2.3 Arms.** New `ArmRig` (or inside the body stand-in): each shoulder point comes from the torso (about 0.19 m to
each side of the neck pivot, 0.18 m under the eyes, turning with the body heading, not with every head nod); a two-bone
arm (upper arm 0.30 m, forearm 0.192 m `[test]`) reaches from the shoulder to the glove's `SleeveEnd` (0.078 m behind the wrist, so the hem covers the cuff; supervisor decision A, 2026-12-16); the elbow bends down
and out, the elbow chosen from the hand's turn so the wrist stays within about 60 degrees of flexion and 25 of side
bend, a spread hand's roll shown half as forearm twist (headset verdict 2026-12-16); when the glove is further than
the arm's reach the shoulder comes forward up to 0.06 m, the hem slides back along the cuff up to 0.04 m and the bones
stretch up to 15 % (`ArmRig.ReachLimit`, about 0.67 m from the shoulder), and only beyond that the sleeve ends short of
the glove (never a rubber arm across the view). Arms show only when that side's glove shows (dream, a hand on
the controller); hidden at the kick with the legs and torso. With tracked hands the arm reaches the tracked wrist.

**W2.4 Steps in walk mode.** In `VoiceWaits`, real walking and the stick walk move the boots in steps the same way the
glides did: a boot stays planted while the body moves on; when the body is more than about 0.2 m from the middle of
the two boots (any direction: forward, back, sideways), the trailing or the far boot steps (heel off, swing, heel
down); stopping brings both under the body. Leaning out to look down (the head moves, the feet do not need to) does not
make the boots walk unless the support distance is passed. Turning in place (stick or real) turns the body and makes
small steps on the spot once the body has turned more than about 35 degrees from the feet; during a steady turn (faster
than 30 degrees/s) the boots pivot along and stay within about 25 degrees of the body (supervisor review 2026-12-17:
they trailed a held stick turn by 59). Boots stay on their surface
(plank top, slab) as today.

**Tests (W2)**
1. Glove models are the FBX ones, under both glove roots, with the glove material; the left glove has a WatchMount.
2. Controller case: the watch's position stays within 5 mm of the left glove's WatchMount over a moving glove path.
3. Arms: the forearm's end meets the glove's `SleeveEnd` within 1 cm when in reach; at 115 % of reach the sleeve still meets
   the glove's cuff, beyond the reach limit it ends short; no segment is stretched more than 15 %; the wrist within its
   limits for a set of hand poses; arms hidden when the gloves are hidden and after the kick.
4. Walk steps: a head moving at 0.5 m/s along the plank in VoiceWaits makes alternating steps, the planted boot does
   not slide (under 5 mm per frame); a lean of 0.15 m makes no step; walking sideways 0.4 m makes at least one step.
5. Render budget: site under 250k triangles, non-static renderer guard kept (raise it only by the counted new parts,
   with the count in the test comment).

Build notes (supervisor decisions, 2026-12-16): B, the torso is stretched from the level (standing) eye height, so the
shoulders stay put when the head nods; C, a hint target nearer than the panel (palm, watch, harness) gets the off-view
arrow direction (projected on the view plane, never pointing back at the eye).

Build note D (2026-12-16, eye probe): 1) a target nearer than the panel is pointed at where it appears from the arrow:
(target - arrow) projected across the line of sight to the arrow, face-on, 3 degrees away from the eye; a harness held
straight ahead gets an arrow pointing up at it from under the text. 2) A target beyond the panel in near mode keeps its
view-plane direction, its depth tilt clamped to hintArrowMaxTilt (30) as off view, so it is never seen end-on. 3) The
back is drawn over the scene too (font shader, no depth test, queue 3050; text and arrow 3100): one layer.

### W3: harness, take it, look at it, put it back

- `harness` action (`GuidedActions`), window from `harness` (30.7 s) to `nobody`, hold point at the end of the harness
  lines (41.1 s). Done when the harness has been held for 1.5 s while the head looks within 30 degrees of it (harness
  v3: of the nearest point of its hanging line, from the grip in the hand down to its lowest strap). Hint
  text: "Sağındaki emniyet kemerini al ve incele"; arrow to the harness. The hint hides while the harness is in a hand
  (the trainee is doing it) and shows again if it is put down or dropped before the action is done.
- Take: a hand trigger or index trigger on a controller whose glove palm is within 0.2 m of the harness (0.15 m until
  harness v3, 2026-12-17: a headset run needed 19 s and the film's help), or a pinch (index strength over 0.8) on a
  tracked hand that close. A press in reach takes it at once; an input already down when the hand arrives takes it
  after 0.3 s in reach (a grip squeezed on the way), but not from the other hand (taking it over needs a fresh press)
  and not by a hand it just slipped from until that hand lets go.
- Held (harness v3): two models, never shown together. The heap (`Harness_Resting`) lies on the pallets; on a take it
  is hidden and the held harness (`Harness_Held`, a skinned mesh hanging from its dorsal D-ring) is shown with its
  `GripPoint` in the glove's palm. It hangs upright: its back faces the eye (the heading from the head to the palm;
  the fingers only when there is no head or the palm is within 0.12 m of straight under the eye, where it keeps its
  last heading), the hand's pitch and roll do not tilt it; turned 35 degrees so it reads as 3D, and its lower end leans
  20 degrees towards the body's middle (`harnessHeldLean`, test value) so it hangs beside the forearm, not behind it
  (2026-12-22: with the yaw from the fingers and straight down, a natural hold showed it edge-on behind the forearm). Within 0.25 m of the surface under it, it tips
  over to lie flat, headed as the heap, back pad down (so taking it off the heap starts flat). Its two strap chains (14 bones) swing with a
  damped spring (Verlet, 72 Hz steps): moving or turning the hand swings them, they settle in about 1-2 s, and they
  rest on the pallets, plank or slab instead of passing through. Taken up again from lying (put back or fallen), the
  straps' own motion is held to 0.9 m/s until every strap point is within 8 cm of its hanging place (at most 3 s), then
  freed over 0.6 s; the hand's motion still carries them (2026-12-22: they swung down at up to 3 m/s).
- Put back: released with its grip within 0.4 m of the pallet top it lies down over 0.3 s until its grip is where the
  heap's grip lies, and stays there, the held harness lying (no swap to the heap's other shape; its straps settle on
  the pallets in 2 s, never faster than 1.5 m/s). Released elsewhere it falls straight down, turning to lie
  flat, to the surface under it (slab, or the plank, or the pallets) and lies there, back pad down, its straps
  settling (no swap to the heap); over the gap it falls to the street and is gone (hidden after 2 s). Still held at `must_cross`: it
  slips from the hand and falls the same way. At Idle (restart) the heap is back on the pallet.
- Grabbing needs no physics engine (hand-written fall, as the rest of the film). The harness lightning at `harness`
  still lights it wherever it is.

**Tests (W3)**
1. Grab only within 0.2 m (0.15 m until harness v3) and only in the window; out of reach no grab.
2. Held: the harness keeps its grab offset to the hand through a turn of the hand (harness v3: its GripPoint in the
   palm, its back to the eye turned 35 degrees and leaning 20 degrees inwards (no head: upright, yaw from the fingers); the straps swing and settle within 2 s and never go into
   the pallets or the slab; `HarnessV3Tests`).
3. Released near the pallet: back at rest pose within 0.35 s. Released over the slab: lies on the slab. Held at
   `must_cross`: falls.
4. The action completes after 1.5 s held and looked at; held without looking does not complete; the voice holds at
   41.1 s until done (or the trainer escape).
5. Restart puts it back on the pallet.

### W4: early fall

- Only in `VoiceWaits`, only before `kick`, only in the running film (not Idle, not paused, not the bedroom).
- Trigger: the head (real tracking; the stick cannot cause it, it is clamped as today) is over the gap (0.05 < s <
  gap length) and further than `earlyFallSide` (0.55 m `[test]`; 0.45 m until the user feedback of 2026-12-23) from
  the plank's rest line for `earlyFallDwell` (0.6 s `[test]`). The side walls at 0.45 m (0.35 m until 2026-12-23) keep
  showing from 0.35 m off the rest line as the warning before it. Leaning out to look down from a centred
  stance stays under the threshold; forward and backward limits never cause a fall (the wall only).
- What plays: the fall rush sound and instant black (as variant B), all site sound stopped, then black for
  `earlyFallBlack` (2 s), then the optional clip `earlyFallLine` (null for now: skipped, no wait) played in the black,
  then the timeline jumps to `black` and goes on: `wake`, "Hayatım, uyan", the bedroom, `end`, back to Idle, exactly as
  after a normal fall. Every cue between the trigger and `black` is skipped (no lines, no inner voices, no `kick`
  effects); open guided actions close without completing; the hint hides.
- Docs in the same step: DESIGN 11.5, 11.6, 11.9, BUILD_BRIEF 10, this plan's B2 and B3, and slice 1 test 7 ("no
  action brings the fall") read: except the early fall in VoiceWaits by real walking off the plank.

Build note (2026-12-16): where the slab's 0.75 m sideways limit still holds over the gap (0.05 < s <= 0.15) the stick
alone reaches 0.75 m, so there the threshold is that reach plus the same 0.10 m margin, 0.85 m, for s up to 0.25 (a lean
of 0.10 m from the stick's corner is not a fall either); from s = 0.25 on it is 0.45 m (`FilmDirector.EarlyFallSideAt`).
Update 2026-12-23 (user feedback): the same rule with the plank's side at 0.45 m and `earlyFallSide` 0.55 m: the margin
stays 0.10 m, so the corner threshold stays 0.85 m for s up to 0.25, and from s = 0.25 on it is 0.55 m. The stick
alone still never reaches it (0.45 m on the plank, 0.75 m at the corner).
A head that enters the zone in a frame the stick moved it counts nothing until it leaves the zone again: from a hair
past s = 0.15 beside the plank, `WalkLimits.ClampMove` lets the stick slide on along d = 0.75 into the zone.
Update 2026-12-24 (review): `ClampMove` no longer lets it: beside the plank past the narrowing the stick goes sideways and
back, not forward. The rule above stays as a second guard. Approved by the user on 2026-12-24.
Closed actions get the state `Cancelled` (neither `Done` nor `Assisted`; no `Completed`). The clock freezes in the black
(`CueTimeline.Freeze`) and jumps by table position to `black` (`CueTimeline.JumpTo`), so `cut` is skipped too. The voice
track at 109.3 s still holds the tail of the last line (spoken to 109.64 s): after an early fall it stays silent until
that span ends.

**Tests (W4)**
1. Head moved off the side over the gap past 0.55 m (0.45 m until 2026-12-23) for 0.6 s: black within one frame after the dwell, then the
   bedroom (`wake`) and `end`, no `kick` cue fired, no fall motion.
2. 0.5 m off the line for 2 s: no fall (wall shows). 0.6 m for 0.5 s then back: no fall. (0.4 m and 0.5 m until the
   user feedback of 2026-12-23.)
3. Stick input pushing sideways can never trigger it.
4. Past the forward or backward limit: no fall.
5. FixedFilm: no early fall whatever the head does.
6. With `earlyFallLine` set to a clip: it plays in the black before `wake`.

### Order and ownership
W1 and the W2 art run first, side by side (W1 owns `HintDisplay`, `WalkControls`, `ComfortVignette` and the turn and
hint settings; the art owns `Tools/Blender`). Then W2 Unity, then W3, then W4, one at a time (they share
`FilmDirector`, `FeetStandIn`, `SiteGreyboxBuilder` and the settings). Only one Unity process at a time. After each
step the supervisor reads the change and runs both suites. Acceptance tests for all four are written last by a
separate agent from this text only.
