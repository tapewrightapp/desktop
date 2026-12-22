<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/brand/wordmark-dark.png">
  <img src="assets/brand/wordmark-light.png" alt="Tapewright" width="460">
</picture>

**VHS preservation for Windows.** From tape to archive.

Press Play on the VCR, and Tapewright does the rest. It records the tape losslessly, proves that the archive copy is
exact, and makes copies that are nice to watch.

> **Status: in development.** There is no release yet. Website: [tapewright.app](https://tapewright.app)

![Recording a tape, with loudness, waveform and spectrum below the live video](docs/screenshots/record.png)

## What each tape becomes

| Copy | Purpose | Recommended format |
|---|---|---|
| Master | Exact archive, never altered | FFV1 and FLAC in MKV |
| Regular | Cropped, with light noise reduction | H.265 and AAC in MP4 |
| Upscaled | Twice the size, for large TVs. [Limited](docs/adr/0009-upscaling.md) to what is on the tape | H.265 and AAC in MP4 |

## What works today

- **Recording** with the timing of every frame logged, and an automatic stop when the tape ends
- **Masters** that are compared with the recording, frame by frame
- **Copies** for Plex: inverse telecine for movies, deinterlacing for everything else, blank ends trimmed, and A/V sync
  checked against the tape
- **Audio instruments**: loudness to EBU R 128, true peak, waveform, spectrum, phase correlation, Hi-Fi or linear sound track, clicks and dropouts
- **Video instruments**: waveform monitor in IRE, RGB parade, vectorscope, and black, white and average levels
- **Codecs** with a tested choice marked in every list, and advanced settings for those who want them
- **Comparing** finished copies with the tape, side by side
- **A [command line](docs/command-line.md)** that records and converts without opening a window, also for scripts
- **A library** of your tapes, with film data that works offline and VHS editions by barcode

Technical values have their official names, and explain themselves in plain words when you point at them. Every extra can
be turned off. The app contains no generative AI. What comes next is in the [roadmap](docs/roadmap.md).

| | |
|---|---|
| ![Video instruments](docs/screenshots/video.png) | ![A finished conversion](docs/screenshots/conversions.png) |

<details><summary>Settings and codecs</summary>

![Settings, with the recommended codecs marked](docs/screenshots/settings.png)

</details>

The tape in these pictures is made up, and its scene is drawn.

## Hardware

Tuned first for the [I-O DATA GV-USB2](docs/cards/gv-usb2.md) with NTSC tapes. Other DirectShow cards that deliver
720x480 can be chosen under Source, but none has been tested yet. PAL is not supported.

## Getting Tapewright

An official app is planned for the Microsoft Store, as a one-time purchase that installs easily, updates itself and
supports the work. A free portable build with the same features will be on this repository's Releases page. It does not
update itself. You can also build it from source.

## Building

Needs Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test
dotnet run --project src/Tapewright.App
```

The first run looks for FFmpeg, and offers to download it if there is none that works. Choose "Simulated tape" to try recording without a VCR.

The upscaler is optional. `pwsh tools/get-upscaler.ps1` fetches its parts (18 MB, needs Python) before building.

To make a version that runs without installing anything:

```powershell
pwsh tools/package.ps1
```

## Help

See [getting help](SUPPORT.md), [measurements](docs/diagnostics.md) and
[versions and releases](docs/releasing.md). [Privacy](PRIVACY.md).

## Licence

Source-available under the [PolyForm Strict License 1.0.0](LICENSE): you may read the code, build it and use it for any
non-commercial purpose, but not change it or share copies. The Microsoft Store copy may be used for anything, business
included. The [name and logo](TRADEMARKS.md) are separate. Tapewright runs
[FFmpeg](https://ffmpeg.org) as a separate program with its own licence. See
[how dependencies are handled](docs/adr/0004-distribution-and-licensing.md) and [codecs](docs/adr/0011-codecs.md). Only
digitize tapes you have the right to copy.
