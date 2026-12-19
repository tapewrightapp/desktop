# 1. C# on .NET 10 with WinUI 3

Status: accepted, 2026-12-19. The WinUI 3 part is replaced by [ADR 5](0005-avalonia.md).

Capture cards like the GV-USB2 depend on Windows DirectShow drivers, so being
cross-platform gains us nothing. WinUI 3 gives a native Windows 11 interface. .NET 10 is an
LTS release, supported until the same date as .NET 11 (2028-11-14).

The recording engine runs in its own process, so an interface crash cannot ruin a tape.
