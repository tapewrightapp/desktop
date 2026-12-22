# Changelog

Based on [Keep a Changelog](https://keepachangelog.com), using [Semantic Versioning](https://semver.org).

## [Unreleased]

### Added

- Tapewright's own list of US VHS editions, built into the app and searched offline. A scanned barcode or a film finds its
  checked editions, with the stock number, matched by the film's Wikidata number. Several printings may share a barcode.
- The tape chosen when the app opens now shows its editions too.
- Before a new version converts the library to a newer form, it keeps a copy in the old form, so going back loses nothing.
- The Store app waits until it is closed before updating, so an update never stops a recording (Windows 11 24H2 and later).
- A tape's own picture can be dropped onto it or pasted with Ctrl+V, as well as chosen from a file, and removed again.
- A Recordings screen in place of Conversions. It lists every recording, newest first, also those with no film, with how long
  each is, how it stopped, and what was made from it. Each says whether it holds the whole tape or a part: one that stopped
  before the end of the tape, or is shorter than the film, is a part, and only a whole tape marks its film as recorded. A
  recording can be renamed and given a film until files are made from it. Watch plays a copy in your own player, which can
  be chosen there, and Open with plays the lossless file in another. `tapewright-cli recordings` lists them too.
- A command line, `tapewright-cli`, that records, converts and checks tapes without opening a window. It comes with the app,
  shares its settings and library, and can be used while the app is open. See [the command line](docs/command-line.md).
- The Record screen shows which sound track the VCR plays: Hi-Fi stereo, one sound on both sides, or the mono linear track.
  It says what to do about mono sound, and when a recording falls from stereo to mono. The report of each tape names its
  sound track and the places where it changes.
- A reminder to turn off the VCR's own noise reduction. One switch in Settings turns all advice about the VCR off.
- A Microsoft Store package, built, installed and checked for every version. It is not in the Store yet.
- Licences, the privacy policy and the source code can be opened from Settings.
- A privacy policy.
- Anonymous usage statistics, which official builds ask about before sending anything. Settings turns them off and shows
  what was sent.
- The release build can sign its programs, once a certificate is set up.

### Removed

- UPCitemdb and MusicBrainz are no longer asked about editions and barcodes. Their free use does not cover a paid app.

### Changed

- Updated SQLite, the .NET tensor library, the test tools and the build actions. ONNX Runtime stays at the version of its
  graphics-card part, which must match.
- The licence is now the PolyForm Strict License 1.0.0: the code can be read and used for non-commercial purposes, but not
  changed or shared. The Microsoft Store copy may be used for anything.
- One switch turns the sound off, for watching and for recording, and the app remembers it. It is the speaker button beside
  the volume, or the M key, and the volume is kept. "Listen while recording" is gone. It did nothing until a recording
  started, and the recording could then turn the sound on by itself.
- "Just record" is now "Make master and copies", is on at first, and sits above the record button, where it says what happens.
  Turning it off no longer also turns off the stop at the end of the tape, the online lookups or the statistics. Each has
  its own switch in Settings.
- Icons on the buttons under the video, the record button, and the buttons that play a copy or show it in its folder.
- FFmpeg is found by itself. Every copy on the computer is checked, and the one with the most codecs, then the newest, is
  used. A download is only offered if none of them works. Settings shows which one is in use.
- The FFmpeg that Tapewright offers now has every codec, also the fast AV1 encoder, and is a smaller download. Codecs that
  the FFmpeg in use does not have cannot be chosen, and a choice it cannot make is replaced and explained.
- A tape that is added to the library is ready to record at once, and each tape has a button to record it. The Record screen
  helps to find the film, shows the disk space before a recording starts, and leads to the files when it ends.
- A tape that does not fit on the disk is mentioned before the recording starts, with a button to use the disk with the most
  room. The hours left now count the master and copies too.
- Finished copies have a Watch button, and a step that fails says why.
- A conversion that was cut short can be tried again, even if its master was already finished.
- Large collections open quickly, because 120 tapes are shown at a time.
- Files that cannot be converted are explained in plain words.
- An installed app keeps its library beside the tapes, so that removing the app does not delete it, and takes over the
  library of the portable one.

### Fixed

- The warning about disk space was drawn over the readings on the Record screen.
- Films with an apostrophe in their title, such as "Simba's Pride", could not be converted.
- A fade could make the upscaled copy fail its A/V sync check, although it was in sync.
- FFmpeg went on in the background if a conversion was ended by force.
- The window could not be moved by its title bar, and its edges were hard to grab.
- The licence texts of Avalonia, the Inter typeface, SQLite and three more libraries were named but not included.
- The checksum file could not be read by `sha256sum`.
- Windows is told that the app is sharp on high-resolution screens, which the Store checks for.
- Building the film list stopped when Wikidata's answer was cut off. It now asks again, and keeps the answers for later builds.

## [0.1.0-alpha.1] - 2026-12-19

### Added

- Audio instruments: loudness to EBU R 128, true peak, waveform, spectrum, phase correlation, DC offset, clicks and dropouts.
- Video instruments: waveform monitor in IRE, RGB parade, vectorscope, and black, white and average levels.
- A choice of codecs for recordings, masters and copies, with tested choices marked, and advanced encoder settings.
- An optional download of the fast SVT-AV1 encoder, checked before use.
- Portable builds made from Git tags, with a checksum.
- Lossless capture settings for the I-O DATA GV-USB2.
- Command-line recorder that logs the timing of every frame, reports missing frames,
  and stops by itself after the tape ends.
- Live measurements while recording: missing and repeated frames, jitter, and gaps or drift in the
  sound. An app can read them, and cannot slow the recording down.
- Simulated tape faults, for testing without a VCR.
- Record screen with live picture, sound meters, timeline and diagnostics, following a separate
  recorder. It records from the card, or a simulated tape.
- Optional listening while recording. It plays a copy, so it cannot disturb the recording.
- Library of the tapes you own or want, showing which are recorded and verified, with a daily backup.
- Several copies of one film, each with its own release year, barcode and shelf.
- Lossless masters, checked frame by frame against the recording, and cropped 24 fps Plex copies of movies,
  with or without the previews. Both are made while the tape records.
- Blank ends are left out, the start of the movie is found, and every copy is checked against the tape for
  timing and corrected if needed.
- A report for each tape, kept beside the master and in the library: lost frames, places worth checking, and
  how well the copies keep time. "Check again" shows later whether the master has changed.
- Finds recordings that have not been converted, and can delete a recording once its master has passed every
  check. It asks twice, and never deletes anything by itself.
- First-run setup that downloads a tested FFmpeg after asking, and refuses any file with another checksum.
- A script that packages the app with everything it needs, and lists the licences of what it ships.
- A recording stops safely if the card goes silent or the disk fills up, and one cut short by a crash or
  power cut can still be converted. Tapes that would not fit on the disk are refused before recording.
- Noticing when one side of the sound drops out or is much quieter.
- Backing up each new master to another disk or the network, read back and compared before it counts.
- Choosing where the movie starts by looking at the tape, if Tapewright found the wrong place.
- Settings for every extra, all on by default, and one "Just record" switch that turns them all off.
- An upscaled copy for large TVs, limited so that it cannot invent detail, which can also fill a widescreen TV.
- Smooth 59.94 copies of camcorder tapes and television, which are told from films automatically.
- Conversions screen with every step, its speed and the time left, and optional details.
- Less certain VHS editions and tapes sold in France, shown only if asked for.
- Watching the card live without recording, in the main window, a window of its own or full screen, with optional
  clean-up, a Before/After line, performance readout, saved pictures, and a choice of video, socket and sound.
- The card's own picture controls, such as brightness and contrast, noted in each recording, with a warning
  when they are not at their usual values.
- Comparing a finished copy with the tape, moment by moment.
- Barcode scanning that remembers each tape, VHS editions with studio barcodes for each film, and export to a spreadsheet.
- Film search with 194,000 titles that works offline, and file names that Plex matches exactly.
- Covers drawn by the app, or your own pictures.
- Logo and app icon.

### Changed

- Copies use H.265 instead of H.264, which needs about a quarter less space at the same quality. H.264 can still be chosen.
- Official technical names throughout, each with a plain explanation.
- The licence is now the Mozilla Public License 2.0.
