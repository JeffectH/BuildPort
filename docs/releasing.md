# Releasing

The source code lives in this private repository. Users download builds from the public
**[JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases)** repository, which holds
no code: only the README, screenshots, license, changelog, issue templates and the release binaries.

Everything that appears in the public repository comes from [public/](../public/). Edit it here, never
directly in the public repository — the next release overwrites it.

## Cutting a release

1. Bump `<Version>` in [Directory.Build.props](../Directory.Build.props) as usual
   ([versioning.md](versioning.md)).
2. Add a section for that version at the top of [public/CHANGELOG.md](../public/CHANGELOG.md):
   `## [1.4.0] - 2026-11-02`. Its text becomes the release notes.
3. If the UI changed, refresh the screenshots in [public/images/](../public/images/) (see below).
4. Commit, push `main`, then tag the commit and push the tag:

   ```bash
   git tag v1.4.0
   git push origin v1.4.0
   ```

The [Release workflow](../.github/workflows/release.yml) then:

- fails early if the tag is not `v` + the version in `Directory.Build.props`, or the changelog has no
  section for it;
- builds and tests, then publishes single-file self-contained executables:

  | File | Contents |
  |---|---|
  | `BuildPort-win-x64.zip` | `BuildPort.exe` (desktop app) + `LICENSE.md` |
  | `buildport-cli-win-x64.zip` | `buildport.exe` + `LICENSE.md` |
  | `buildport-cli-linux-x64.tar.gz` | `buildport` + `LICENSE.md` |
  | `SHA256SUMS.txt` | checksums of the three archives |

- creates the release `vX.Y.Z` in the public repository with the changelog section as notes;
- replaces the public repository's files with the contents of `public/`.

The file names are fixed on purpose: the README links to `releases/latest/download/<file>`, which
always points at the newest release.

To re-run a release for an existing tag, use **Run workflow** on the Release workflow and enter the tag.

## One-time setup

1. Create the public repository `JeffectH/BuildPort-releases`, empty (no README). Set its description,
   topics (`gamedev`, `steam`, `vk-play`, `release-automation`, `build-pipeline`) and, under
   Settings → Social preview, upload `public/images/steam.png`.
2. Create a fine-grained personal access token (GitHub → Settings → Developer settings → Fine-grained
   tokens): repository access **only** `JeffectH/BuildPort-releases`, permission
   **Contents: Read and write**. Pick an expiry and put a reminder to rotate it.
3. In this repository: Settings → Secrets and variables → Actions → New repository secret,
   name `RELEASES_TOKEN`, value the token.

## Screenshots

Taken from a published build with demo data, never real project settings:

1. Back up `%LOCALAPPDATA%\BuildPort\gui-settings.json`.
2. Replace it with demo values (game "Skyline Rally", Steam app 480 / depot 481, folders under
   `D:\SkylineRally\Builds\…`) and run the app at its default 1100×760 window size.
3. Capture the window only, no desktop, as PNG into `public/images/`: `steam.png`, `vk.png`, `rt.png`,
   `tools.png`, and `steam-ru.png` with the language set to Russian.
4. Restore the backed-up settings.

## macOS

The workflow does not build for macOS yet. A build made on a Mac can be attached to the existing release
by hand on the public repository's release page; name it `BuildPort-osx-arm64.zip` and add its checksum
to the release notes.
