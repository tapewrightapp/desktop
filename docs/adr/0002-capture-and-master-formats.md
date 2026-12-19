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
