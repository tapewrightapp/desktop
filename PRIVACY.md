# Privacy

Last changed: 19 December 2026. This covers the Tapewright app for Windows. The website has its own notice.

**Your recordings never leave your computer unless you copy them yourself, and nobody, including the makers of Tapewright,
can see what you record. There are no accounts and no advertising. Anonymous statistics about how the app is used are sent
only after the app has asked you, and you can turn them off at any time.**

## What stays on your computer

Your recordings, masters and copies, your library, your settings, and reports about each tape. The app reads the capture
device you choose, which Windows may list as a camera and a microphone, only to show and record your tapes. It does not
use them for anything else.

You decide where tapes are saved. The library and settings are in `Videos\Tapewright\App data` for the installed app,
and in `%LOCALAPPDATA%\Tapewright` for the portable one. Delete those folders to delete the data. Removing the installed
app leaves your tapes and library in place.

## What is sent over the internet

| When | What is sent | To whom |
|---|---|---|
| You agree to download FFmpeg or more codecs | A request for the file | GitHub |
| You look for editions of a film, or scan a barcode | The title or the barcode | UPCitemdb and, in the portable app, MusicBrainz |
| The same, with tapes from outside the US included | The title or the barcode | Bibliothèque nationale de France |
| You agree to anonymous statistics | [The list below](#anonymous-statistics), and nothing else | TelemetryDeck |
| You press a link | What your browser sends | The site you open |

As with any request, the receiving service also sees your IP address, and that the request came from Tapewright. Each has
its own privacy policy. All connections are encrypted.

Turn off **Settings → Look up editions and barcodes online** to stop the lookups. Everything else in the app keeps working
without the internet. **Record only** stops both the lookups and the statistics.

## The command line

`tapewright-cli` looks nothing up and sends no statistics. Only its `setup --download` uses the internet, to get FFmpeg.

## Anonymous statistics

They tell us how many people use Tapewright, what they use it for, and what breaks. They are not used to follow anyone, for
advertising, or to build profiles.

**Your choice.** The app asks the first time you open it, and sends nothing before you answer. The switch starts on, except
in the European Economic Area, where it starts off because the law there asks for an active choice. Change it at any time in
**Settings → Send anonymous statistics**. **See what was sent** shows every message since the app started, word for word.
Only official builds can send statistics. One you build yourself from the source cannot.

**When something is sent:** the first time (`TelemetryDeck.Acquisition.newInstallDetected`), when the app starts
(`TelemetryDeck.Session.started`), after a recording (`Recording.finished`, `Recording.failed`), after files are made, checked
or backed up (`Conversion.finished`), after downloading FFmpeg (`Setup.ffmpegDownloaded`), and, the next time it starts, if
the app crashed (`TelemetryDeck.Error.occurred`) or ended in another unusual way (`App.endedUnexpectedly`).

| Every message has | |
|---|---|
| `clientUser` | A scrambled (SHA-256) form of a random number made on your computer. It only tells installations apart |
| `sessionID` | Another random number, new each time the app starts |
| `receivedAt` | The date and hour, without minutes |
| `appID`, `type`, `isTestMode` | Which app, which of the messages above, and whether it is only a test |
| `TelemetryDeck.AppInfo.version`, `Tapewright.Install.kind` | The version of Tapewright, and whether it is the Store or the portable one |
| `TelemetryDeck.Device.platform`, `TelemetryDeck.Device.operatingSystem`, `TelemetryDeck.Device.systemVersion`, `TelemetryDeck.Device.architecture` | "Windows", its version, and the type of processor |

| Some also have | |
|---|---|
| `Tapewright.Library.size` | A range for the number of tapes, such as "11-50" |
| `Tapewright.Recording.ending`, `Tapewright.Recording.reason` | Why it ended or failed, from a fixed list |
| `Tapewright.Recording.length`, `Tapewright.Conversion.length` | A range, such as "90-119 min" |
| `Tapewright.Recording.missingFrames`, `Tapewright.Recording.soundGaps` | A range, such as "1-10" |
| `Tapewright.Recording.codec`, `Tapewright.Conversion.copyCodec`, `Tapewright.Conversion.masterCodec` | The codecs chosen |
| `Tapewright.Recording.card` | The model of capture card if we know it, otherwise "other" |
| `Tapewright.Conversion.kind`, `Tapewright.Conversion.result` | Made, checked or backed up, and whether that worked |
| `Tapewright.Conversion.copies`, `Tapewright.Conversion.extras`, `Tapewright.Conversion.mayUseNvidia` | Which copies and extras were on |
| `Tapewright.Setup.worked` | Whether the download of FFmpeg worked |
| `TelemetryDeck.Error.id`, `TelemetryDeck.Error.category`, `Tapewright.Crash.trace` | The kind of error and the parts of the program it passed through. Never its message, which could hold the name of a file |

The full report of a crash stays on your computer, in `last crash.txt` beside your library.

**Who receives it.** [TelemetryDeck GmbH](https://telemetrydeck.com/privacy), Von-der-Tann-Str. 54, 86159 Augsburg, Germany, which
keeps its data in the EU. It scrambles the random number once more with a secret of its own, and says that it neither reads nor stores the
IP address of these messages. It also uses figures about devices and systems from all its customers together for its own
published surveys.

**How long.** We delete months that we no longer need. Because nothing connects a message to a person or a computer, neither we nor
TelemetryDeck can find or delete the messages of one installation. Turning statistics off deletes the random number on your
computer, so later messages could not be connected to earlier ones.

If you got the app from the Microsoft Store, Microsoft handles the purchase, updates and any crash reports you allow
Windows to send, under [its own privacy statement](https://privacy.microsoft.com/privacystatement). We are not given your
name or payment details.

## Questions and changes

Ask through the [project's issues](https://github.com/tapewrightapp/desktop/issues), without posting anything private.
Changes to this page are kept in the project's history.
