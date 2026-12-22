# Contributing

- Branch from `main`; open a pull request for every change. `main` must always build.
- Use [Conventional Commits](https://www.conventionalcommits.org), such as `feat: detect end of tape`.
- Sign your commits.
- The code can be read, but the [licence](LICENSE) does not let others change or share it, so code from outside is not
  accepted. Bug reports and ideas are welcome as issues.
- Add tests for behaviour you change, and run `dotnet test` and `dotnet format --verify-no-changes`.
- Say "frame" for one image of a video, and use the official name of everything technical, with a plain explanation
  beside it or when pointing at it.
- Record significant design choices in `docs/adr`.

## Adding a dependency

Say in the pull request what it is for and which licence it uses.

- **Fine to ship:** MIT, BSD, Apache-2.0, ISC, zlib.
- **Run as a separate, optional program only:** GPL, LGPL, AGPL, proprietary.
- **Not accepted:** no licence, or non-commercial terms. This includes AI model files, which
  often have a different licence from their code.

Never copy code from GPL projects such as VirtualDub2.

## Private material

**Never commit recordings or clips from tapes.** Tests must use generated video.
Also keep out email addresses, API keys and personal folder paths.

## Staying clear of copyright trouble

Please read [ADR 6](docs/adr/0006-film-data-and-copyright.md) first. In short: nothing that avoids
copy protection, no sharing of recordings, and no film frames, posters or studio logos.
