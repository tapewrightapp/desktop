<img src="assets/logo.png" alt="" width="96">

# Tapewright

Press Play on the VCR. Tapewright does the rest.

Tapewright will be a Windows app that records video tapes losslessly, proves the
archive copy is exact, and makes copies that are nice to watch.

> **Status: early development.** There is nothing to download yet.

## Planned output for each tape

| Copy | Purpose | Format |
|---|---|---|
| Master | Exact archive, never altered | FFV1 + FLAC in MKV |
| Regular | Cropped and gently cleaned, original detail only | H.264 |
| AI Enhanced | Optional restored and upscaled copy | H.265 10-bit |

## Roadmap

1. Recording engine: lossless capture, missing-frame log, end-of-tape detection
2. Master pipeline: trim, FFV1, exact-copy check
3. [Avalonia](https://github.com/AvaloniaUI/Avalonia) app with live preview and diagnostics
4. Calibration screen for capture card and VCR settings
5. Regular and AI Enhanced copies
6. Multi-pass recording

More detail is in the [roadmap](docs/roadmap.md).

## Building

Needs Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test
```

## Trying the interface

A mock-up of the Record screen, using a simulated tape:

```powershell
dotnet run --project src/Tapewright.App
```

## Trying the recorder

Needs FFmpeg 5.1 or later. This records a simulated tape, so no VCR is needed:

```powershell
dotnet run --project src/Tapewright.Recorder -- --output test.mkv --simulate-seconds 10 --stop-after-blank-seconds 5
```

Add `--simulate-faults MissingFrames,RepeatedFrames,SoundGap,SoundDrift` to see it catch problems.

## Hardware

Tuned first for the [I-O DATA GV-USB2](docs/cards/gv-usb2.md) with NTSC tapes. Support for other
DirectShow cards is planned.

## Licence

[MIT](LICENSE). Tapewright runs [FFmpeg](https://ffmpeg.org) as a separate program
with its own licence. See [how dependencies are handled](docs/adr/0004-distribution-and-licensing.md). Only digitize tapes you have the right to copy.
