# Working at Height: Design
Last updated: 2026-12-06 · Status: draft, built from the user's decisions of 2026-12-06

Read with: `docs/VISION.md` (why), `docs/scene.md` (the user's scene description), `docs/narration.md` (lines and timestamps), `docs/PLAN.md` (milestones, decision log).

Tags: `[decided]` = the user chose it. `[assumed]` = Claude's proposal, not yet confirmed by the user. `[test]` = settled by the prototype.

## 1. Experience in one paragraph
A film the trainee stands inside, with a little interaction. The trainee puts on the headset in a training room and finds themselves alone on the open slab of a building under construction in rainy Istanbul. A narrator speaks in second person. The trainee can open a hand to the rain, check a watch and pick up a filthy harness; the film does not wait for any of it. Then the scene carries them out onto a wet plank about 9 m above a street with traffic. Two inner voices argue. The plank sways, the trainee falls for under a second, the world goes black, and they wake up in a bedroom. The headset comes off and the trainer runs the debrief. As an option the trainer can let the trainee walk the plank with their own feet; the film's timing stays the same.

## 2. Decisions from the user (2026-12-06)
| Topic | Decision |
|---|---|
| Feel | A film with a little interaction. The timeline is fixed; the trainee cannot run ahead, cause an early fall, or make the film wait. `[decided]` **Replaced 2026-12-13 (user: the experience is to be interactive, model B):** a film the trainee acts out. The voice says an action, the trainee does it inside tight limits, the voice waits a few seconds at the end of the line and then the film does it itself. Still true: nobody can run ahead, nothing delays or avoids the fall (since 2026-12-16 walking off the plank brings it early, 11.6), and from `one_more` on nothing waits. Rules and the action table: docs/INTERACTION_PLAN.md. The fixed film stays in the build as `InteractionModel.FixedFilm`. |
| Movement | Two modes. **Film mode** (default): the trainee stands or sits in place and the scene carries them forward with the narration. **Walk mode** (optional, trainer's choice): the trainee physically walks the plank, but only as far as the narration has reached; going further dims the view. `[decided]` |
| Hand moments | Open palm, watch, harness all stay, none required: doing them gets a response, not doing them changes nothing. `[decided]` **Since 2026-12-13:** guided actions (palm, factory, watch, look around, harness, look across, look at the plank, the two steps, later arms and body check). Not doing one makes the voice wait up to its limit (6 or 8 s), then the film does it; no score, no fail. |
| Input | Hand tracking first. Controllers also work if the trainee holds them. `[decided]` |
| Fall | Short real fall (about 0.7-1.0 s of falling), black-out before impact. The prototype still compares it with the two other variants. `[decided]` `[test]` |
| Trainee stops or refuses | The film carries them. The fall always happens, at the same moment for everyone. (An earlier decision that the narration waits was replaced by the film decision.) `[decided]` Since 2026-12-13 the narration waits again, but only before `one_more` and only up to each action's limit; the fall is at the same place in the recording for everyone, up to about a minute later on the wall clock for a trainee who does nothing. |
| Debrief | None in VR. The experience ends on "İyisin"; the trainer debriefs. `[decided]` |
| Trainer tools | Start and restart only. No report, no names, no stored data. The trainer watches through Quest's own casting. `[decided]` |
| Physical prop | No real plank. The room floor may be marked (tape) as an imaginary plank, and the virtual plank is aligned to that mark. Must also work with no mark. `[decided]` |
| Audio | Separate stems (voice only, SFX/music only) are available or obtainable. `[decided]` Update 2026-12-08: not available for now; the voice is separated locally (section 7); a dry recording is requested from the studio (docs/STUDIO_REQUEST.md). |

## 3. Room setup and calibration
- Film mode needs only standing or chair space, no floor mark and no calibration. Everything else in this section is for walk mode.
- Clear floor: 3.5 m long x 1.5 m wide minimum for walk mode. `[assumed]`
- Optional floor mark: a tape strip 2.5 m long, about 40 cm wide (the plank's width), with a cross mark 0.6 m before its start (the start spot).
- Calibration (trainer, once per room): in passthrough, the trainer marks the start spot and the far end of the tape (touch the floor with a controller, or pinch at each point). The play axis is stored and reused for every later session in that room. If no tape is used, the trainer marks any start spot and walking direction. `[assumed]`
- Recalibration is available from the trainer menu only.
- A spotter (the trainer) stands beside the trainee in walk mode. This goes into the delivery instructions, not the software.

## 4. Session flow
1. **Idle.** Dark, quiet space. Film mode: text "Rahat bir şekilde dur, birazdan başlıyor"; the run starts when the trainee has stood or sat still, looking ahead, for 3 s. Walk mode: a floor mark shows where to stand; text: "Hazır olduğunda işaretin üzerinde dur." Trainer menu (mode: Film / Yürüyerek, recalibrate, quit) opens with a controller button or a long two-hand pinch held out of the trainee's normal view. `[assumed]`
2. **Start.** After the 3 s (still in film mode, on the mark in walk mode): fade in to the site. The narration begins.
3. **Scenario** (section 6).
4. **End.** After "İyisin": hold 3 s, fade to black, text "Gözlüğü çıkarabilirsin." Then back to Idle for the next trainee.
5. **Interruptions.** Headset removed: pause and mute; put back within 60 s resumes, later returns to Idle. Moving out of place (film mode) or past what the narration has unlocked (walk mode): the view dims until the trainee is back. Details in 11.4, 11.5, 11.7.

## 5. Scene layout
Source: `docs/scene.md`. Numbers below are proposals. `[assumed]`
- Player building: concrete frame under construction, no walls on the open side. The trainee stands on the 3rd-floor slab edge, about 9 m above the street.
- Opposite building: unfinished, lower in total height; its top slab sits level with the trainee's slab so the plank is horizontal. (The user said "for example 3 and 2 storeys"; a level plank is required because the trainee walks on a flat real floor. Confirm the look with the user's visual reference.)
- Gap: 6 m. Plank: 7.2 m long, 40 cm wide (user decision 2026-12-08, was 25 cm), 8 cm thick, wet, slightly bowed, resting loose on both slab edges, no guardrail, no anchor line anywhere.
- Ahead, beyond the opposite building: the organised industrial zone (OSB); one factory is lit and readable as "the factory" from the narration.
- Behind: dense Istanbul cityscape.
- Below: a street with moving cars and a few pedestrians, puddles, wet asphalt.
- Start spot: 0.6 m from the slab edge. Beside it at hip height (on a stack of pallets, right-hand side): the harness. No bending needed.
- Weather: overcast morning (section 14 `watch`: 07:47; was "late afternoon"), steady rain, gusting wind from behind, distant thunder. Fog and rain haze hide the far distance (also the performance trick).
- Look: realistic. Detail budget goes to the plank, the slab edge, the harness, hands, and the street directly below; the city and OSB are low-detail geometry or a backdrop.

## 6. Timeline
Beats are driven by **named cues**, not hard-coded seconds (PLAN D-003). Times are from the current mix and may shift if the recording is re-timed.

The timeline is fixed: it never waits for the trainee and never skips. The last column lists what the trainee may do at that point; none of it is required. Section 11 is the authority; the table below is the overview.

| Cue | ~Time | Line (short) | What happens | Trainee may |
|---|---|---|---|---|
| `intro` | 0 | (ambience) | Fade in. Rain, distant thunder. | |
| `weather` | 5.6 | Bugün hava rüzgarlı... | Rain and wind bed full. | |
| `palm` | 9.4 | Sağ elini açıyorsun... | Drops splash on the open right palm (visual + sound at the hand; haptic if a controller is held). | Open the right palm |
| `factory` | 13.9 | Kafanı kaldırıyorsun... | Factory lights catch the eye ahead. | |
| `watch` | 18.9 | Saatine bakıyorsun... | Wristwatch on the left wrist shows the shift is not over. | Raise the left wrist |
| `alone` | 24.7 | Bir inşaattasın... | Nothing moves on the site. Empty scaffolds, a tarp flapping. | |
| `harness` | 30.7 | Hemen yanında emniyet kemeri... | Harness highlighted briefly by a lightning flash. | Pick it up |
| `dirty` | 35.2 | Yağlı, oldukça kirli... | Oil stains, frayed webbing visible up close. Gust from behind (audio pans rear, rain streaks tilt). | |
| `must_cross` | 41.4 | Karşıya geçmen gerekiyor... | If still held, the greasy harness slips out of the hand and drops to the slab. | |
| `plank` | 45.5 | ...tek şey bir kalas. | Lightning lights the plank. | |
| `step_on` | 50.8 | Ayağını kaldırıyorsun... | The scene carries the trainee onto the plank. Creak, slight flex. | Walk mode: step on themselves |
| `nobody` | 56.6-73 | Kimse dur demiyor... | Storm swell. Trainee stands on the first part of the plank. Cars pass below. | |
| `slippery` | 76.3 | Kalas ıslak ve kaygan... | Small foot-slip: plank jolts a few cm sideways with a squeak. | |
| `voices` | 80.7-96 | Çıkma! / Bir şey olmaz... | Voice A (warning) and voice B (shortcut) are placed in space: A behind toward the safe slab, B close, at the ear, ahead. Music bed rises. | |
| `one_more` | 97.6 | Bir adım daha atıyorsun. | The scene carries the trainee one step further out. | Walk mode: take the step themselves |
| `cant_stop` | 99.2-103 | Durduramıyorsun kendini... | | |
| `sway` | 103.9 | Bacakların titremeye başlıyor... | Plank sways visibly, growing. | |
| `jolt` | 106.6 | ...sarsılıyorsun. | The plank lurches; the trainee is still standing. | |
| `kick` | 108.4 | (end of the line) | The plank snaps sideways and throws the trainee off; it stays in place. **Fall** (6.3, 13.4). | |
| `cut` | 109.3 | (loudest instant) | Hard cut to black. | |
| `black` | 109.3-114 | (silence) | Black, near silence. | |
| `wake` | 113.6 | Hayatım, uyan. | Voice in the dark, then fade in to the bedroom (6.4). Woman's voice from the trainee's side. | |
| `nightmare` | 119.0 | Oh, kabusmuş. | Breathing, relief. | |
| `check_body` | 121.8 | Vücudunu yokluyorsun. | Trainee sees their own hands; touching the chest gives a soft thump. | Touch their own body |
| `end` | 126.3 | İyisin. | End sequence (section 4). | |

The two uncertain lines were settled on 2026-12-08 from the separated voice track: 62.6 "Kimse \"yüksekte çalışıyorsun, izin almadan çıkamazsın\" demiyor." and 94.0 (voice B) "İşine karışan kimse yok." (`narration.md`).

### 6.1 On the plank (both modes)
- The trainee is taken out in two stages: to about 0.5 m past the edge at `step_on`, to about 1.5 m at `one_more`. In walk mode they may cover these stages on foot (limits in section 11.5) and never need to walk more than about 2.2 m. `[assumed]`
- Height sells itself only if the trainee looks down: the street below has motion (cars, a pedestrian with an umbrella) and sound placed down there.
- Vertigo effect (from `scene.md`): while the trainee is on the plank and looks down past about 45 degrees, the street below slowly drops away and stretches (geometry below moves or scales; the camera's field of view never changes). Strength and speed are prototype settings; must be switchable off. `[test]`
- The trainee's body: boots and lower legs under the head position, with simple procedural steps, so looking down shows feet on the plank. Hands from hand tracking, in wet work gloves or bare. `[test]` With the Touch controllers held, a work glove sits on each controller: a relaxed open hand while it holds nothing, closing to the fist round the grip as the grip button is squeezed and while that hand holds the harness (user request 2026-12-24, `ControllerHands`). `[decided]`
- Plank reacts to the trainee: creak sounds per step, slight flex under the head position, more sway further out.

### 6.2 No way to win (Vision "Never")
The fall comes from the film, at the same moment for every trainee. Nothing the trainee does brings it forward, delays it or avoids it. Exact rules in section 11, the motion in section 12.
- **Film mode:** the scene carries the trainee; there is nothing to win or lose.
- **Walk mode, too slow or refusing:** the plank slides under the trainee's feet so they end up where the film needs them. This matches "durduramıyorsun kendini".
- **Walk mode, too fast, off the side, or wandering:** the view dims until they are back where the narration has reached. No early fall. `[assumed]` **Changed 2026-12-16:** walls instead of the dim (11.5), and really stepping off the plank's side over the gap is the early fall (11.6).
- There is no path that reaches the opposite building.

### 6.3 The fall
- The plank never falls (user decision 2026-12-07): at `kick` it snaps sideways and holds; the trainee falls, the plank stays.
- Default (variant A): the plank snaps sideways, the view drops with real acceleration for under a second, the street rushes up, thunder crash, hard cut to black before impact. No impact image, no rotation of the view. `[test]`
- Prototype compares the variants on Quest 2 (PLAN stop criterion; Void was added on 2026-12-08, see below): A) this default, B) instant black at the kick with sound only, C) slow: the plank tips, the view sinks slowly and fades. "Tilt" in PLAN means the plank tilts; the view is never rotated in any variant.
- Variant Void (user decision 2026-12-08): at the kick the whole world vanishes (buildings, streets, plank, rain); the trainee falls with the same drop as A through a dark grey void, only rain streaks rushing upward around them, hard cut at `cut`. Their own legs stay visible. `[test]`
- In every variant the vertigo stretch returns to none at the kick and stays there (user feedback 2026-12-08: a frozen stretch bent the buildings during the drop). Variants A and Void show upward rain streaks in a ring 1-4 m around the head (the real rain falls almost as fast as the trainee, so it does not show the speed).
- Timing, curves and numbers: section 13.4.
- Walk mode: the trainee is standing on a real floor during the fall. The spotter matters most here.

### 6.4 Bedroom
- Fade in from black, warm dim morning light, dry indoor sound. Rain is heard and seen only on the window glass, behind closed curtains with a gap (section 14, `wake`; this replaces the earlier "no rain").
- Viewpoint: sitting up in bed, blanket over the legs below, for a standing and a seated trainee alike. Placement rule in section 12.7. No rotation of the view at any point. `[test]`
- The partner is seen (user decision 2026-12-23; until then she was heard, not shown): she sits up on her half of the bed, on the trainee's left, her legs under the same duvet, turned towards the trainee and looking a little down at them. She stays seated for the whole bedroom; her slippers are on the floor by her side of the bed. Model: `Tools/Blender/partner_mpfb.py`, in the game as `Bed/Partner` on the kit's `Bed_Double_Partner`. No alarm sound is in the mix; none is added unless the user asks.

### 6.5 The two modes
**Changed 2026-12-13 (user decision after the second headset run): walk only.** The trainee walks, for real or with
the left thumbstick, and turns with the right one; nobody is carried; the voice waits for each action (docs/
INTERACTION_PLAN.md, slice 2). Film mode below remains only as the `FixedFilm` switch for the mixdown and tests.
- **Film mode (default).** The trainee does not walk. At `step_on` and `one_more` the scene advances in short glides (sections 11.4, 12.4). Works seated: eye height is raised to standing height (section 12.5). No room setup.
- **Walk mode (optional).** Same film, same timing; the trainee covers the two stages on foot if they want to (section 11.5). Needs the room setup of section 3 and a spotter.
- Which fall variant each mode ships with comes from the prototype result.

## 7. Audio
- Voice: narrator clips per line from the voice stem; inner voices A and B as separate positioned sources if the stems allow, otherwise from the narrator track.
- Rebuilt in 3D from the SFX stem or new recordings: rain bed, rain on plank/tarp/metal, wind gusts (directional), thunder, plank creaks, foot slip, traffic below, city hum behind, fall whoosh, bedroom room tone.
- Music bed from the music stem, tied to cues. Until stems exist (2026-12-09): a sparse synthesised drone on D (`music_drone_loop.wav`, Tools/make_drone.py) from `voices` to `kick`, where it cuts in 0.2 s.
- Mix (audit 2026-12-09): the narration is levelled per phrase to -22 dBFS (Tools/level_voice.py, `voice_full_leveled.wav`); the bed sits at least 10 dB under it; a master gain and peak limiter on the listener (`MasterLimiter`, -1 dBFS ceiling) brings the film to about -18 LUFS.
- No wind, creak, footsteps or alarm were detected in the mix (`narration.md`); these are added as original effects (Vision: original SFX, flexible).
- User decision 2026-12-08: the original stems are not available for now; the sound is built from our own effects. Plan: separate the voice from the full mix locally (Demucs), so the mix's rain and music can be replaced by our own placed layers; if the separation is not clean enough, our layers go on top of the full mix. Effects come only from CC0 sources or are synthesised, so the B2B delivery needs no licence tracking beyond a credits line.

## 8. Comfort and safety
**Changed 2026-12-13 (user decision): thumbstick walking (with the narrowed view) and snap turning (30 degrees) are
allowed artificial movements; the glides and ForcedAdvance are gone from the walking film.** `[test]` on the headset.
- No artificial movement except: the film-mode glides (6.5), the walk-mode forced advance (6.2), the fall (6.3). Each uses a narrowed view. Film mode moves every trainee artificially twice, so the glides are the first comfort question of the prototype.
- No camera roll, no field-of-view change, no screen shake attached to the head.
- The Quest boundary stays on. The calibrated play axis must fit inside it; calibration refuses a layout that does not.
- Comfort setting in the trainer menu: fall variant (A / B / C during the prototype; the shipped choices follow its result) and vertigo effect strength, including off. `[assumed]`
- Prototype test build (2026-12-09): no menu yet; the trainer cycles fall variant (A, B, C, Void) and vertigo variant (Stretch, Drop, DollyZoom, None; BlurSway removed in the audit) with a Touch controller in Idle, and holds B or Y 1.5 s to restart. Procedure: docs/PROTOTYPE_TEST.md.
- Delivery instructions tell the trainer: screen trainees for strong fear of heights, heart conditions, pregnancy, balance problems; offer film mode seated; stand within arm's reach in walk mode.

## 9. Technical frame
- Unity 6 + URP + Meta XR SDK, Quest 2 sets the budget: 72 fps (PLAN D-001).
- Triangle guard rails (scene test `RenderCost_StaysInsideAPrototypeBudget`, whole place, every direction): site under 250k, bedroom under 40k, counted separately. The bedroom is 600 m from the site and the camera far clip is 450 m, so the two never draw in the same frame. `[decided]`
- Baked lighting, one overcast light setup; lightning as a brief global flash.
- Rain: particles only near the trainee plus surface wetness in materials; no full-scene simulation.
- Traffic and pedestrians: a handful of low-poly looping movers.
- No network, no accounts, no analytics, no stored personal data.
- Text on screen is Turkish; strings in one table (cheap later English).

## 10. Open items
| Item | Who decides |
|---|---|
| Opposite building look and level plank (5) vs the "3 and 2 storeys" description | User, with the promised visual reference |
| Trainer menu gesture and comfort settings (4, 8) | User |
| Vertigo effect strength, feet representation, fall variant, bedroom viewpoint | Prototype |
| Exact wording of the lines at 63.3 s and 94.8 s | User (script) |
| Stems delivery: voice, SFX, music as separate files | User |
| Film mode start: standing still for 3 s, or a trainer button? (4) | User |
| Do the film-mode glides cause discomfort, and does film mode still produce fear of height compared with walk mode? | Prototype |
| Fall variant C redefined with no view rotation (6.3) | User (informed) |
| All numbers in sections 11-13 | Prototype; they live in one settings asset |

## 11. Runtime logic
Principle (user decision, 2026-12-06): **a film with a little interaction.** The timeline is fixed. Nothing the trainee does changes when anything happens: no early fall, no waiting, no skipping. (Changed by the user since: the voice waits, 2026-12-13; the early fall, 2026-12-16; see 11.3, 11.5, 11.6.) The trainee can only add small responses with the hands and, in walk mode, choose where to stand within what the narration has unlocked so far.

All numbers are starting values `[test]` and live in the settings asset.

### 11.1 Four layers
| Layer | States |
|---|---|
| Session | Idle, Calibrating (walk mode setup only), Running, Paused, Ending |
| Timeline | the current cue; always playing while the session is Running |
| Position (walk mode only) | Inside, Beyond (11.5) |
| Motion | None, Glide, ForcedAdvance, Fall |

### 11.2 Timeline
- Cues fire at fixed times, identical in film mode and walk mode.
- There are no holds, no jumps and no seeks. The only things that stop the clock are in 11.7.
- Audio source: the single mixed file now. When stems arrive, the same cue times drive separate voice, effect and music sources so that sounds can be placed in space; the timing does not change.
- Two cues exist inside the fall in addition to the list in section 6: `kick` (the plank snaps and throws the trainee off) and `cut` (black). Times in 13.4.

### 11.3 Hand moments
**Since 2026-12-13 this section describes `InteractionModel.FixedFilm` only.** The default is VoiceWaits: the guided
actions of docs/INTERACTION_PLAN.md (build contract), where a waiting action holds the voice at the end of its line
(`CueTimeline` gates, `GuidedActions`) and the step onto the plank happens when the step action completes.

Optional. Each has a window from its cue to the next cue. If the trainee does it inside the window, the response plays; if not, nothing happens and nothing waits.

| Cue | Trainee does | Response |
|---|---|---|
| `palm` | right hand tracked, palm facing up, 0.3 s | drops splash on the palm, with sound at the hand |
| `watch` | left wrist raised into view near the face, 0.3 s | the watch face is readable: the shift is not over |
| `harness` | grabs the harness (hand or controller) | it comes into the hand and can be turned and looked at; it slips away at `must_cross` |

A hand that is not tracked simply produces no response. The watch is on the wrist and the harness is on the pallets the whole time, so a trainee who does nothing still sees both.

### 11.4 Film mode (default)
- The trainee stands or sits in one place. The scene carries them: a Glide to s = 0.5 starts 1.5 s after `step_on`, a Glide to s = 1.5 starts 1.0 s after `one_more` (s is defined in 11.5; motion in 12.4).
- There is no Position layer. If the head moves more than 0.5 m horizontally from where it was at start, the view dims with "Yerinde kal" until the trainee returns. The timeline keeps going.

### 11.5 Walk mode (optional, chosen by the trainer)
**Changed 2026-12-13 (user decision): walk mode is the only mode; limits are shown as transparent walls, not the dim;
a trainee who does not walk is not carried, the voice waits with a hint; after `one_more` the backward limit is
s >= 0.6.** **2026-12-22 (user decision): the voice no longer waits at `one_more`; a trainee who does not take the
second step stays where they are and falls from there.** Exact rules: docs/INTERACTION_PLAN.md, slice 2 part B.
The trainee really walks, but only as far as the film has reached.

Position is computed from the head's horizontal position in the play frame (12.1): `s` = distance along the play axis from the slab edge (the start spot is at s = -0.6 m), `d` = sideways distance from the plank's rest line. Head height is ignored. Both include the rig's advance offset (12.3). `d` is measured from the rest line, not from the plank object: the sway, the slip and the lurch move the object and must not move the test.

Unlocked range:

| From cue | Forward limit | Sideways limit |
|---|---|---|
| start | s <= 0.1 (the slab) | \|d\| <= 0.75 m |
| `step_on` | s <= 2.0 | \|d\| <= 0.45 m once s > 0.15 |
| `one_more` | s <= 3.5 | same |

Backward limit throughout: s >= -1.5 m (0.6 once `one_more` is done, slice 2 B2).

User feedback 2026-12-23 (Quest 2): forward 2.0 and 3.5 (were 1.0 and 2.0), the plank's sides 0.45 m (were 0.35 m);
walls only over the plank (the forward wall and the plank's sides, none on the slab), shown within 0.10 m of the head
(was 0.25 m). Details in INTERACTION_PLAN slice 2 B2, B3.

- **Beyond** = the head is 0.10 m past a forward or backward limit for 0.3 s, or past a sideways limit for 0.5 s (people lean out to look down, so sideways is slower to react). The view then dims to near black over 0.5 s and an arrow points back to where the trainee should stand. It clears over 0.5 s once they are back inside. (Since 2026-12-13 the walls of slice 2 B3 replace the dim.) Beyond a limit nothing else happens and the timeline continues, with one exception since 2026-12-16: the head really off the plank's side over the gap, past 0.55 m (0.45 m until 2026-12-23) for 0.6 s before `kick`, is the early fall (11.6). Forward and backward limits never cause a fall.
- **A trainee who does not walk is carried**, as in film mode but later, to give them the chance to step first: at `step_on` + 8 s, if s < 0.3, ForcedAdvance to s = 0.5. At `one_more` + 2 s, if s < 1.0, ForcedAdvance to s = 1.3, to arrive before `sway`. Guarantee: at `sway`, if s < 1.0, ForcedAdvance to s = 1.3, to arrive before `jolt`; an advance already running takes this target and deadline instead of a second motion starting. No advance starts after `jolt`.
- Walking back to the slab is allowed; the next advance or the guarantee brings the trainee out again.
- Time check, worst case (trainee on the start spot, s = -0.6): `step_on` advance 1.1 m from 58.8 s, no deadline pressure. `one_more` advance 1.9 m from 99.6 s, 4.3 s until `sway`: 0.44 m/s. `sway` guarantee 1.9 m in 2.7 s: 0.7 m/s. All inside the speed limit of 12.4. If cue times change, redo this check.

### 11.6 The fall
The scripted fall: the timeline. `jolt` → `kick` → `cut` → `black` → `wake` → ... → `end`, at the times in 13.4, in both modes, for every trainee who is still on the plank at `kick`.

**Early fall (user decision 2026-12-16, VISION "Early fall"; built 2026-12-16 as INTERACTION_PLAN slice 3, W4).** The one thing the trainee can do to bring the fall:
- When: only in `VoiceWaits` (walk mode), only before `kick`, only while the film runs (not Idle, not paused, not falling, not the bedroom). `FixedFilm` has no early fall.
- Trigger: the head over the gap (0.05 < s < the gap's length, 6 m) further than 0.55 m from the plank's rest line, without a break, for 0.6 s `[test]` (0.45 m until the user feedback of 2026-12-23). The side walls at 0.45 m (0.35 m until 2026-12-23), shown from 0.35 m off the rest line, are the warning before it. Leaning out to look down from a centred stance stays under it; forward and backward limits never count. The stick cannot cause it: it never takes the head past its own sideways reach (0.45 m on the plank), and where it reaches further, the slab's corner over the gap (s up to 0.15, 0.75 m), the threshold is that reach plus the same 0.10 m, 0.85 m, for s up to 0.25 `[test]`. A head that enters the zone while the stick is moving it counts nothing until it has left the zone again (the stick can slide along the slab's 0.75 m once the head is a hair past s = 0.15).
- What plays: instant black with the fall rush (as variant B), all of the site's sound stopped, the inner voices not heard, the legs, torso and arms hidden, a harness in the hand dropped, the hint gone; the open guided actions close without completing (state `Cancelled`, neither done nor assisted). The clock stands still in the black: nothing scheduled from the site fires later (truck, gull, gusts, grit, creaks).
- Then: 2 s of black `[test]`, then the narrator's line ("Daha ben söylemeden düştün" or similar; an empty slot until the same narrator records it, no TTS; empty: no line, no wait), then the timeline jumps to `black` (every cue in between skipped, `cut` too) with the narration on that cue's sample (the voice track kept silent until the spoken span there ends, 109.64 s, so the tail of the last line before the cut is not heard), and goes on exactly as after the normal fall: `wake`, "Hayatım, uyan", the bedroom placement (12.7), `end`, Idle.
- This is the timeline's only jump; 11.2's "no jumps" predates it.

Walk mode exception for display only: if at `kick` the view is dimmed (Beyond) or the head is at s < 0.3, that run uses fall variant B (instant black), because the drop cannot be shown from there.

### 11.7 Session events
| Event | Result |
|---|---|
| Headset removed, Motion is None | Paused: timeline and audio stop. Back on within 60 s: 1 s fade in and resume. Later: Idle. |
| Headset removed during Glide or ForcedAdvance | The motion snaps to its end while nobody is looking, then Paused. |
| Headset removed after `kick` | Go to black at once; pause at `black`. On resume the run continues into `wake`. |
| App loses focus (system menu, boundary warning) | Same as headset removed. |
| Head tracking lost | Fade to black with "Takip kayboldu", Paused. Resume when tracking returns. The scene is never re-placed to compensate. |
| System recenter | Walk mode: must not move the scene; the play frame comes from the stored calibration. Film mode: ignored during a run. |
| Tracking origin changed (floor set again, recenter; OVRManager.TrackingOriginChangePending, OVRDisplay.RecenteredPose) | Added 2026-12-20 after a headset run where the floor was set again mid-run and the eye went into the slab. In a run: black and paused (PauseReason.TrackingOrigin) until the head is steady (at least 24 frames, 12 steady in a row, at most 360; counted only once every other pause has cleared), then the head is put back where it was in the world on the floor plane and in yaw (its pose from a few frames before the event; after a pause for the headset, the system menu or tracking, its pose from before that pause, for 72 frames after it clears: the floor set from the menu moves the head while the menu is open and the event comes 0.10-0.19 s after focus is back, headset run 2026-12-20), its height is measured again and the lift set again: film mode as at the start (12.5); walk mode none while the height is a standing one (seated height .. 2.2 m), else the eye keeps its old height until the next change brings the floor back. The stay-in-place spot moves with it; the run goes on where it was. Bedroom: the head keeps its world height too. After `kick`: black as for the headset, the bedroom places afresh. Idle: only the stillness and height measurements start again. Each re-measurement logs one `[FilmDirector] recalibrate` line (cause, pose source, tracked head before and after, height, lift, horizontal move). `[decided]` |
| Trainer presses restart | 0.5 s fade to black, Idle, all rig offsets reset (12.3). Allowed at any time, including mid-fall. |

### 11.8 Priority
1. Session beats everything: in Paused or Idle no other layer advances.
2. The timeline is never changed by the Position layer or by the hands.
3. One motion at a time. A running motion is not interrupted, except: Fall starts at `kick` whatever is running (the running motion stops where it is, no snap); a running ForcedAdvance may take a new target and deadline (11.5); headset removal and restart end a motion as 11.7 says.
4. Dimming is a view effect only. It never pauses, moves or triggers anything.

### 11.9 Case table
| Case | Result |
|---|---|
| Film mode, trainee does nothing at all | The complete film plays; they are carried onto the plank and fall at `kick`. |
| Film mode, trainee walks away from their spot | View dims with "Yerinde kal"; the timeline continues. |
| Walk mode, steps on the plank before `step_on` | Beyond: the view dims until they step back or the cue unlocks the plank. |
| Walk mode, hurries past the unlocked limit | The wall there shows (slice 2 B3). No fall: forward and backward limits never cause one. |
| Walk mode, leans far out or steps toward the side | The plank's side wall (at 0.45 m) shows from 0.35 m off the rest line; nothing else while the head stays within 0.55 m of the rest line or comes back within 0.6 s (2026-12-23; were 0.35, 0.10 and 0.45 m). On the slab no wall shows. |
| Walk mode (VoiceWaits), really steps off the side over the gap before `kick` | Past 0.55 m for 0.6 s: early fall (11.6): instant black with the rush, 2 s, the narrator's line when recorded, then `black`, `wake`, the bedroom, `end`. Tune 0.55 m and 0.6 s on the headset. |
| Walk mode, never leaves the slab | Carried at `step_on` + 8 s, again after `one_more`, guaranteed at `sway`. Falls at `kick`. |
| Walk mode, goes back to the slab | Allowed. Carried out again by the next rule. |
| Walk mode, crouches or kneels | Nothing changes. |
| Hands out of view at a hand moment | No response; nothing waits. |
| Still holding the harness at `must_cross` | It slips from the hand and drops. |
| Headset removed mid-run | Paused; resumes within 60 s, otherwise Idle. |

## 12. Space and tracking
The rule behind this section: in walk mode the trainee is a real person on a real floor who cannot see it. Any movement of the view that their body did not make is either one of the few listed here or a bug.

### 12.1 Frames
| Frame | What it is |
|---|---|
| Room | The headset's own tracking space, floor at height 0. |
| Play frame | Fixed in the room by calibration: origin on the floor at the start spot, forward along the walking direction, up vertical. Stored so it survives restarts (how to persist it on Quest: check the documentation). |
| World | The scene. Static: it is baked and never moves, rotates or scales (one exception: the group in 12.6). |
| Rig placement | The single transform that puts the play frame into the world. One component owns it. Nothing else may move the rig or the camera. |

Base placement: play-frame origin sits on the slab at the start spot, 0.6 m before the edge, forward pointing along the plank.

### 12.2 Invariants
**Changed 2026-12-13 (user decision): the right thumbstick turns the rig about the head (snap 30 degrees); new
offsets `walk` and `turn` in 12.3.** The "no yaw by the application" rule below no longer holds for the stick turn.
- No rotation of the view by the application, ever: no yaw, pitch or roll, in any mode or fall variant. Things in the world may rotate (the plank); the rig may not.
- No change of field of view, no scaling of the rig.
- Walk mode: the virtual slab top is at the real floor height. No vertical offset exists in walk mode before `kick`.
- A re-placement (teleport) of the rig is allowed only while the view is fully black.
- Head tracking always applies one to one on top of the rig placement.

### 12.3 The only permitted offsets
| Offset | Direction | Used by | Reset |
|---|---|---|---|
| `advance` | forward along the play axis, only ever increasing | ForcedAdvance, Glide | Idle |
| `drop` | straight down | Fall | at `black`, while black |
| `slip` | sideways with the drop, up to 0.5 m, to the side away from the kicked plank | Fall variants A and Void `[test]` | at `black`, while black |
| `lift` | straight up, constant for the run | film mode, seated trainee (12.5) | Idle |
| bedroom placement | re-placement while black | `wake` (12.7) | Idle |

At Idle the rig returns to the base placement with all offsets zero, while the view is black.

The `slip` is not a user decision yet `[test]`. It was added on 2026-12-11 after the first headset run ("the view falls through the plank"): the plank only snaps 12 cm at the kick (13.4), so a straight drop takes the eyes through it. Since 2026-12-13 the slip goes away from the plank's centre line after the snap, as seen from the head (towards it, a centred head passed 9 cm from the plank's edge). It eases in and stops over the first 0.5 s, which 12.4 warns against for glides; whether that is felt in a 0.9 s fall needs the headset. The alternative is a straight drop with a larger plank snap, which changes the 2026-12-07 kick decision. Open question for the user.

### 12.4 ForcedAdvance and Glide
- Both move the rig forward at constant speed with no ease-in or ease-out longer than 0.2 s (slow accelerations are what upset the stomach).
- ForcedAdvance: 0.4 m/s; distance = target s minus current s, capped at 2.0 m. When it has a deadline (11.5) that 0.4 m/s cannot meet, it goes as fast as needed up to 0.8 m/s; if even that is not enough it arrives late and the later rules of 11.5 and 11.6 apply.
- Glide: 0.4 m/s; first glide to s = 0.5, second to s = 1.5.
- During either, the view is narrowed to about 60 % and a wet sliding sound plays at the feet. The fiction is that the trainee's feet slide on the plank; visually the whole scene passes, the plank included.
- Walk mode consequence: after an advance the virtual plank no longer lies on the floor tape. That is acceptable; the trainee cannot see the tape. The real distance still to walk only gets shorter.

### 12.5 Eye height
- During the 3 s before the start (section 4), record the median head height H.
- Walk mode: H is not used to move anything (12.2). It is kept for the bedroom.
- Film mode: if H < 1.35 m the trainee is seated; `lift` = 1.65 m minus H, so they see the scene from standing height. If H >= 1.35 m, `lift` = 0.
- The feet stand-in is drawn under the head on the virtual surface in both modes.

### 12.6 Vertigo effect
- What moves: one group containing everything below the slab plane (street, vehicles, pedestrians, ground, and the parts of both buildings below slab level). It is scaled in the vertical direction only, about the slab plane. Scaling the whole group, not just the street, keeps walls and columns attached with no gaps. Seen from above, the vertical stretch of cars and people lies along the line of sight and is close to invisible.
- When: the trainee is on the plank and looks down more than 45 degrees below the horizon.
- How much: scale 1.0 → 1.6 (9 m reads as about 14 m) over 2.5 s; back to 1.0 over 4 s once the gaze lifts above 30 degrees. Strength setting scales the 1.6; 1.0 turns the effect off.
- Back to 1.0 at `kick` and held there until the run ends (user feedback 2026-12-08: a frozen stretch bent the buildings while the view dropped).
- This group is the one part of the world that is not static; plan its lighting accordingly.

### 12.7 Bedroom placement
- The trainee may be anywhere in the room and facing any way when the fall ends, so the bedroom is placed relative to them, not at a fixed spot.
- While black, shortly before the fade-in, sample the head position and yaw. Place the rig so that the head is at the sitting-up spot on the bed, the headboard is behind the head's yaw, and the mattress top is 0.75 m below the current head height. A standing trainee then sees their legs disappear under the blanket; a seated trainee gets the same picture at a lower real height.
- The partner's voice comes from her mouth (`Bed/PartnerMouth`, about 0.7 m to the trainee's left at head height) once the listener is in the bedroom; the first faint line in the black still follows the head, 1 m to its left (user decision 2026-12-23).
- `lift` is set to zero in the same black frame.

### 12.8 What stays out
- The plank's sway, flex and slip move the plank object only. The rig, the horizon and the feet stand-in's position under the head are untouched.
- No head-attached shake. Lightning is light only.
- Rain particles are attached to the world near the trainee, not to the head.

## 13. Fear direction for the plank
Pillar 1. All numbers are starting values `[test]` in the settings asset.

### 13.1 Where the fear comes from
1. **Depth that moves.** A static drop reads as a picture. Things moving far below (vehicles, a person, spray, falling grit) make the distance real.
2. **Footing you cannot trust.** Sound first (creak, squeak, wet wood), then small plank movements. The plank moves; the view never does.
3. **Exposure.** No rail, wind that gets louder past the edge, rain hitting the wood.
4. **Waiting.** The long quiet stretch on the plank while the narrator lists who did not stop you is the scariest part if little happens in it. Events are spaced, not stacked.

Restraint rule: one new thing at a time, each followed by at least 4 s with nothing new. If testers laugh or say "it's like a ride", there is too much going on.

### 13.2 Before the plank: hold the depth back
- From the start spot the slab edge hides the street directly below. The trainee sees the far side of the street and hears traffic from below, slightly muffled.
- `factory`: a horn sounds below, the first hint that the street is far down.
- `alone`: nothing moves at slab level; all life is below and far away.
- `plank`: double lightning flash (two flashes inside 0.3 s) lights the plank and, for that instant, the street under it. Thunder follows 1.8 s later.

### 13.3 On the plank
| Cue | Event | Numbers |
|---|---|---|
| `step_on`, at the moment the head crosses the edge | The void opens: traffic sound loses its muffling over 1 s, wind rises, rain is heard on the wood at the feet. Creak. Plank dips under the trainee. | wind +4 dB; dip up to 1.5 cm, greatest at mid-span |
| 2 s later | Grit rolls off the slab edge beside the plank and is heard hitting the street. The delay tells the body how high it is. | hit sound 1.4 s after it drops |
| `nobody`, about 3 s in | A truck passes below with tyre spray. | the largest moving thing in the scene |
| about 7 s in | Gust from behind-left: tarp snaps, rain streaks tilt, plank drifts sideways and returns. | 1 cm over 0.6 s |
| about 12 s in | A pedestrian with an umbrella crosses below, directly under the plank. | |
| rest of `nobody` | Nothing new. Small creaks only when the trainee shifts weight. | |
| `slippery` | Foot slip: the plank jumps sideways with a squeak and settles. Short controller pulse if held. | 3 cm in 0.12 s, settle in 0.4 s |
| `voices` | The world goes quiet and close: ambience ducks, the music bed rises, no new events below. Voice A comes from behind (the safe slab), voice B from close in front. | ambience -6 dB over 1.5 s |
| `one_more` | Louder creak, deeper dip under the step. | dip up to 3 cm |
| `sway` → `jolt` | The plank sways side to side and rocks, growing. A continuous wood groan. Nothing new below: attention stays on the feet. | sideways 1 → 5 cm, rate 0.8 → 1.3 per second, rock ±1 → ±4 degrees |
| `jolt` | The lurch: the plank jerks sideways and drops a little under the trainee, then holds, groaning. | 8 cm sideways, 4 cm down, in 0.1 s |

Vehicles pass below every 6-10 s throughout, at varying speed; the truck and the pedestrian are the only scripted ones.

The scripted truck keeps the traffic rules (2026-12-13: it drove through other vehicles), so it is under the plank within a few seconds of its cue, not on the second (measured up to 4 s late, so now and then it passes as the pedestrian sets off; in one sweep about 10 s late in 4 of 126 passes, when it stopped for the pedestrian). Main-road trucks drive west only. The pedestrian crosses within 4 m of the plank's line. `[assumed: technical fix 2026-12-13, user to confirm the looser truck timing]`

### 13.4 The fall
Times in the mix, measured from its loudness curve (0.2 s steps), to be confirmed by ear: the `jolt` line starts at 106.6 s; the loudest instant of the whole recording is at about 109.2 s; from 109.6 s the mix falls to near silence; a faint sound sits at 112.4-112.8 s; "Hayatım, uyan" starts at 113.6 s.

| Cue | Mix time | Relative | What happens |
|---|---|---|---|
| `jolt` | 106.6 s | 0 | The lurch (13.3). The trainee is still standing. |
| `kick` | 108.4 s | +1.8 s | The plank snaps sideways (12 cm, 6 degrees of rock, in 0.1 s) and holds; it never falls (user decision 2026-12-07). The drop starts in the same frame. |
| `cut` | 109.3 s | +2.7 s | Hard cut to black on the loudest instant. No fade. |
| `black` | 109.3-114.0 s | | Black. The mix's own decay and silence. Nothing is added. |
| `wake` | 113.6 s | | The voice is heard in the dark first. Fade-in starts at 114.0 s, after "uyan", and takes 1.2 s. |

If the recording is re-timed, `kick` and `cut` keep these offsets from `jolt`.

Variant A (default):
- Drop distance = ½ × 9.8 × t². No ease-in: a soft start feels like a lift, not a fall. At `cut` (t = 0.9 s) the view has dropped about 4 m and is moving at about 9 m/s.
- Limit: at `cut` the eye must still be at least 3 m above the street. With the plank at 9 m that allows up to about 1.2 s. If the height or the cut time is tuned, re-check this; the street must never arrive.
- During the drop: a rising wind rush, rain streaks appear to move upward, the view narrows to about 60 %. The plank is seen above, still in place, if the trainee looks up.
- The vertigo scale goes back to 1.0 at `kick` and stays there (changed 2026-12-08; it used to stay frozen at its value).

Variant B: at `kick` the plank snaps and the view is black 80 ms later. Same sound.

Variant C: from `kick` the plank tips sideways (object only, 25 degrees over 1.5 s), the view sinks 0.6 m over 2 s and fades to black over the last 1 s. No rotation of the view.

### 13.5 Wake-up
- After the hard cut, the dark and the silence are the release; do not fill them.
- The bedroom is the opposite of the plank in every sense channel: warm, dry, close walls, soft sound, nothing moving.
- Fade-in is slow enough to read as eyes opening (1.2 s), and the first thing in view is the ceiling line and the blanket, not the partner: she sits about 80 degrees to the trainee's left and is found by turning to her voice.

## 14. Scene additions by narration line (user decisions, 2026-12-08)
Worked through the narration line by line with the user. Items here are `[decided]` unless tagged; they add to
section 6 and 13, they do not replace them. Restraint rule (13.1) still applies: new things are spaced out.

| Cue | Line | Addition |
|---|---|---|
| `intro` | (no speech) | Fade-in reads as eyes opening, the same 1.2 s curve as the bedroom fade-in (the dream starts and ends with waking). A distant lightning flash inside the fog, thunder 1-2 s later. The plank is not what the trainee sees first: how it is held back is still open (see below). |
| `weather` | Bugün hava rüzgarlı... | Puddles on the slab with rain ripples. Column rebar starters sticking up, some with plastic caps, some without. A torn piece of plastic sheet caught on a rebar, flapping in the wind. |
| `palm` | Sağ elini açıyorsun... | As in section 11: drops splash on the open palm, the palm gets a wet sheen, a short controller pulse if one is held. |
| `factory` | Kafanı kaldırıyorsun... | Unchanged: the lit factory in the OSB. No company sign. |
| `watch` | Saatine bakıyorsun... | The wristwatch shows 07:47. In the bedroom the bedside clock also shows 07:47: the alarm was set for 07:00 and the trainee overslept 47 minutes ("Alarm çalmamış, geç kaldın"). The two clocks tie the dream to waking. Time of day in the dream: overcast morning (was "late afternoon" in section 5; the light does not change). |
| `alone` | Bir inşaattasın... | Left-behind work: a helmet on the slab, a stopped concrete mixer, a wheelbarrow, scattered tools. |
| `dirty` | ...rüzgar ensenden vuruyor | A tarp or safety net behind the trainee flaps and snaps with the gust (idea from the first round). |
| `dirty` | ...tüylerin ürperiyor | The gust is heard very close behind the head (binaural), as if at the nape. |
| `must_cross` | Karşıya geçmen gerekiyor... | Red-and-white hazard tape at the slab edge where the plank starts, torn, its loose end flapping: a barrier was there and is gone. The trainee passes over it at `step_on`. An Istanbul seagull standing on the slab edge takes off and flies across the gap toward the OSB (not down: the building is only 3 storeys). |
| `plank` | ...tek şey bir kalas | No change to the plank itself. |
| `nobody` | Ya, işte böyle | With the sigh, rain and wind dip for 1-2 s and come back, a breath before the slip. |
| `slippery` | Kalas ıslak ve kaygan... | The boot does not slide; the moment is carried by a rubber-on-wet-wood squeak. The plank's existing sideways jump (13.3) is kept. |
| `step_on`..`cut` | Ayağını kaldırıyorsun... | A very low heartbeat starts at `step_on` and speeds up with the sway; it stops one beat before `kick`, so the fall comes out of a beat of silence. In the bedroom a slow, calm heartbeat comes back. Kept under the music bed. `[test]` (may read as a cliché) |
| `must_cross`..`nobody` | ...koruyucu donanımlarına bile bakmadı | The dropped harness stays visible on the slab behind. |
| `voices` | Çıkma! | The world closes in: fog thickens around the plank until the city and the OSB fade out and only the plank, the gap and the street below remain (the visual side of the ambience duck). Spatial voices as in 13.3: A from behind. |
| `voices` | Bir şey olmaz | Voice B is dry (no reverb), very close to the ear, almost a whisper. Needs the voice stem. |
| `one_more` | Bir adım daha atıyorsun | The fog from `voices` opens again with the step: the full height and the city come back. |
| `sway` | Bacakların titremeye başlıyor... | The trainee's own trouser legs and boots tremble (the legs stand-in only; the view never moves). A thin continuous controller rumble if a controller is held. |
| `wake` | Hayatım, uyan... | Rain on the bedroom window (the same rain, now harmless), the bedside clock at 07:47, work clothes and a helmet on a chair. The partner sits up beside the trainee and stays (user decision 2026-12-23; she used to be heard only, then leave in her slippers): her voice from her mouth, her slippers on the floor by her side, the hallway light warm through the door ajar from the first frame. No slippers walking away and no door sound. |
| `nightmare` | Oh, kabusmuş | Warm morning light through a gap in the curtains, the opposite of the dream's cold grey. |
| `check_body` | Vücudunu yokluyorsun... | A hand touching the chest gets a slow, calm heartbeat pulse on the controller (the answer to the racing heartbeat on the plank). |

Dropped by the user: holding the plank back at `intro`; company sign on the factory; harness extras (inspection tag, dangling lanyard, empty lifeline posts); oily hands; breath vapour; blocked stairs; plank footprints, knots, nails and brick shim; ship horn; falling helmet; work lamp; street vendor; pedestrian looking up; factory siren; ticking watch; boot slip; lightning at "sistem yok"; the far building creeping closer; reverb on voice A; dust at the plank end; phone notification; new harness on the chair; construction site seen from the bedroom window.

Depends on audio stems (voice, effects, music): the rain dip at `nobody`, the voice placement, the dry voice B. Only the full mix exists now.
