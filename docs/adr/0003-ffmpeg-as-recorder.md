# 3. Use FFmpeg as the recorder

Status: accepted on 2026-12-19 after a full-tape test

FFmpeg lets Tapewright watch the signal while recording. A 35-second capture had no
missing frames. When a two-second freeze was
forced, the card's own timestamps showed the lost frames as a gap, so losses are detectable.

## Full-tape test

A commercial tape was recorded from start to finish: 1 hour 45 minutes, 188,509 frames, 42.5 GB.

- The recorder stopped by itself, 3 minutes after the last picture.
- After the first 70 seconds, 13 single frames were missing from the film and its credits. The gaps lasted
  53 to 64 ms. A frame dropped by the computer would leave 66.7 ms, so the signal itself had jumped.
- A capture of the same tape made in June with VirtualDub2 misses a frame at 6 of those moments for
  certain, and probably at 4 more. At the other 3 it has the frame. So most losses come from the tape, and
  a second recording can fill in some of the rest.
- One 50 ms block of sound was missing before the tape ended, 3 minutes in. The sound also runs 24 parts per million slow against
  the clock, which the timestamps correct in steps of 10 ms. Conversions must keep to the timestamps, or
  the sound ends up about 0.2 seconds off.

VirtualDub2 is GPL, so none of its code may be copied into this MIT project.
