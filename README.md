<img src="assets/logo.png" alt="" width="96">

# Tapewright

Press Play on the VCR. Tapewright does the rest.

Tapewright is a Windows app that records video tapes losslessly, proves the
archive copy is exact, and makes copies that are nice to watch.

> **Status: early development.** There is nothing to download yet.

## What each tape becomes

| Copy | Purpose | Format |
|---|---|---|
| Master | Exact archive, never altered | FFV1 + FLAC in MKV |
| Regular | Cropped and gently cleaned, original detail only | H.264 |
| Upscaled | Twice the size and cleaner, for large TVs. Adds no invented detail | H.264 |

## What works today

- Recording from the card with every frame's timing logged, live picture and sound, and an automatic stop
- A checked lossless master and Plex copies, made while the tape plays
- Finding previews and blank ends, and keeping picture and sound together
- A report of lost frames and places worth checking
- Watching the card live, in the app, in its own window or full screen, with optional clean-up
- Comparing finished copies with the tape, side by side
- A library of your tapes, with film data that works offline and VHS editions by barcode
- Settings for every extra, and one "Just record" switch that turns them all off

Tapewright uses no generative AI. The upscaler is [limited](docs/adr/0009-upscaling.md) to what is on the tape.
What comes next is in the [roadmap](docs/roadmap.md).

## Building

Needs Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test
dotnet run --project src/Tapewright.App
```

The first run offers to download FFmpeg. Choose "Simulated tape" to try recording without a VCR.

The upscaler is optional. `pwsh tools/get-upscaler.ps1` fetches its parts (18 MB, needs Python) before building.

To make a version that runs without installing anything:

```powershell
pwsh tools/package.ps1
```

## Hardware

Tuned first for the [I-O DATA GV-USB2](docs/cards/gv-usb2.md) with NTSC tapes. Other DirectShow cards that deliver
720x480 can be chosen under Source, but none has been tested yet. PAL is not supported.

## Licence

[MIT](LICENSE). Tapewright runs [FFmpeg](https://ffmpeg.org) as a separate program
with its own licence. See [how dependencies are handled](docs/adr/0004-distribution-and-licensing.md). Only digitize tapes you have the right to copy.
