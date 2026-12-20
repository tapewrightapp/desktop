# 4. Small installer, with FFmpeg fetched on first run

Status: accepted, 2026-12-19. How the app is distributed, and its licence, were replaced by [ADR 12](0012-releases-and-licence.md).

## Decision

Tapewright ships as a per-user installer with automatic updates, plus a portable zip,
built with [Velopack](https://github.com/velopack/velopack) (MIT) and published on GitHub Releases. It will not be listed in the Microsoft Store. Signing is wanted but does not
hold up a release, and must not reveal a maintainer's legal name.

FFmpeg is not included. On first run Tapewright asks, then downloads one pinned version
from its publisher and refuses it unless the SHA-256 checksum matches. People can choose
their own FFmpeg instead.

## Why

- Our FFmpeg build includes x264 and x265, so it is GPL. Distributing it would oblige us to
  provide its matching source with every release. Running it as a separate program does not
  change the licence of our own code.
- H.264 and H.265 may be covered by patents in some countries. Not distributing encoders
  keeps that question away from our releases.
- Everything shipped with the app is MIT or similarly permissive, including the interface
  ([ADR 5](0005-avalonia.md)). This suits both our own licence and free code signing.

## Dependencies

| Component | Licence | How it is used |
|---|---|---|
| .NET, Avalonia, CommunityToolkit.Mvvm | MIT | Shipped |
| Skia, HarfBuzz, ANGLE, Inter font (through Avalonia) | BSD, MIT, OFL | Shipped |
| Velopack | MIT | Shipped |
| FFmpeg with x264 and x265 | GPL | Downloaded on first run, run separately |
| VapourSynth | LGPL-2.1 | Optional download, run separately |
| SeedVR2 | Apache-2.0 | Optional; check the licence of the model files too |
| Real-ESRGAN | BSD-3-Clause | Optional; check the licence of the model files too |
| VideoJaNai | GPL-3.0 | Used only if already installed, run separately |
| Topaz Video | Proprietary | Used only if already installed, with the owner's licence |

## Before the first release

- Third-party notices are generated from the packages actually shipped, by `tools/package.ps1`.
- Apply to SignPath Foundation for free code signing. It bars proprietary components except
  system libraries. An unsigned app will trigger Windows warnings.

This records our reasoning. It is not legal advice.
