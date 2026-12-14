# Releasing

Users download builds from the public
**[JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases)** repository, which holds
no source: the README, screenshots, license, changelog, issue templates and the release binaries.

Everything that appears there comes from [public/](../public/). Edit it here, never directly in
BuildPort-releases — the next release deletes that repository's files and copies `public/` over them.
Making this source repository public does not publish a build. A build is published only by the tag
workflow below.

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
  | `BuildPort-win-x64.zip` | `BuildPort.exe` (desktop app) + `LICENSE.md` + `THIRD-PARTY-NOTICES.md` |
  | `buildport-cli-win-x64.zip` | `buildport.exe` + `LICENSE.md` + `THIRD-PARTY-NOTICES.md` |
  | `buildport-cli-linux-x64.tar.gz` | `buildport` + `LICENSE.md` + `THIRD-PARTY-NOTICES.md` |
  | `SHA256SUMS.txt` | checksums of the three archives |

- creates the release `vX.Y.Z` in the public repository with the changelog section as notes;
- replaces the public repository's files with the contents of `public/`.

The file names are fixed on purpose: the README links to `releases/latest/download/<file>`, which
always points at the newest release.

To re-run a release for an existing tag, use **Run workflow** on the Release workflow from `main` and enter the tag. The tag must already exist and be named `vMAJOR.MINOR.PATCH`, the same string as `v` plus `<Version>`. Anything else is rejected before checkout.

## One-time setup

1. Create the public repository `JeffectH/BuildPort-releases`, empty (no README). Set its description,
   topics (`gamedev`, `steam`, `vk-play`, `release-automation`, `build-pipeline`) and, under
   Settings → Social preview, upload `public/images/steam.png`.
2. Create a fine-grained personal access token (GitHub → Settings → Developer settings → Fine-grained
   tokens): repository access **only** `JeffectH/BuildPort-releases`, permission
   **Contents: Read and write**. Pick an expiry and put a reminder to rotate it.
3. In this repository: Settings → Secrets and variables → Actions → New repository secret,
   name `RELEASES_TOKEN`, value the token.

## Secrets in GitHub Actions

`RELEASES_TOKEN` is a fine-grained personal access token. Its repository access must be **only**
`JeffectH/BuildPort-releases`, and its only repository permission must be **Contents: Read and write**.
It does not need Administration, Workflows, or access to this source repository. Set an expiry.

The token is read only by the `publish` job of the Release workflow. That job uses the `release`
environment, so it waits for a required reviewer before the token is available. The CI workflow does
not use the token. Pull requests, including pull requests from forks, do not run the Release workflow.

Do not add `pull_request_target` to either workflow, and do not pass `RELEASES_TOKEN` into a job that
runs `dotnet test` on the tagged commit. The clone URL on the runner contains the token. GitHub Actions
masks the secret in the log, and the runner is ephemeral.

Actions are pinned to a commit SHA. Hosted runners must provide the Node 24 action runtime (runner
2.327.1 or newer), which `windows-latest` and `ubuntu-latest` do. There are no self-hosted runners.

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
