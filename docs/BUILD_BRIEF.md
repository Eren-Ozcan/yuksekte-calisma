# Build brief: Prototype milestone
Written 2026-12-06 for the implementing session. Scope: the **Prototype** row of `docs/PLAN.md` only.

## Read first
1. `CLAUDE.md` (project rules), `docs/VISION.md` (pillars, Never list)
2. `docs/DESIGN.md` (the design; tags show what is decided, assumed, or left to the prototype). Sections 1-10 say what the experience is. Sections 11-13 are the specification to implement: 11 runtime logic (fixed timeline, the two modes, hand moments, priorities, case table), 12 space and tracking (frames, permitted offsets, invariants), 13 fear direction (events and numbers on the plank, fall timing). Where an overview in 1-10 and a rule in 11-13 seem to differ, 11-13 win; report the difference.
3. `docs/narration.md` (lines, timestamps, cue names in DESIGN section 6)
4. `docs/scene.md`, `docs/PLAN.md`
5. `docs/PROGRESS.md` if it exists: a previous session's state. Continue from it.

## What the prototype must answer
The product is a film the trainee stands inside, with a little interaction (DESIGN 11, principle). Three questions:
1. Does film mode, where the scene carries a standing or seated trainee onto the plank, create real fear of height on Quest 2, and do its two glides cause discomfort?
2. How much stronger is walk mode, where the trainee covers the same distance on foot? Is the difference worth the room setup?
3. Which fall variant lands without nausea?

(PLAN "Biggest unknown" and "Stop criterion".) Everything in this milestone serves these answers. Art quality does not.

## Deliverable
An APK that runs standalone on Quest 2 (and 3/3S) at 72 fps, grey-box visuals, with:

1. **Grey-box site** (DESIGN 5): two slabs, 6 m gap, 9 m above a street, plank 7.2 m x 0.40 m x 0.08 m (DESIGN 5; user decisions up to 2026-12-08). Blocks for the opposite building, the factory, the city behind. A few moving boxes as cars below. Overcast lighting, fog. Simple rain particles near the trainee.
2. **Fixed timeline with cues** (DESIGN 6, 11.2): a cue system keyed by name. Play `audio/narration_full_mix.aif` (convert to 48 kHz for Unity; keep the original untouched) and fire cues at the times in `narration.md` and DESIGN 13.4. The timeline never waits, jumps or seeks. Keep audio sources behind the cue system so that separate voice, effect and music files can replace the mix later without changing the timing code.
3. **Film mode** (DESIGN 11.4, 12.4, 12.5), the default: trainee in place, two glides, seated lift, dimming when they leave their spot.
4. **Hand moments** (DESIGN 11.3): right palm up (drops on the palm), left wrist watch, pick up the harness (a grey-box stand-in is fine). Optional for the trainee: a response if done, nothing if not. Hand tracking first; controllers must also work.
5. **On the plank** (DESIGN 6.1, 13.3): feet stand-in visible when looking down, the scripted events below and around, slip, sway and lurch of the plank object.
6. **Three fall variants** (DESIGN 6.3, 13.4), switchable from the trainer menu: A short real fall then black, B instant black with sound, C the plank tips while the view sinks slowly and fades. The view is never rotated in any variant.
7. **Vertigo effect** (DESIGN 12.6): everything below the slab stretches away when the trainee looks down from the plank. Strength adjustable, including off. Never change the camera field of view.
8. **Bedroom stand-in** (DESIGN 6.4, 12.7): a grey-box room with the sitting-up viewpoint, enough to judge the wake-up transition.
9. **Session flow** (DESIGN 4, 11.7): Idle, automatic start, end and return to Idle, pause when the headset comes off.
10. **Walk mode** (DESIGN 3, 11.5), optional, chosen in the trainer menu: room calibration that persists, unlocked range with dimming beyond it, forced advance for a trainee who does not walk. Early fall (VISION "Early fall", added 2026-12-16; DESIGN 11.6): in VoiceWaits before `kick`, real walking off the side of the plank over the gap falls at once (instant black with the fall rush) and the film goes on at `black`; nothing else brings, delays or avoids the fall.
11. **Trainer menu**: mode (Film / Yürüyerek), fall variant, vertigo strength, recalibrate, restart.
12. `docs/PROTOTYPE_TEST.md`: a one-page test sheet for 3-5 testers (per tester: mode, standing or seated, fall variant, fear of height 1-5, discomfort during the glides 1-5, nausea after the fall 1-5, free comments), plus setup steps for the room.

Every row of the case table in DESIGN 11.9 must behave as written.

## Out of scope for this milestone
Final art, real city/OSB models, final SFX and 3D audio rebuild, narration cut into clips, polish of the bedroom, session reports, English, store features.

## Order of work
The order puts the prototype questions on a headset as early as possible and leaves the supporting flow for later. Finish a step before starting the next: it builds, it runs on the device (or is listed as not verified), and `docs/PROGRESS.md` is updated.

| Step | Build | Done when |
|---|---|---|
| 1. Toolchain | Unity project, URP, Meta XR SDK, Android settings, empty scene with hand tracking | An APK installs and launches on a Quest; frame rate measured on device |
| 2. The plank, film mode | Two slabs, the gap, the street 9 m below with moving boxes, the plank, feet stand-in. The rig placement component (DESIGN 12) and the two glides, triggered by a temporary debug input | A person standing still is carried onto the plank in the headset and can look down. **Stop here and hand the build to the user for a first feel check before going on** |
| 3. The fall | Three fall variants, switchable by a temporary debug input | Each variant can be triggered and ends in black |
| 4. Timeline | Cue system, narration mix playing, cues firing by name, glides and fall driven by cues, hand moments | A full film-mode run from `intro` to `end` plays with every cue firing and no input |
| 5. Fear direction | Scripted events of DESIGN 13.2 and 13.3, plank slip, sway and lurch, vertigo effect | The plank section plays as the table in 13.3 describes |
| 6. Session flow | Idle, automatic start, end and return, pause on headset removal, seated lift, bedroom stand-in, trainer menu | Two sessions run back to back without touching a controller, one standing and one seated |
| 7. Walk mode | Room calibration with persistence, unlocked range and dimming, forced advance | A walked run plays start to end; every walk-mode row of DESIGN 11.9 behaves as written |
| 8. Close | Performance pass on Quest 2, `docs/PROTOTYPE_TEST.md`, final report | Report delivered |

`docs/PROGRESS.md` is the memory between sessions. Keep it short: per step its state (done / in progress / blocked), what was verified on device and what was not, deviations from DESIGN, and the values chosen for `[assumed]` items. A new session reads it first and continues from there.

If step 2 shows the approach cannot work (performance, the glide makes people unwell, or the user reports no sense of height), stop and report. Do not build steps 3-8 on top of it.

## Watch out for
- **Editor is not the device.** Hand tracking, frame rate, boundary behaviour and comfort differ on the headset. A step tested only in the editor or a simulator is not verified.
- **The trainee is a real person walking blind.** DESIGN 12 lists the only ways the view may move without the trainee's body moving it, and its invariants (12.2) are requirements. One component owns the rig placement; if you find yourself moving the rig or the camera from anywhere else, stop. Nothing is re-placed on tracking loss, pause, resume or system recenter. Floor height must match the real floor, or the plank feels wrong and people stumble.
- **The fall times are measured from loudness only.** The `kick` and `cut` times in DESIGN 13.4 come from the mix's loudness curve. Check them against the waveform and correct the cue data, not the design, if they are off by a few tenths.
- **Hands disappear.** Hand tracking drops when hands leave the cameras' view or in poor light. Nothing may depend on a hand being tracked: hand moments are optional responses, and a lost hand never blocks or breaks the timeline.
- **It is a film.** If a piece of logic lets the trainee change when something happens (wait for them, skip ahead, fall early), it contradicts the design. The trainee's position only decides whether the view is dimmed.
- **People differ.** Trainee height varies widely; some will stand still, some will rush, some will crouch or reach for the floor. Thresholds use head position relative to the plank, not absolute heights.
- **Performance first, not last.** Measure on Quest 2 at step 1 and again whenever the scene grows. Rain particles, transparency, fog and real-time shadows are the usual costs.
- **Turkish text.** The font atlas must contain ç ğ ı İ ö ş ü. Never use culture-sensitive upper/lower-casing or comparison on identifiers or cue names (the Turkish dotted/dotless i breaks them): use invariant culture.
- **Audio file.** The source is 192 kHz float AIFF. Convert a copy to 48 kHz; do not import the original into Unity and do not overwrite it.
- **Headless Unity.** Batch-mode runs have rewritten TextMesh Pro atlases and project settings in the user's other projects. After every headless run or build, check which files changed and revert what is unrelated.
- **Cue names are a contract.** The names in DESIGN sections 6 and 11.2 are used by data, code and later audio work. Do not rename them.
- **Numbers are starting values.** Every number in DESIGN 11-13 goes into the one settings asset, under the name the design uses, so that a tuning session with testers changes data and not code.
- **Scope.** This is a grey-box prototype. Time spent on looks, extra settings or generality that the two prototype questions do not need is time lost.

## Getting help
A second opinion can come from two places. Use whichever the session has; if both are present, prefer the advisor tool for in-the-moment decisions and the subagent for step reviews and questions that need fresh eyes on the files. Subagents never run on Fable (user decision 2026-12-16): always pass the Agent tool an explicit `model` other than Fable.

1. **Advisor tool** (Claude Code's experimental advisor, on when the session shows "Advisor Tool (experimental) is on"). It sees the whole conversation, so it needs no briefing. The user turns it on (`/advisor fable`, or `advisorModel` in settings); do not change settings yourself.
2. **Project subagent `fable-advisor`** (`.claude/agents/fable-advisor.md`, read-only, runs on Opus despite its name). Call it with the Agent tool, `subagent_type: "fable-advisor"`. If that agent type is not listed in the session, start a general-purpose agent with the model set to Opus and give it the same instructions. It starts with no memory of your session.

If neither is available, say so in `docs/PROGRESS.md` and bring the question to the user.

The rules below apply to both. Ask when:
- two real attempts at the same problem have failed, or you notice you are repeating an approach;
- an architecture choice will be expensive to undo (the cue system's shape, how calibration is stored, how the world is moved relative to the tracking space);
- a DESIGN item looks impossible or unsafe on Quest 2 and you need the nearest working option;
- a comfort or safety question has no clear answer in DESIGN section 8;
- step 2, step 7 and step 8 are finished: ask for a review of that step before moving on.

Do not ask it for routine work, for API facts the documentation answers, or to make product decisions.

How to ask the subagent: give it the question, what you tried and what happened (exact error text, file paths, the DESIGN section involved), and what kind of answer you need. Ask one problem per call.

What to do with the answer: it is advice, not proof. Check any API name, setting or number it gives against the documentation or the device before relying on it. Record in `docs/PROGRESS.md` what you asked and what you decided.

What goes to the user instead of the advisor: anything tagged `[decided]` or `[firm]`, the Never list, changes to `docs/VISION.md`, a wish to drop or replace a deliverable, and anything that needs a person in the headset. Ask in Turkish, with your recommendation.

## Constraints
- Unity 6 (6000.3.25f1 is installed), URP, Meta XR SDK (Core + Interaction SDK), Android, Quest only (PLAN D-001). Create the Unity project in this repository root so `docs/` and `CLAUDE.md` sit beside `Assets/`.
- Do not guess Meta XR SDK or Unity APIs, package names, or project settings. Read the current documentation (Context7 or Meta's docs) before using hand tracking, passthrough, boundary, anchors/persisted calibration, and build settings. If a design item cannot be done the way DESIGN describes on Quest 2, say so and propose the nearest working option; do not silently drop it.
- Performance: 72 fps on Quest 2 is a requirement from the first build. Measure on device, not in the editor.
- Comfort rules in DESIGN 8 are requirements: no camera roll, no field-of-view change, narrowed view during any artificial movement.
- Vision "Never": there is no way to reach the other side. If an implementation choice would create one, stop and ask.
- Code, comments, file names, commit messages in English. On-screen text in Turkish, in one string table.
- The folder is not yet a git repository. Do not init, commit, or push unless the user asks. Add a Unity `.gitignore` anyway. Keep the 192 kHz `.aif` out of any future commit plan decision until the user decides (it is large).
- Headless Unity runs and builds can change unrelated files: check what changed after each one.
- Items tagged `[assumed]` in DESIGN are proposals. Implement them as written, keep their numbers in one tunable settings asset, and list them in the final report so the user can confirm or change them.
- `docs/VISION.md` is not edited without the user's approval.

## Verification
- Build the APK and, if a Quest is connected over adb, install and launch it; read the device log for errors and frame timing.
- What cannot be checked without a person in the headset (fear, nausea, hand gestures feeling right, calibration in a real room) must be listed as "not verified" with the exact steps the user should run from `docs/PROTOTYPE_TEST.md`.

## Final report
What was built, what deviates from DESIGN and why, every `[assumed]` value used, measured frame rate, what is not verified, and the open questions for the user.
