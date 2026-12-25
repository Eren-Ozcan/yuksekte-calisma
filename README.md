# Working at Height (Yüksekte Çalışma)

A two to three minute VR safety training for Meta Quest. The trainee stands on a building site nine metres above the street,
hears that nothing will happen, and steps onto a plank without a harness.

![Looking down at the plank and the street below, with the trainee's own arms](docs/readme/plank.webp)

| | |
|---|---|
| ![A hint asks the trainee to pick up and check the safety harness](docs/readme/hint.webp) | ![The bedroom scene](docs/readme/waking-up.webp) |

*Pictures from the editor and the desktop preview, not from a headset.*

## The experience

It works like a film the trainee acts out. The narration leads, and the trainee does what the voice says with their own
hands. The voice waits a few seconds for each action, then the film goes on by itself. There is no way to win the crossing:
the point is the fear, the relief and the lesson.

It is made for adult workers in company training led by a trainer.

## Status

The prototype is built and runs in the editor and in a desktop preview. **It has not been tested on a headset yet**; the plan
for that test is in [`docs/PROTOTYPE_TEST.md`](docs/PROTOTYPE_TEST.md). There is no public build.

## How it is built

- Meta Quest 2, 3 and 3S, standalone, with hand tracking. The target is 72 fps on Quest 2.
- Unity 6000.3.25f1, URP, Meta XR SDK. Narration in Turkish.
- EditMode and PlayMode tests run without a headset. Build and test commands are in [`docs/PROGRESS.md`](docs/PROGRESS.md).
- The repository uses Git LFS for images; run `git lfs install` before cloning.

## Documents

[`docs/VISION.md`](docs/VISION.md) · [`docs/PLAN.md`](docs/PLAN.md) · [`docs/DESIGN.md`](docs/DESIGN.md) ·
[`docs/INTERACTION_PLAN.md`](docs/INTERACTION_PLAN.md)

## Türkçe

Meta Quest için 2-3 dakikalık yüksekte çalışma güvenliği eğitimi. Anlatım yönlendirir, kursiyer söyleneni kendi elleriyle
yapar. Prototip hazır; gözlükte henüz denenmedi.
