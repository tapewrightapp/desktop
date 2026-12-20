# 8. How tapes become masters and viewing copies

Status: accepted, 2026-12-19

## Goals

Finish soon after the tape does, never disturb a recording, and never hand over a copy that has not been
checked.

## Decision

A separate program does the work, so closing or crashing the app stops nothing.

**While a tape is recording**, it follows the growing file. It runs at the lowest priority on a few threads,
because a fully loaded computer probably costs frames. Other conversions also slow down while any tape is
recording.

**For a finished recording** it uses everything. A single run cannot, because rebuilding film frames works on
one thread. So the tape is cut into half-minute pieces, eight are encoded at a time, and they are joined
without another encode. Pieces use an NVIDIA card if there is one, and x264 otherwise. Home NVIDIA cards
allow only a few encoders at once for the whole computer, so conversions share eight between them.

The recording is read once, in order, and handed to the master and the pieces from memory. Letting each
piece read for itself kept a USB hard disk jumping back and forth: the master ran at 2.3 times playing speed,
against 11 with one reader.

The whole tape is encoded once. The copy with previews and the copy of only the movie are both cut from that
encode, so a second copy costs seconds.

## Finding the movie

No timings are fixed, and no AI model is used. The finder reads the tape as tiny pictures and quiet sound:

1. Blank stretches have a dark, even picture and silence. Those at both ends are left out,
   and so are signs the VCR shows long after the tape has ended, such as "rewind".
2. The library knows the film's running time. Counting back from the end of the tape gives a rough start.
3. The start moves to the best blank gap nearby. Between equally good gaps the first wins, so that a
   dedication or logo is not lost.

Without a running time, or a clear gap, the copy keeps the whole tape. That is also the default.

## Keeping picture and sound together

The recorder writes down when every frame arrived. Lost frames are filled by repeating the one before, so
the picture never runs ahead.

Each finished copy is then compared with the tape at many places, for picture and sound separately:

- in time everywhere: the copy is accepted;
- off by the same amount everywhere: the sound is moved, without another encode;
- drifting: the copy is made again, with every frame placed by the clock;
- still wrong: the copy is refused, and the app says so.

## An ffmpeg fault

ffmpeg 9.1 can freeze when one command makes pictures and several kinds of sound. It used no processor time
at all, in up to 12 of 12 runs. Groups that never froze in at least 10 runs each are used instead, as
separate commands. If one uses no processor time for 30 seconds while it has input, it is started again, up
to three times. If the master freezes, the steps reading it start over too.

## Switching things off

Each part is a flag in `Extras`, on by default, so anyone can have a plain copy or only the recording. Without
"film motion", copies have 59.94 frames a second, which suits camcorder tapes and television. They are encoded in
one go, because pieces can only be joined where film frames line up.

## Moving the start of the movie

Finding the start is a guess, so the user can move it by looking at pictures from the tape. The finished copies
are cut again without encoding, which takes about a minute for a whole tape on a hard disk, and every packet is compared with the old copy before
replacing it. Only if no copy holds the new start are the copies made again from the recording or the master.

## Telling film from video

Film repeats a field in every fifth frame, and video never does. FFmpeg's `idet` filter found repeats in 5% to 25%
of frames on 14 tapes of films, and none in simulated video. Tapewright looks at eight places and treats a tape as
video only if at least three places with movement agree, and three quarters of them do. No real camcorder tape has
been tested yet.
