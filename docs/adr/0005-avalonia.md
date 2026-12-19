# 5. Avalonia for the interface

Status: proposed, 2026-12-19, pending a look at the mock-up

## Decision

Build the desktop app with [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12 instead of WinUI 3.

## Why

- It is MIT licensed throughout. WinUI 3's shipped files use Microsoft's own terms, which makes
  free code signing for open-source projects less likely.
- It draws its own graphics, which suits live video, meters and a timeline.
- It keeps the recorder and tests in C#.
- [Beutl](https://github.com/b-editor/beutl), an open-source video editor, uses the same stack.

## Costs

- Windows 11's Mica background has an
  [open bug](https://github.com/AvaloniaUI/Avalonia/issues/22867). The design does not use it.
- It will not match Windows' own apps exactly.

If accepted, the Windows App SDK entries in ADR 4 no longer apply.
