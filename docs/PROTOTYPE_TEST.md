# Prototype test: 3-5 people on Quest 2
Status: ready to run (2026-12-09). Milestone: Prototype (PLAN). Answers the VISION open questions on comfort, film-mode fear and the vertigo effect.

## What we want to learn
1. Does film mode create real fear of height (pillar 1)?
2. Which fall variant holds up without sickness: A (short real fall), B (instant black), C (slow sink and fade), Void?
3. Which vertigo effect reads as "the ground drops away" without discomfort: Stretch, Drop, DollyZoom or None?
4. Does it run at 72 fps on Quest 2 for the whole film?

Stop criterion (PLAN): if testers do not report height fear, or more than 1 in 5 feels sick after the fall variants, rethink the interaction before more art.

## Before the session
- Build: the latest APK from `Tools/pipeline.sh ship`. Install with `adb install -r` and check the build date in `Logs/`.
- Headset: Quest 2, charged, lenses clean, guardian set as a **stationary** or room-scale boundary. The app uses the Stage origin, so do not recenter mid-run.
- Space: 2 x 3 m clear; a chair for seated runs.
- Screening (DESIGN 8): ask about strong fear of heights, heart conditions, pregnancy, balance problems and motion sickness. Anyone who says yes runs seated with fall variant B, or does not run.
- Performance: connect OVR Metrics Tool (or `adb shell dumpsys`) and record fps on the first run.
- Casting: cast to a phone or laptop so the trainer sees what the trainee sees.

## Trainer controls (one Touch controller, held by the trainer)
| Button | When | What it does |
|---|---|---|
| A or X | Idle | Next fall variant: A, B, C, Void |
| Thumbstick click | Idle | Next vertigo variant: Stretch, Drop, DollyZoom, None |
| Index trigger | Idle | Start the run now (otherwise it starts after 3 s of standing still) |
| B or Y, held 1.5 s | Any time | Restart: black, back to Idle |

The current pair shows on the Idle text for 4 s after each change. Put the controller down and keep it still before the run starts: a moving controller takes over from the trainee's hand tracking.

## Run order per tester
Each tester does 3 runs of about 2 min 10 s, with at least 3 minutes between runs and the headset off. Rotate the order between testers so no variant is always first.

| Tester | Run 1 | Run 2 | Run 3 |
|---|---|---|---|
| 1 | A + Stretch | B + Drop | C + None |
| 2 | B + DollyZoom | Void + Stretch | A + None |
| 3 | C + Drop | A + DollyZoom | Void + None |
| 4 | Void + Drop | C + Stretch | B + None |
| 5 | A + Drop | Void + DollyZoom | C + Stretch |

Every fall variant runs 3-4 times and every vertigo variant 3-4 times; no tester sees the same fall twice. If a tester stops early, give the next tester their missing combinations first.

The pair is kept only while the app runs: after quitting the app it starts again with the defaults (A + Stretch). Check the Idle notice before each run.

Stop the session at once if the tester asks, looks pale or unsteady, or grips the air: hold B/Y to restart, help the headset off, seat them.

## Questions after each run (headset off, write the answers down)
1. On a scale of 0 to 10, how afraid of the height were you on the plank?
2. On a scale of 0 to 10, how sick or dizzy do you feel right now? (Over 3: no further runs for this tester.)
3. The moment of the fall: what did you feel? Was anything unpleasant in the body?
4. Did the ground seem to move or drop away? Was it believable or strange?
5. Did you understand the two inner voices? Which one won?
6. Anything that broke the feeling of being there (a sound, an object, the text)?

After the last run: "Which run felt most real? Which was most uncomfortable? What was missing on the site that should have stopped you?"

## Record per run
| Field | Value |
|---|---|
| Tester, run, date | |
| Fall + vertigo variant | |
| Seated or standing | |
| Fear 0-10, sickness 0-10 | |
| fps min / average (first run) | |
| Notes and quotes | |

## After the session
- Put the results into a new section here and into PLAN (D-xxx: fall variant and vertigo variant decision).
- If the stop criterion is met, stop and talk to the user before any more art.
