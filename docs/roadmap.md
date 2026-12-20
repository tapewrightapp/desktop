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
- Choose a tape from the library before recording. A finished recording marks it as recorded and
  keeps its measurements and checks as evidence for "Verified".

## Later

- Try the smooth 59.94 copies on real camcorder tapes. Needs someone with such tapes.
- Find tape speckle and repeated lines, using FFmpeg's `signalstats` filter.
- Find clicks in the sound.
- Look at the two fields of a frame separately.
- Combine several recordings of one tape: align first, then fill in missing frames and repair only
  damaged areas.
- Mark likely scene changes on home movies, to review and turn into chapters or separate files. The master stays whole.
- Save closed captions as subtitles. The GV-USB2 offers lines 10 to 21 on a separate output. Whether captions from a tape
  arrive there has to be tried.
- Say whether a tape plays its Hi-Fi or its linear sound, and point out a change from one to the other.
- Make viewing copies on AMD and Intel graphics hardware. NVIDIA is supported now; the others need testers.

## More hardware

- Test other NTSC capture cards that deliver 720x480 through DirectShow, and list the results in `docs/cards`.
- PAL tapes: 720x576 at 25 frames a second. This affects recording, film detection, cropping and the checks.
- Cards that deliver 486 lines.

## Testing

- Done: simulated missing and repeated frames, sound gaps and sound drift.
- Done: a frozen or crashed ffmpeg, and a crashed recorder, with simulated tapes.
- Next: unplugging a real card, and a disk that really fills up.
