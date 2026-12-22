# 14. Anonymous statistics

Date: 2026-12-19. Accepted. Replaces "nothing is sent home by default" in [ADR 12](0012-releases-and-licence.md).

## Decision

Official builds can send anonymous statistics to [TelemetryDeck](https://telemetrydeck.com), to learn how many people use the app, what
they use it for, and what breaks. [PRIVACY.md](../../PRIVACY.md#anonymous-statistics) lists every value. A test fails if the app sends one that is not listed there.

- **Asked first.** A question covers the window the first time the app opens. Nothing is sent before it is answered. An app from
  the Store has no installer of ours, so this is the earliest moment.
- **The switch starts on, but off in the European Economic Area.** [Article 5(3) of the ePrivacy Directive](https://eur-lex.europa.eu/legal-content/EN/TXT/HTML/?uri=CELEX:02002L0058-20091219) wants consent before an app stores
  or reads anything on a device that it does not strictly need, and that [covers data that is not personal](https://www.edpb.europa.eu/our-work-tools/our-documents/guidelines/guidelines-22023-technical-scope-art-53-eprivacy-directive_en) too. So anonymous data settles the
  GDPR, but not this. The UK has [an exception](https://www.legislation.gov.uk/ukpga/2025/18/schedule/12) for statistics with clear information and a simple way to object.
- **Visible.** Settings has the switch, and shows each message word for word.
- **Nothing free-form.** Only fixed words, yes or no, and ranges. Times are cut to the hour before sending. The message of an error
  is never sent, because it often holds a file name.
- **No package.** There is no TelemetryDeck SDK for .NET, and one request to [its interface](https://telemetrydeck.com/docs/ingest/v3/) is enough.
- **Only official builds.** The release workflow adds the address from the repository secret `TELEMETRYDECK_APP_ID` and
  the variable `TELEMETRYDECK_NAMESPACE`. The app ID is not truly secret, since it is inside every official build, but as
  a secret it stays out of the public build logs. Forks and own builds send nothing, so they cannot disturb the figures either.

## Crashes

A crash is written to `crash.txt` beside the library. The next start sends the kind of error and the names of the methods it passed
through. If the app vanished without one, it only says so. That can also be a power cut. Crashes inside
FFmpeg or a driver have no such details. For the Store app, Microsoft's own crash reports in Partner Center cover those.

## What to look at in TelemetryDeck

| Question | Event |
|---|---|
| How many people use it, and which version | `TelemetryDeck.Session.started` |
| How many new installations | `TelemetryDeck.Acquisition.newInstallDetected` |
| Do people get to a finished tape | A funnel from new installation to `Recording.finished` to `Conversion.finished` |
| Where do they get stuck | `Recording.failed` by reason, `Setup.ffmpegDownloaded` by whether it worked |
| How reliable is recording | `Recording.finished` by missing frames and ending |
| Which codecs and extras matter | `Conversion.finished` by codec and extras |
| Do people have other cards | `Recording.finished` by card |
| What breaks | `TelemetryDeck.Error.occurred` by `TelemetryDeck.Error.id`, and `App.endedUnexpectedly` |

Versions ending in `-dev` send test messages, which TelemetryDeck keeps apart.
