# I-O DATA GV-USB2

The first card Tapewright is tuned for. Any DirectShow card should work with a general profile;
what is listed here belongs in this card's own profile, never in shared code.

Read from the Windows driver on 2026-12-19, without changing any setting.

## What it offers

| Feature | Detail |
|---|---|
| Inputs | Composite (0), S-Video (1), stereo line audio (2) |
| Video | 720x480 at 29.97 and 720x576 at 25, 8-bit 4:2:2 (`yuyv422`), plus smaller sizes |
| Field rate | Also advertises 59.94 and 50 pictures a second. Untested. |
| Audio | 48 kHz, 16-bit, stereo only |
| Picture controls (0 to 255) | Brightness 128, contrast 105, hue 128, saturation 128, sharpness 16 |
| Signal | Reports horizontal lock and line count |
| Dropped frames | Not reported |

## How the profile uses it

- Choose S-Video and full size every time, instead of trusting what another program left behind.
- Read the picture controls before recording and save them with it. Warn when they are not at their
  defaults, because other programs can change them.
- Use the card's own frame times. They are even, and still reveal real losses.
- Keep the card's audio and video on one clock by recording both together.

## To test

- Whether lowering contrast keeps highlights that the default clips. Clipping in the card cannot be
  repaired later, so this matters more than any software setting.
- Whether sharpness 16 adds outlines, and whether 0 is truly neutral.
- Whether the 59.94 mode gives separate fields or only repeats pictures.
- Whether signal lock drops during tape damage, and quickly enough to be useful.
- Whether reading the signal while recording disturbs it. If it does, leave it off.
