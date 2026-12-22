# Versions and releases

Versions follow [Semantic Versioning](https://semver.org). The Git tag is the only place where a release gets its number.

| Version | Meaning |
|---|---|
| `0.x.0` | New features. Before 1.0, settings and files may still change |
| `0.x.y` | Only fixes |
| `0.x.0-alpha.1` | Try it out. Things are missing or may break |
| `0.x.0-beta.1` | Feature complete. Looking for faults |
| `1.0.0` | Recordings, masters and the library stay readable by every later 1.x version |

Builds from the source without a tag are called `0.x.0-dev`, after the next version in `Directory.Build.props`.

## Making a release

1. Bring in the latest checked VHS editions: `pwsh tools/update-vhs-list.ps1 -Commit <sha>` with the newest commit of
   [vhs-database](https://github.com/tapewrightapp/vhs-database), and commit `packaging/vhs-releases.*`.
2. In `CHANGELOG.md`, move what is under `Unreleased` to a heading such as `## [0.2.0-beta.1] - 2027-01-31`.
3. Merge that to `main` and wait for CI.
4. Sign and push a tag: `git tag -s v0.2.0-beta.1 -m "Tapewright 0.2.0-beta.1"`, then `git push origin v0.2.0-beta.1`.
5. The release workflow runs every test, builds the portable zip and the Store package, lists the licences of what they ship,
   [signs](signing.md) the zip's programs if that is set up, and makes a **draft** release with the changelog text and a SHA-256 checksum.
6. Download the zip, try it on a tape, and publish the draft by hand. A finished version then also goes to the
   [Microsoft Store](store.md), once that is set up.

Running the workflow by hand builds the same zip without making a release.

Afterwards, raise the number in `Directory.Build.props` to the next planned version.
