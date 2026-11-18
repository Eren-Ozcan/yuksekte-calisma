# Working at Height (Yüksekte Çalışma): Vision
Last updated: 2026-12-16 · Status: approved by the user (2026-12-09); interaction items changed by user decision 2026-12-13; early fall allowed by user decision 2026-12-16

## One sentence
A short Meta Quest experience for company safety training: the trainee lives a worker's nightmare of crossing a wet plank at height with no permit, no anchor system and nobody stopping them, falls, and wakes up knowing it could have been real.

## Pillars (priority order; the higher one wins a conflict)
1. **Real fear of height.** The trainee's legs should tense on the plank; they should feel "I was really there". Height, wind, rain and the swaying plank come before everything else. `[firm]`
2. **The voice that says "nothing will happen".** The trainee recognises the familiar shortcut thinking ("no need for the system, two minutes and you're across") and feels it win against the voice that says "don't step up". `[firm]`
3. **Relief and the lesson.** Waking up safe in bed is a relief, and the trainee leaves knowing what was missing: work permit, PPE check, anchor/fall-arrest system, not working alone, not rushing. `[flexible]`

## The finished game (1.0)
- One scenario, about 2-3 minutes, following the final narration recording (timing may be stretched or tightened to fit the action; the waits below can add up to about a minute for a trainee who does nothing). `[firm]`
- Runs standalone on Meta Quest 2, 3 and 3S. `[firm]`
- Scene beats: rainy, windy construction site, factory visible far away; dirty harness picked up; the plank crossing with the two inner voices; the sway and fall; black-out; waking in a bedroom ("Hayatım, uyan"). `[firm]`
- A film the trainee acts out. The narration leads: what the voice says the trainee does (opens the hand, looks up, checks the watch, takes the harness and puts it back, steps onto the plank, takes one more step, feels their body), each inside tight limits. The voice waits at the end of a line for that action, a few seconds at most; then the film does it itself and goes on, so nothing can get stuck. The trainee cannot run ahead. From "Bir adım daha atıyorsun" on nothing waits: the fall comes the same way for everyone still on the plank. `[firm]`
- Early fall: a trainee who steps off the plank or the slab edge before the scripted fall falls at once ("you fell before I could even say it"), then wakes up as usual. Design open in docs/BACKLOG.md. `[test]`
- Two modes: film mode (default; standing or seated in place, the scene carries the trainee forward with the narration) and walk mode (optional, the trainer's choice; the trainee physically walks the plank, but only as far as the narration has reached). `[firm]`
- Guided actions with bare hands and the body (hand tracking; controllers also work). Doing one gets a response at once. Not doing one never fails the trainee: after the wait the film completes it. No score, no retry, nothing to win. `[firm]`
- The fall is a short real fall that cuts to black before impact. `[test]`
- The experience ends on "İyisin". No debrief inside VR: the trainer does it. `[flexible]`
- Trainer side: calibrate the room, start, restart. No session report, no trainee names, no stored data. `[flexible]`
- No physical plank. The room floor may be marked as an imaginary plank and the virtual plank is aligned to it; it also works unmarked. `[flexible]`
- Turkish only. An English version may come later but is not part of the current scope. `[firm]`
- Original sound effects (rain, wind, plank, fall, room ambience) placed on the narration timeline. `[flexible]`

## Never
- No way to "win" the crossing: the fall always happens, because the message is that the unsafe crossing itself is the failure.
- No store-game features (levels, currency, ads). This is a training tool.

## Open questions
- Comfort: does the short real fall hold up on Quest 2 without making trainees sick, against instant black and slow tilt? (decided by: prototype)
- Does film mode create real fear of height without discomfort from being carried, and how much stronger is walk mode? (decided by: prototype)
- How strong can the "ground drops away" effect be? (decided by: prototype)
- Opposite building: level plank versus the "3 storeys to 2 storeys" description. (decided by: user, with the visual reference)
- Do the waits weaken the pull of the voice (pillar 2), and how long may a wait be before the tension drops? (decided by: prototype)

## Change log
- 2026-12-06: First draft from the user's answers and the narration recording.
- 2026-12-06: Removed "no gore, fall cuts to black before impact" from Never: the user did not say it.
- 2026-12-06: Language decided by the user: Turkish only for now; English possibly later, out of current scope.
- 2026-12-06: User decisions added to "The finished game": two movement modes, hand tracking, narration waits then the world moves, short real fall, no VR debrief, trainer start/restart only, optional floor mark. Open questions replaced with the remaining ones. Details in docs/DESIGN.md.
- 2026-12-06: User decision "like a film with little interaction, no running ahead": fixed timeline; film mode becomes the default and walk mode optional; hand moments stay but are not required; "the narration waits" removed.
- 2026-12-09: Approved by the user as part of the audit decisions (docs/AUDIT_2026-12-09.md, item 18). No content change.
- 2026-12-13: User decisions: the experience is to be interactive ("whatever the recording says, have the trainee do it, inside tight limits"), and the voice waits for the action (model B of docs/INTERACTION_PLAN.md). The "film with a little interaction" and "three hand moments, none required" items were rewritten; "cannot make the film wait" was removed. The Never list is unchanged: no way to win, the fall always happens.
- 2026-12-16: User decision ("change the cannot-fall-early rule"): "cannot cause an early fall" removed; stepping off the plank or the slab edge early now makes the trainee fall at once. New item "Early fall" `[test]`; design in docs/BACKLOG.md. The Never list is unchanged.
