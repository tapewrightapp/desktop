# 7. SQLite for the tape library

Status: accepted, 2026-12-19

## Decision

Keep the user's tapes in one [SQLite](https://sqlite.org) file, through Microsoft's
`Microsoft.Data.Sqlite` and plain SQL.

## Why

- It is one small file, needs no server, and can be opened by many other tools.
- A power cut in the middle of a change does not damage it.
- Its built-in text search finds a title among 194,000 as the user types.
- SQLite is public domain. The .NET parts are MIT and Apache 2.0.

## Alternatives

- **LiteDB** is written in C#, but only .NET programs can read its files.
- **DuckDB** is built for analysing large tables, not for many small changes.
- **Entity Framework** adds a large layer over what is currently three tables.

## What "Verified" will mean

The user ticks it, with evidence next to it: whether the card delivered everything, whether the whole master
matches the recording, how well the copies keep time, and places worth checking. Every report is kept with its
date and app version. The same report sits beside the master, with a fingerprint of every frame and the sound,
so a master can be checked again years later without the library.

## Details

- The film list is a separate read-only file, so it can be replaced without touching the library.
- Each row is one physical tape. Two copies of a film are two rows, each with its own release year,
  barcode, shelf and progress.
- There is no separate table of releases, because there is no shared list of releases to fill it.
- "Verified" always implies "recorded". The database enforces it.
- The library is copied to `library.db.backup` when the app opens, at most once a day.
- Numbered steps upgrade older libraries. An older app refuses a newer library instead of harming it.
