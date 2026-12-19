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
- Recover the original 24 film frames a second for viewing copies of movies, the main kind of tape
  available for testing.
- Let the user choose a viewing copy of only the movie, or of the whole tape with its previews and
  chapter marks. Find where the movie starts by itself, and let the user correct it.
- Choose a tape from the library before recording. A finished recording marks it as recorded and
  keeps its measurements and checks as evidence for "Verified".

## Later

- Smooth 59.94 viewing copies of camcorder tapes. Needs someone with such tapes to test it.
- Find tape speckle and repeated lines, using FFmpeg's `signalstats` filter.
- Find clicks, silence and left/right imbalance in the sound.
- Look at the two fields of a frame separately.
- Copy masters to network storage, verify the copy, and show in the library which tapes are backed up.
  Never delete the original automatically.
- Find recordings already on disk and suggest which tape each belongs to.
- Combine several recordings of one tape: align first, then fill in missing frames and repair only
  damaged areas.

## Testing

- Done: simulated missing and repeated frames, sound gaps and sound drift.
- Next: a disconnected card, a full disk and a sudden exit.
