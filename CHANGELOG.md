# Changelog

Based on [Keep a Changelog](https://keepachangelog.com), using [Semantic Versioning](https://semver.org).

## [Unreleased]

### Added

- Lossless capture settings for the I-O DATA GV-USB2.
- Command-line recorder that logs the timing of every frame, reports missing frames,
  and stops by itself after the tape ends.
- Live measurements while recording: missing and repeated frames, jitter, and gaps or drift in the
  sound. An app can read them, and cannot slow the recording down.
- Simulated tape faults, for testing without a VCR.
- Mock-up of the Record screen, with a simulated tape and a diagnostics view.
- Logo and app icon.
