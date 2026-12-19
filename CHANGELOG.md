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
- Record screen with live picture, sound meters, timeline and diagnostics, following a separate
  recorder. It records simulated tapes for now.
- Optional listening while recording. It plays a copy, so it cannot disturb the recording.
- Library of the tapes you own or want, showing which are recorded and verified, with a daily backup.
- Several copies of one film, each with its own release year, barcode and shelf.
- Barcode scanning that remembers each tape, an optional online search for VHS editions and new barcodes, and export to a spreadsheet.
- Film search with 194,000 titles that works offline, and file names that Plex matches exactly.
- Covers drawn by the app, or your own pictures.
- Logo and app icon.
