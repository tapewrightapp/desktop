# 15. Source-available, under PolyForm Strict

Status: accepted, 2026-12-22. Replaces the licence part of [ADR 12](0012-releases-and-licence.md).

## Decision

The code moves from the Mozilla Public License 2.0 to the [PolyForm Strict License 1.0.0](https://polyformproject.org/licenses/strict/1.0.0),
before anything is public. Nothing was ever published under the MPL.

- Anyone may read the code, build it and use it for any non-commercial purpose.
- Nobody else may change it, share copies or sell it. Only official builds exist: the portable zip on GitHub and the
  Microsoft Store app.
- The Store copy has its own terms (see [store.md](../store.md)) that allow any use, business included.
- Code from outside is not accepted, because contributors could not license changes they may not make.

## Why

The app is paid for in the Store, while its code stays open to read, so people can check what it does with their tapes
and their data. The MPL would have let anyone sell a copy. The
[Functional Source License](https://fsl.software/) and PolyForm Noncommercial would allow forks. Strict allows reading
and personal use only.

## Consequences

- Tapewright is source-available, not open source. Never call it open source.
- GitHub lets anyone fork a public repository on GitHub itself. The licence still forbids changing or sharing that copy.
- The parts we ship are under MIT, BSD, Apache 2.0 and the SIL Open Font License, which allow this. FFmpeg (GPL) stays a
  separate program that the user downloads, as [ADR 4](0004-distribution-and-licensing.md) explains.
- Every version sold still has its code public, as promised. `submit-store.ps1` checks this.
