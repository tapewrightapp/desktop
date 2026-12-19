# Contributing

- Branch from `main`; open a pull request for every change. `main` must always build.
- Use [Conventional Commits](https://www.conventionalcommits.org), such as `feat: detect end of tape`.
- Sign your commits.
- Add tests for behaviour you change, and run `dotnet test` and `dotnet format --verify-no-changes`.
- Record significant design choices in `docs/adr`.

**Never commit recordings or clips from tapes.** Tests must use generated video.
Also keep out email addresses, API keys and personal folder paths.
