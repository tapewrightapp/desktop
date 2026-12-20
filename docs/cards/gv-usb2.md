# I-O DATA GV-USB2

The first card Tapewright is tuned for. Any DirectShow card should work with a general profile;
what is listed here belongs in this card's own profile, never in shared code.

Measured and read from the Windows driver (1.1.0.199) on 2026-12-19, unless noted.

## What is inside

| Part | Detail |
|---|---|
| USB bridge | Syntek STK1150 |
| Video decoder | Techwell TW9910 |
| USB ID | 04bb:0532 |

The chips are known from the open Linux drivers, read for facts only. The TW9910 data sheet could not be obtained,
so nothing here relies on it.

## What it offers

| Feature | Detail |
|---|---|
| Inputs | Composite (0), S-Video (1), stereo line audio (2) |
| Video | 720x480 at 29.97 and 720x576 at 25, 8-bit 4:2:2 (`yuyv422`), plus smaller sizes |
| Field rate | Also advertises 59.94 and 50 pictures a second. Not used, see below |
| Audio | 48 kHz, 16-bit, stereo only |
| Picture controls (0 to 255) | Brightness 128, contrast 105, hue 128, saturation 128, sharpness 16 |
| Signal | Reports horizontal lock and line count |
| Dropped frames | Not reported |

## How the profile uses it

- Choose S-Video and full size every time, instead of trusting what another program left behind.
- The picture controls are noted inside each recording (`CAPTURE_SETTINGS`). The Record screen warns when they
  are not at their defaults, because other programs can change them.
- Use the card's own frame times. They are even, and still reveal real losses.
- Keep the card's audio and video on one clock by recording both together.

- The 59.94 mode repeats the older half of each frame beside the newer one. It adds no detail and took about 45 ms
  longer to arrive (188 against 142 ms), so Tapewright uses 29.97 and separates the halves itself.
- The driver can be asked about its signal, and its controls changed, while the card plays. No frames were lost.
- Below black, the card stops at 1. On one whole movie about 0.06% of the picture was there, too little to
  justify raising the brightness.

## To test

- Whether closed captions arrive. The driver offers a VBI output with lines 10 to 21 of NTSC, as 1440 samples a line at
  27 MHz. Captions are on line 21. The 480 picture lines do not include it.
- Whether lowering contrast keeps highlights that the default clips. Clipping in the card cannot be
  repaired later, so this matters more than any software setting.
- Whether sharpness 16 adds outlines, and whether 0 is truly neutral.
- Whether signal lock drops during tape damage, and quickly enough to be useful.
- Whether reading the signal while recording disturbs it. Tapewright does so only before recording.
