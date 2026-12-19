# 2. Record in UtVideo, archive in FFV1

Status: accepted, 2026-12-19

Measured on 60 seconds of footage from three NTSC tapes. All are lossless.

| Codec | GiB per hour |
|---|---|
| FFV1 (level 3, 12 slices, intra-only) | 21.0 |
| UtVideo (median) | 24.0 |
| MagicYUV (median) | 24.4 |
| HuffYUV | 28.2 |

UtVideo is very fast, leaving the most headroom while recording. FFV1 is smaller,
openly specified (RFC 9043) and stores checksums that reveal damage.

## Graphics card or processor

Measured on 2026-12-19 with an RTX 2080 Ti and a Core i9-10850K. Master, 3 minutes of tape:

| Encoder | Time | Size | Every frame identical |
|---|---|---|---|
| FFV1 on the processor | 8.6 s | 1.2 GB | Yes |
| H.264 lossless on NVENC | 4.3 s | 2.2 GB | Yes, stored as 4:4:4 |
| HEVC lossless on NVENC | 9.2 s | 2.2 GB | Yes, stored as 4:4:4 |
| FFV1 on the graphics card (Vulkan) | Over 40 s | | Refuses level 3 for this picture |

So masters are made on the processor. Each one is decoded again and must match the recording in every
frame, timestamp and sound sample.

Viewing copy, 90 seconds of film, compared with the picture before compression:

| Encoder | Whole step | Bit rate | VMAF |
|---|---|---|---|
| x264 slow, CRF 18 | 16.6 s | 3.7 Mbit/s | 96.8 |
| H.264 NVENC p7, CQ 19 | 11.2 s | 3.4 Mbit/s | 96.5 |

The difference is not visible. The processor is the default because it scores slightly higher and needs no
particular card. NVIDIA cards are an option that saves about a third of the time. Rebuilding the film
frames takes most of the rest, and runs on the processor either way.
