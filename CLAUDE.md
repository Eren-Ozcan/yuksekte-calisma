# Working at Height (Yüksekte Çalışma)

VR safety-training experience for Meta Quest. Status: Prototype milestone, built in the editor and desktop preview; waiting for the Quest 2 test (docs/PROTOTYPE_TEST.md).

## Game identity
- Platform: Meta Quest 2, 3, 3S (standalone, Android). Quest only.
- Audience: B2B company safety training (adult workers, trainer-led). No children.
- Genre: short linear training experience (~2-3 min), single scenario. A film the trainee acts out: the narration leads, the trainee does what the voice says inside tight limits, the voice waits a few seconds for each action and then the film does it itself (user decision 2026-12-13, docs/INTERACTION_PLAN.md); film mode (carried in place) by default, walk mode optional; hand tracking.
- Engine: Unity 6 + URP + Meta XR SDK (see docs/PLAN.md D-001). Perf budget: Quest 2, 72 fps.
- Monetization: B2B delivery; no ads, no IAP.
- Language: Turkish only for now (final narration recording, re-timing allowed). English possibly later; not in current scope.
- Approval: VISION and PLAN approved by the user on 2026-12-09.

## Vision (summary; full text in docs/VISION.md)
Pillars, in priority order: 1) Real fear of height 2) The voice that says "nothing will happen" 3) Relief and the lesson.
Never: a way to win the crossing; store-game features.
Read docs/VISION.md before designing a new feature or a pillar-related change.
Stop and ask the user when a task conflicts with a firm item or the Never list.
Never edit VISION.md without the user's approval; update this summary in the same step.

## Docs
- docs/PLAN.md: milestones and decision log (read at planning time and milestone end).
- docs/INTERACTION_PLAN.md: the guided actions by narration line, how the voice waits, and the build contract (decided 2026-12-13; slices 1-3 built by 2026-12-16: waits, hints, walking, harness, early fall).
- docs/DESIGN.md: interaction and scene design (movement modes, timeline cues, fall, calibration); tags mark decided / assumed / test.
- docs/BUILD_BRIEF.md: scope and constraints for the Prototype milestone build.
- docs/scene.md: the user's scene description (layout, surroundings, vertigo effect).
- docs/narration.md: narration transcript with timestamps and scene beats.
- docs/BACKLOG.md: parked fixes and design ideas the user set aside, with open decisions.
- docs/PROGRESS.md: build progress, batch commands and editor test commands (EditMode and PlayMode, no headset needed).
