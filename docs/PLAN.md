# Working at Height: Plan
Status: approved by the user (2026-12-09)

## Start
- Pitch: A 2-3 minute VR nightmare for working-at-height safety training. The trainee is alone on a rainy site, must cross a wet plank without permit or fall protection, listens to the two inner voices, falls, and wakes up in bed. Reference: the user's earlier KTO Disaster Sim (Quest), safety-training VR sims.
- Player story: "As a trainee I can step onto a wet plank high above the ground with nobody stopping me, in order to feel how real the risk is and remember the missing safety steps."
- Core loop: single linear run. Site intro -> pick up harness -> step on plank -> inner voices -> sway -> fall -> black -> wake up -> (optional debrief).
- Biggest unknown -> prototype: does being carried onto a virtual plank on Quest 2 (film mode) create real height fear without motion sickness, how much stronger is real walking (walk mode), and does the fall land without nausea? Prototype: grey-box plank at height with wind/rain audio, both modes, three fall variants (short real fall, instant black, slow sink and fade).
- Stop criterion: if testers on Quest 2 do not report height fear, or more than 1 in 5 feels sick after the fall variants, rethink interaction before building art.

## Milestones
| Milestone | Done means | Pillars it serves | Status |
|---|---|---|---|
| Prototype | Grey-box plank + audio + 3 fall variants on Quest 2; 3-5 people tested | 1 | built; waiting for the headset test (docs/PROTOTYPE_TEST.md) |
| Vertical slice | Full timeline with final narration and SFX, rough art, film mode and walk mode playable | 1, 2 | not started |
| Alpha | Final environment art (site, factory, bedroom), comfort options, 72 fps on Quest 2 | 1, 2, 3 | not started |
| Beta | Trainer flow (calibrate, start, restart, mode), tested with real trainees | 3 | not started |
| 1.0 | Delivered build (APK / Meta Horizon managed distribution) | all | not started |

## Decision log
### D-001 (2026-12-06) Engine: Unity 6 + Meta XR SDK. Status: accepted
- Context: Target is Meta Quest only (2, 3, 3S), standalone. Unity 6000.3.25f1 is installed; Meta's own Quest samples target Unity 6 with Meta XR SDK.
- Decision: Unity 6 (6000.3 LTS, fall back to 6000.0 LTS if a Meta package is incompatible), URP, Meta XR SDK (Core + Interaction SDK), Android build for Quest.
- Consequences: Quest-only APIs are fine; porting to other headsets would need OpenXR rework. Quest 2 sets the performance budget (72 fps, mobile URP).

### D-002 (2026-12-06) Narration recording is final; timing is editable. Status: accepted
- Context: User supplied the 2:08 narration (`audio/narration_full_mix.aif`, originally "Yüksekte Çalışma.aif", 192 kHz float stereo) with SFX mixed in.
- Decision: Keep the voice lines; stretch or cut pauses to fit the action. Ask the user for separated stems (voice only, SFX only) so the timeline can be re-timed.
- Consequences: Scene beats are anchored to narration timestamps (see docs/narration.md).

### D-003 (2026-12-06) Turkish only for now. Status: accepted
- Context: The user wants Turkish only for now; English may come later but is out of current scope.
- Decision: No localization work. Scene beats are still triggered by named cue points on the narration track rather than hard-coded seconds, because the narration will be re-timed anyway (D-002); this also keeps a later language swap cheap.
- Consequences: Adding English later means recording the narration and setting its cue points, plus a string table if there is on-screen text.

### D-004 (2026-12-06) Interaction design decisions. Status: accepted
- Context: The user answered the open design questions; full design in docs/DESIGN.md.
- Decision: Walk mode (real walking) plus stationary fallback mode. Hand tracking first, controllers also work. Fall target: short real fall, black before impact (prototype still compares three variants). Narration waits at action lines, then the world moves the trainee; the fall always happens. No debrief in VR. Trainer gets start/restart only: no report, no stored data. No physical plank; an optional floor mark that the virtual plank is aligned to.
- Consequences: A room calibration step is needed. Narration must be cut per line from the voice stem (the user can supply stems). Session report and in-VR debrief are out of scope.
- Partly superseded by D-005: mode roles and "narration waits".

### D-005 (2026-12-06) A film with a little interaction. Status: accepted
- Context: The design had grown rules for trainees who rush, stop, step off or turn back (early falls, waiting narration). The user rejected that direction: no running ahead; it should feel like a film with little interaction.
- Decision: The timeline is fixed and identical for every trainee. Film mode (in place, carried by the scene) is the default; walk mode is optional and limited to what the narration has reached, with the view dimming beyond it. The three hand moments stay but nothing waits for them. The fall has one cause: the timeline.
- Consequences: No holds, jumps or early-fall logic. Film mode needs no room setup or calibration; those belong to walk mode only. Every trainee is moved artificially twice in film mode, so glide comfort becomes a prototype question. Stems are still wanted for 3D sound, no longer for waiting.

### D-006 (2026-12-07) Realistic art pulled forward, before the Quest feel check. Status: accepted
- Context: The Prototype milestone was meant to stay grey-box (BUILD_BRIEF "Out of scope": final art), and the plan's stop criterion says to rethink interaction before building art. The headset feel check of step 2 has not happened yet (no Quest at hand). The user asked to move on to making the surroundings as realistic as possible now.
- Decision: Start a realism pass on the site now. First free CC0 textures (Poly Haven) and code-built detail; in parallel a shortlist of Unity Asset Store packs (buildings, construction props, vehicles, people, industry) for the user to pick and buy. The builder keeps a switch between the grey-box and the textured look, so the headset check can compare both. Falls, timeline and later prototype steps wait.
- Consequences: Art work may be partly wasted if the headset check shows the approach does not work. Quest 2 frame rate with textures and baked light must be measured on the device before the art grows further (budget: 750k-1M triangles, 200-300 draw calls per Meta's guidance).

### D-007 (2026-12-07) Film timeline built before the headset check; vertigo stretch in the shader. Status: accepted
- Context: The user asked for the scene effects, walking and the fall with tests while away from the PC (BUILD_BRIEF steps 3-6). DESIGN 12.6 describes the vertigo effect as one group of objects scaled vertically. The site's surroundings are static batched and baked, so scaling a transform group would break batching and stretch nothing that is batched.
- Decision: Steps 3-6 are built in film mode on the fixed cue table (`CueTimeline`, `FilmDirector`); walk mode, the trainer menu and the hand moments wait. The vertigo stretch is done in the site shader (`WorkingAtHeight/Simple Lit Vertigo`, global `_VertigoScale`, world y < 0 only); the visual result is the one DESIGN 12.6 describes. Culling bounds of everything below the slab are widened at start so stretched geometry is not culled. Lightning is a global shader term (`_LightningFlash`) because the light is baked.
- Consequences: Everything that should stretch must use the site shader (particles do not). The headset check still decides glides, fall variant and vertigo strength; the numbers are in `PrototypeSettings`.

### D-008 (2026-12-07) The plank never falls. Status: accepted
- Context: DESIGN 13.4 had the plank shoot out and spin away at `kick`. The narration mix does not say the plank falls ("kalas sallanıyor", "sarsılıyorsun"), and no falling-wood sound was detected in it.
- Decision (user): the plank stays. At `kick` it snaps sideways (12 cm, 6 degrees of rock, in 0.1 s) and holds; the trainee falls.
- Consequences: DESIGN 13.4 and the cue table text updated; `PrototypeSettings.kickSide`, `kickRock`, `kickTime` replace the old kick speed and spin.

### D-009 (2026-12-07) Art made in Blender from code, as a kit of parts placed by the Unity builder. Status: accepted
- Context: The user found the assets and the overall look below expectation (cars were boxes; buildings, light and people weak) and asked to generate everything in Blender, cutting the parts nobody sees.
- Decision: Blender scripts under `Tools/Blender/` build parts (vehicles, facade bays, frame and street pieces) and export FBX or textures. The Unity builder stays the only owner of the layout: it swaps boxes for parts one category at a time, so names, positions and scene tests keep their meaning. The baked lightmaps are too coarse to shade small depth (8 texels/m near the trainee, about 2.4 in the surroundings), so facade depth is rendered into the textures in Blender (Cycles, overcast sky) and stays a flat box in Unity. Visibility trimming comes last, on the final merged meshes, after the bake (delete triangles only, keep vertices and lightmap UVs), and only if the measured triangle count needs it.
- Consequences: The desktop free camera may see missing back faces once trimming is done; accepted, it is a developer tool. A 360 backdrop, if used, may only hold what lies beyond about 30-40 m and above the slab plane, because the vertigo stretch moves the 3D ground but not the image.

### D-010 (2026-12-22) The voice does not wait at "Bir adım daha atıyorsun". Status: accepted
- Context: with waitForever every action waited for the trainee, `one_more` included (hold at 98.35 s). An audit of the voice track found no silence in that line (none from 97.60 to past 99.75 s), so the hold split it: "Bir adım daha… [wait] …atıyorsun".
- Decision (user): `one_more` does not wait; a trainee who does not take the second step is not carried (walk mode) and falls from where they stand.
- Consequences: no hint for `one_more`; a real step inside its window still counts (creak). From the `one_more` cue the backward limit 0.6 holds once the head is past it, so nobody walks back onto the slab before the fall. INTERACTION_PLAN A2 and B4 and DESIGN 11.5 note the change.
