# Backlog: parked items

Items the user named and set aside for later. Nothing here is decided or scheduled yet; an item leaves this list
when it is built (note it in PROGRESS.md) or dropped by the user.

## Fixes from the 2026-12-16 headset run: built 2026-12-16

All six (hands, watch, steps in walk mode, harness, smooth turn, hints) were built as docs/INTERACTION_PLAN.md slice 3
(W1-W3); see docs/PROGRESS.md "Slice 3". What still needs the headset is listed there.

## Design ideas waiting for a decision

### Replace the transparent walls: declined by the user on 2026-12-16 ("walls stay")
The proposed mix (props behind, fear cues at the sides, footprints ahead, tunnel vision as a last resort) was not
taken; kept here only as a record in case the walls are revisited after the Quest test.

### Early fall: built 2026-12-16 (slice 3, W4)
Built as INTERACTION_PLAN "W4: early fall"; the rule is in DESIGN 11.6. Still open, for the headset run:
- `[test]` threshold: earlyFallSide 0.55 m (0.45 m until the user feedback of 2026-12-23) from the plank's rest line (0.85 m at the slab's corner over the gap,
  0.05 < s <= 0.25, where the stick alone reaches 0.75 m), over the gap from s = 0.05: does leaning out to look down
  stay under it, and does a real step off the side reach it?
- `[test]` dwell: earlyFallDwell 0.6 s; the black before the jump, earlyFallBlack 2 s.
- The narrator's line ("Daha ben söylemeden düştün" or similar) is an empty slot (`FilmAudio.earlyFallLine`): it needs a
  recording by the same narrator (no TTS). Empty, the film goes on to `black` after the 2 s with no line.
- Only the head over the gap counts (0.05 < s < 6 m); nothing on the slab itself (s <= 0.05) is a fall.
