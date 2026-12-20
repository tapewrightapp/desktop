# Privacy

Last changed: 19 December 2026. This covers the Tapewright app for Windows. The website has its own notice.

**Tapewright has no accounts, advertising, analytics or telemetry. Your recordings never leave your computer unless you
copy them yourself, and nobody, including the makers of Tapewright, can see what you record.**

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
| You press a link | What your browser sends | The site you open |

As with any request, the receiving service also sees your IP address, and that the request came from Tapewright. Each has
its own privacy policy. All connections are encrypted.

Turn off **Settings → Look up editions and barcodes online** to stop the lookups. Everything else in the app keeps working
without the internet.

If you got the app from the Microsoft Store, Microsoft handles the purchase, updates and any crash reports you allow
Windows to send, under [its own privacy statement](https://privacy.microsoft.com/privacystatement). We are not given your
name or payment details.

## Questions and changes

Ask through the [project's issues](https://github.com/tapewrightapp/desktop/issues), without posting anything private.
Changes to this page are kept in the project's history.
