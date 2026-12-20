# 13. The Microsoft Store

Date: 2026-12-19. Accepted.

## Decision

**Package.** The Store app is an MSIX package with the same files as the portable zip. Microsoft
[signs MSIX packages itself](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options), at no cost, so there is no certificate to buy, protect or renew.

**The portable zip stays unsigned until the owner sets up Azure Artifact Signing.** [Signing](../signing.md) has the steps. The choices were:

| | Cost | Name that Windows shows |
|---|---|---|
| Azure Artifact Signing | $9.99 a month | The verified legal name. New files can still get a warning |
| A certificate from a CA | $150 a year or more | The same |
| [SignPath Foundation](https://signpath.org/terms) | Free | SignPath Foundation. Needs a public project that is already released, and approval by hand each time |

Azure is the cheapest that shows our own name. SignPath can be looked at again once the source is public.

**Data.** Windows keeps what a packaged app writes to AppData [in a private folder and deletes it with the app](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes). That is right
for FFmpeg, and wrong for a library of tapes. So the installed app keeps its library and settings in `Videos\Tapewright\App data`,
and copies those of the portable app the first time. The way to switch the private folder off needs a capability that
Microsoft [means for other uses](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations).

**Version numbers.** The Store [wants](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements) numbers that go up, do not start with 0 and end with 0. Version `a.b.c` becomes `(a+1).b.(c×1000+stage).0`, with
alpha from 1, beta from 301, rc from 601 and the finished version 999. The app itself shows the real version.

**Sending.** Microsoft's [command-line tool](https://github.com/microsoft/msstore-cli), pinned by checksum, sends the package when a release is published on GitHub, not when it
is tagged, so that someone has tried it first. Microsoft's documentation says the tool handles only free apps. Since version
0.4.3 it also updates paid ones, [if the price is sent as a tier](https://github.com/microsoft/msstore-cli/pull/175). Without one, the Store's interface silently makes the app free. So the
price is always sent, and read back before submitting.

## What this costs us

- The first submission, the account and the age rating are done by hand.
- Prices per country and planned sales do not survive an update, [until Microsoft changes its interface](https://github.com/microsoft/msstore-cli/issues/195).
- Windows asks installed apps for camera access. It treats a capture card as a camera. The app explains this.
- The installed app does not use MusicBrainz, whose free service is for non-commercial use.
