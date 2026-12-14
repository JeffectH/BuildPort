# Contributing to BuildPort

BuildPort is maintained by one person. Issues and pull requests are welcome on
[JeffectH/BuildPort](https://github.com/JeffectH/BuildPort).

[JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases) only stores the download
page and the release binaries. Its files are replaced from [public/](public/) on every release.
Open code changes here, not there.

## Before you start

- Bugs and small fixes can go straight to a pull request.
- A new target, a manifest field, or a change to exit codes is worth an issue first, so the shape can be agreed before the code.
- Do not paste tokens, passwords, Steam Guard codes, or real `secrets.json` / `config.vdf` contents into an issue, a pull request, or a log. `buildport doctor` and the app log are redacted, but text you paste yourself is not.

## What you need

- [.NET SDK 8.0](https://dotnet.microsoft.com/download/dotnet/8.0)
- Git
- Windows, to run the desktop app and the Windows-only store tools (bstool, buildtool, and the steamcmd zip install)

```bash
dotnet build BuildPort.sln --configuration Release
dotnet test BuildPort.sln --configuration Release
```

Warnings are errors. Nullable reference types are on. There is one test project, `tests/BuildPort.Core.Tests`. It references the core, the CLI and the GUI, and CI runs it on Windows and Linux.

## Pull requests

1. Fork the repository and branch from `main`.
2. Keep the change focused. The GUI does not grow its own publishing logic: it calls `BuildPort.Core`, the same code the CLI uses.
3. GUI strings live in `src/BuildPort.Gui/UiText.cs` and `src/BuildPort.Gui/Captions.cs`. Add both the English and the Russian text. The language switch updates the open window; it does not need a restart.
4. Do not commit vendor binaries (`steamcmd`, `bstool`, `buildtool`), keystores, `.env` files, or real credentials. `.gitignore` is anchored so that `src/BuildPort.Core/Secrets/` and the Artifacts namespace stay tracked. Do not replace those anchored rules with a broad `secrets/` or `artifacts/` pattern.
5. User-visible changes get a section at the top of [public/CHANGELOG.md](public/CHANGELOG.md). The release notes are that section.
6. Bump `<Version>` in [Directory.Build.props](Directory.Build.props) in the same change, following [docs/versioning.md](docs/versioning.md). While the version is `0.x.y`, a breaking change bumps **minor**. A feature bumps minor. A fix, docs change, or chore bumps patch. One change, one bump, by the largest part it contains.
7. Use a [Conventional Commit](https://www.conventionalcommits.org/) subject: `feat:`, `fix:`, `docs:`, `test:`, `chore:`, `ci:`, and so on.

The maintainer reviews and merges into `main`. A merge to `main` does not publish a build. A build is published by tagging `v` plus the version in `Directory.Build.props`. See [docs/releasing.md](docs/releasing.md).

## CI

`.github/workflows/ci.yml` builds and tests on `windows-latest` and `ubuntu-latest`, and runs Gitleaks over the git history. The Gitleaks archive is checked against a SHA-256 pinned in the workflow. Actions are pinned to a commit. The workflow has `contents: read` and does not receive repository secrets.

`.github/workflows/release.yml` runs on version tags and on manual dispatch. It is the only workflow that uses the `RELEASES_TOKEN` secret. Do not switch it to `pull_request_target`, and do not pass that secret into the CI workflow. A pull request from a fork must not be able to read it.
