# 11. A choice of codecs, with tested defaults

Status: accepted, 2026-12-19

## Decision

People can choose every codec and tune the encoders. Each list marks one choice as recommended, so nobody has to know
what a codec is. Newer codecs that suit recent devices are marked as modern.

| What | Recommended | Also offered |
|---|---|---|
| Recording | Ut Video | FFV1, HuffYUV, uncompressed |
| Master | FFV1 and FLAC | Ut Video, HuffYUV, uncompressed; ALAC, WavPack, PCM |
| Video in copies | H.265 | AV1 (modern), H.264, DNxHR HQ for editing |
| Audio in copies | AAC | Opus (modern), AC-3, FLAC, ALAC, PCM |

Recordings and masters can only use lossless codecs, and every master is still compared with its recording frame by
frame, whichever codec it uses.

## Measurements

24 seconds of film from a real NTSC tape, cleaned and cropped as for a copy, on a Core i9-10850K and an RTX 2080 Ti.
VMAF compares with the video before encoding. 100 is identical, and differences below 1 are hard to see.

| Encoder | kbit/s | VMAF | Time |
|---|---|---|---|
| x264 slow, CRF 18 (the old default) | 3147 | 97.1 | 4.8 s |
| **x265 slow, CRF 19** | 2369 | 97.0 | 20.8 s |
| x265 medium, CRF 19 | 2091 | 95.9 | 8.6 s |
| H.264 NVENC p7, CQ 19 | 3247 | 97.0 | 1.6 s |
| **H.265 NVENC p7, CQ 19** | 2997 | 96.7 | 1.2 s |
| **libaom AV1, speed 6, CRF 18** | 1769 | 96.5 | 20.1 s |
| **SVT-AV1, preset 5, CRF 18** | 1950 | 96.7 | 2.4 s |
| SVT-AV1, preset 5, CRF 22 | 1447 | 96.0 | 2.7 s |
| libaom AV1, speed 6, CRF 22 | 1310 | 95.7 | 15.8 s |

So x265 needs a quarter less space than x264 for the same quality, and AV1 about 40% less for nearly the
same. SVT-AV1 is some eight times faster than libaom. The starting value for AV1 on NVENC (CQ 24) is an estimate,
because no card that supports it was at hand.

Lossless video, the same 24 seconds:

| Codec | MB | Times playing speed |
|---|---|---|
| FFV1 | 142 | 21 |
| Ut Video | 165 | 78 |
| HuffYUV | 186 | 75 |
| Uncompressed | 501 | 50 |

## Licensing

- Naming a codec to say what a file contains is ordinary description. The app uses official names and no codec logos.
- Tapewright ships no encoder. FFmpeg comes from its own publisher after asking, with a pinned checksum, and runs as a
  separate program. The edition with SVT-AV1 works the same way. Both are GPL.
- H.264 and H.265 are covered by patents in some countries. FFmpeg
  [warns](https://www.ffmpeg.org/legal.html) companies that sell products using them. Not shipping an encoder keeps the
  risk low, but is no guarantee.
- AV1 has a [royalty-free patent licence](https://aomedia.googlesource.com/aom/+show/HEAD/third_party/SVT-AV1/PATENTS.md) from its makers. Another
  company runs a [patent pool](https://sisvel.com/licensing-programmes/audio-and-video-coding-decoding/video-coding-platform-av1)
  that claims otherwise, so the app does not promise that AV1 is free of claims.
- ProRes is left out. Apple [lists](https://support.apple.com/118584) the products it has authorized, and FFmpeg is not
  one of them. DNxHR serves the same purpose.
- AC-3 is called by its standard name, not by a brand.

This records our reasoning. It is not legal advice.
