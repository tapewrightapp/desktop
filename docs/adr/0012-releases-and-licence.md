# 12. One app, a portable build here, and the MPL

Status: accepted, 2026-12-19. Replaces the distribution part of [ADR 4](0004-distribution-and-licensing.md). The licence
part is replaced by [ADR 15](0015-source-available-licence.md).

## Decision

- There is one app and one codebase. No feature is held back from anybody.
- GitHub Releases carries the source and a **portable zip** that runs without installing. It does not update itself.
- An official packaged app is planned for the Microsoft Store as a one-time purchase. It adds easy installation and
  automatic updates, and pays for the work. It has the same features.
- No subscription, accounts, advertising, licence keys or copy protection, and nothing is sent home by default.
  ([ADR 14](0014-anonymous-statistics.md) changed the last part.)
- The code moves from MIT to the **Mozilla Public License 2.0**, before anything is public. Anyone may use, change and
  sell it, but changes to our files must stay open. The [name and logo](../../TRADEMARKS.md) are separate.

## Why

MPL is file by file, so it fits with the MIT and BSD packages we ship and places no duty on other people's own files.
FFmpeg stays outside the app, as ADR 4 explains. The Store allows an app to depend on other software if its description
says so [at the start](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies).

## Versions

[Semantic Versioning](https://semver.org), taken from Git tags such as `v0.2.0-beta.1`. See [releasing](../releasing.md).
