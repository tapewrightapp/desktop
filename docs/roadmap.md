# Roadmap

The order may change. Nothing here is a promise.

## First release

- Record a full tape with every frame accounted for, and stop when the tape ends.
- Keep recording if the app's window freezes or crashes.
- **Listen while recording.** An optional switch, off by default. Sound comes from a copy with its
  own buffer, which drops audio rather than ever making the recording wait. It must pass the
  full-tape test switched on, as well as off.
- Report three checks separately: whether the card delivered everything, whether the master matches
  what was received, and whether the file has changed since.
- Show and save every measurement listed in [diagnostics](diagnostics.md).
- A short list of places worth checking, so nobody has to rewatch a whole tape.

## Later

- Find tape speckle and repeated lines, using FFmpeg's `signalstats` filter.
- Find clicks, silence and left/right imbalance in the sound.
- Look at the two fields of a frame separately.
- Copy masters to network storage and verify the copy. Never delete the original automatically.
- Combine several recordings of one tape: align first, then repair only damaged areas.

## Testing

- Extend the simulated tape with faults: missing and repeated frames, sound drift, a disconnected
  card, a full disk and a sudden exit.
