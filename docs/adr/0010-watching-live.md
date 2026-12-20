# 10. Watching the card live

Status: accepted, 2026-12-19

## Goals

Play the card as soon as the app opens, smoothly, with little delay, and without ever touching a recording.

## Decision

**Watching and recording are separate.** To watch, the app runs FFmpeg itself and writes no file. When a
recording starts, the app lets go of the card and shows the recorder's own small copy of the picture, which is
never cleaned up. Afterwards live playback returns. Each has its own lock, so watching does not hold up
conversions and recording still does.

**Sound is the clock.** FFmpeg delivers pictures and sound at a constant rate from the same moment, so counting
them says which belong together. Each picture is shown when its sound is heard. The card's clock and the
speakers' clock differ slightly, which would slowly build up delay, so the sound is resampled by at most 0.1%.

**Pictures are drawn on the render thread.** Drawing through the UI thread showed only about 41 of 60 pictures a
second. Drawing directly shows all of them.

**Both halves of each frame become a picture**, 59.94 a second, as on a television. The original lines, scan lines
and original size are options.

**Clean-up compares honestly.** FFmpeg sends the plain and the cleaned picture side by side, so both sides of the
Before/After line are the same moment. Upscaling is too slow to do live and is only done to copies.

## Measured

On the GV-USB2 with an i9-10850K and a real tape: 59 to 60 pictures a second, none lost by the card, 150 to 215 ms
from the card to the screen and speakers, and no gaps in the sound.

## Compared with VirtualDub2

Its features were reviewed as a list of ideas. No code was read or copied.

| VirtualDub2 | Tapewright |
|---|---|
| Input, socket and sound selection | Under Source |
| Brightness, contrast and other card controls | Under Card. Recordings note the values, and the Record screen warns if they are unusual |
| Histogram and levels | Brightness graph with limits |
| Volume meters and monitoring | Yes |
| Timing statistics, lost and inserted frames | Yes, with every frame logged |
| Stop by time, free space or lost signal | Yes, and at the end of the tape |
| Noise reduction, cropping, field filters | Applied to copies, never to the recording |
| Saving a picture | "Save this picture", or S |
| Correcting sound speed while recording | Left out on purpose. Timing is recorded as it is and copies are corrected |
| Choosing a codec | Left out. One lossless format is tested |
| Splitting over several disks, tuner, teletext | Not needed for tapes |
| Frame-by-frame editing | Only choosing where the movie starts |
