<div align="center">

<img src="public/images/logo.png" width="96" alt="BuildPort logo">

# BuildPort

**One manifest, one command, every store.**

BuildPort publishes a game build to Steam, VK Play, RTGames, Yandex.Disk, Google Drive and your own
server from a single release manifest — with the version defined in exactly one place and no secret
ever written to disk in the clear.

[![CI](https://img.shields.io/github/actions/workflow/status/JeffectH/BuildPort/ci.yml?style=flat-square&label=CI)](https://github.com/JeffectH/BuildPort/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/JeffectH/BuildPort-releases?style=flat-square&color=ff5a1f)](https://github.com/JeffectH/BuildPort-releases/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/JeffectH/BuildPort-releases/total?style=flat-square&color=ff5a1f)](https://github.com/JeffectH/BuildPort-releases/releases)
![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20Linux%20CLI-333?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-333?style=flat-square)

[**Download**](#download-a-build) · [What it does](#what-it-does) · [Build](#build-from-source) · [Tests](#tests) · [Contributing](#contributing) · [Русский](README.ru.md)

<img src="public/images/steam.png" width="760" alt="BuildPort desktop app, Steam tab">

</div>

> Status: early development. Every target is implemented. The Steam, VK Play and RTGames targets have not yet been run against live stores.

## What it is

BuildPort is a .NET tool for publishing a game build. The same core drives a command-line interface and a Windows desktop app, so a release you can click you can also run in CI.

Ready-made executables are published from **[JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases)**. This repository is the source.

## Why

Most teams end up with one uploader per store. Each has its own window, its own copy of the version
number and its own place to paste a token. The version drifts between them, the tokens end up in plain
text next to the build, and half the pipeline stays manual.

BuildPort replaces that with:

- **One source of truth for the version.** It lives in the manifest and flows into every store's build
  description, every archive name and every path on your server.
- **Secrets that stay out of the repository.** The manifest holds references (`keystore:…`, `env:…`),
  never values. Values live in the OS keystore, or in environment variables for CI.
- **Nothing hidden.** Every target is checked before anything is uploaded, every line of vendor-tool
  output is captured with secrets stripped out, and a partial release is reported as a partial release.

## What it does

- **Steam, VK Play and RTGames** in the desktop app and the CLI. SFTP, Yandex.Disk, Google Drive and an arbitrary command (`exec`) in the CLI.
- **One version, everywhere.** Set it once in the manifest.
- **Check, then upload.** A missing token fails in preflight.
- **Partial releases stay honest.** If one target of several fails, the others still run. The report says what shipped. `--retry-failed` re-runs only what failed.
- **Vendor tools are not bundled.** steamcmd, bstool and buildtool are downloaded from their publishers or pointed at by you. See [docs/vendor-tools.md](docs/vendor-tools.md).
- **Steam Guard.** The desktop app asks for a code when steamcmd needs one.
- **English and Russian UI.**

## Platforms and stores

| Target | Desktop app | CLI | Notes |
|---|:---:|:---:|---|
| Steam | ✓ | ✓ | steamcmd. Steam Guard in the desktop app. |
| VK Play | ✓ | ✓ | bstool. Windows only. |
| RTGames | ✓ | ✓ | buildtool. Windows only. |
| SFTP | | ✓ | atomic replace |
| Yandex.Disk | | ✓ | optional public link |
| Google Drive | | ✓ | upload path is not covered by tests |
| Any command | | ✓ | `exec` target |

Shipped builds:

| | Platform | Where it is built |
|---|---|---|
| Desktop app | Windows x64 | Release workflow, `BuildPort-win-x64.zip` |
| CLI | Windows x64 | Release workflow, `buildport-cli-win-x64.zip` |
| CLI | Linux x64 | Release workflow, `buildport-cli-linux-x64.tar.gz` |

The solution itself builds on Windows and Linux (that is what CI runs). The release workflow does not produce a macOS archive. steamcmd's Linux and macOS installers are `.tar.gz`, which BuildPort does not unpack.

## Screenshots

<table>
  <tr>
    <td><img src="public/images/vk.png" alt="VK Play tab"></td>
    <td><img src="public/images/rt.png" alt="RTGames tab"></td>
  </tr>
  <tr>
    <td><img src="public/images/tools.png" alt="Tools tab"></td>
    <td><img src="public/images/steam-ru.png" alt="Russian interface"></td>
  </tr>
</table>

## Download a build

Each shipped build is a single self-contained executable: no installer and no separate .NET runtime.
Checksums are in `SHA256SUMS.txt` on each [release](https://github.com/JeffectH/BuildPort-releases/releases).

| | Platform | File |
|---|---|---|
| **Desktop app** | Windows 10/11 x64 | [BuildPort-win-x64.zip](https://github.com/JeffectH/BuildPort-releases/releases/latest/download/BuildPort-win-x64.zip) |
| **CLI** | Windows x64 | [buildport-cli-win-x64.zip](https://github.com/JeffectH/BuildPort-releases/releases/latest/download/buildport-cli-win-x64.zip) |
| **CLI** | Linux x64 | [buildport-cli-linux-x64.tar.gz](https://github.com/JeffectH/BuildPort-releases/releases/latest/download/buildport-cli-linux-x64.tar.gz) |

The executables are not code-signed. On Windows, SmartScreen may warn on first launch. Compare the file with `SHA256SUMS.txt` if you want to check it.

Pages, screenshots and issue templates for those downloads live in [public/](public/) and are copied to BuildPort-releases when a version is tagged. How that works: [docs/releasing.md](docs/releasing.md).

## Build from source

Requirements:

- [.NET SDK 8.0](https://dotnet.microsoft.com/download/dotnet/8.0)
- Git
- Windows, if you want to run the desktop app and the Windows-only store tools

```bash
git clone https://github.com/JeffectH/BuildPort.git
cd BuildPort
dotnet build BuildPort.sln --configuration Release
```

The version number is `<Version>` in [Directory.Build.props](Directory.Build.props). Both the CLI and the desktop app read it from there. Rules for changing it: [docs/versioning.md](docs/versioning.md).

## CLI

From a published build, the command is `buildport`. From a source checkout:

```bash
dotnet run --project src/BuildPort.Cli -- publish --manifest release.yaml --dry-run
dotnet run --project src/BuildPort.Cli -- validate
dotnet run --project src/BuildPort.Cli -- doctor
dotnet run --project src/BuildPort.Cli -- tools install
```

The same commands on an installed binary:

```bash
buildport login steam             # store credentials in the OS keystore, once
buildport publish --dry-run       # print the plan and the commands, touch nothing
buildport publish                 # preflight every target, then upload
buildport publish --retry-failed  # re-run only what failed
buildport doctor                  # missing tools, unresolved secrets, plaintext tokens on disk
buildport secret list             # which keys the manifest references; never prints values
```

`login steam` uses the target name. A target with no explicit `name` is named after its `type`.

Exit codes: `0` success, `1` usage or configuration error, `2` partial release, `3` preflight failed and nothing was uploaded.

## Desktop app

```bash
dotnet run --project src/BuildPort.Gui
```

One window: a shared version, game name and build description at the top, and a tab per store.

- **Steam, VK, RT** — build folder, credentials, branch. **Check** verifies, **Upload** publishes, **Upload all** ships to every enabled store. Publishing asks for confirmation first, because a build that reached a store cannot be pulled back.
- **Tools** — installs steamcmd, bstool and buildtool, or points at copies you already have. On Windows all three are zip downloads. steamcmd on Linux and macOS, and bstool and buildtool off Windows, need a path.
- **Settings** — English or Russian, switched immediately.

A Steam Guard code is asked for in a dialog when steamcmd needs it.

## Manifest

The manifest is YAML. It is meant to be committed. Credential fields are pointers, not values. A bare secret is rejected when the file loads.

```yaml
version: "1.4.0"
game: "My Game"
description: "Update build to v{version}"

artifacts:
  steam-win:  { path: "Builds/Windows", type: directory }
  public-zip: { from: steam-win, type: zip, file_name_template: "{game}_{version}.zip" }

targets:
  - type: steam
    artifact: steam-win
    app_id: "480"
    depot_id: "481"
    branch: default
    credentials:
      username: "keystore:buildport/steam/username"
      password: "keystore:buildport/steam/password"

  - type: sftp
    artifact: public-zip
    host: "builds.example.com"
    username: "deploy"
    remote_dir: "/var/www/downloads"
    private_key: "keystore:buildport/server/ssh-key"
```

A longer example, including validation rules, VK Play, Yandex.Disk and a pinned file hash, is [examples/release.yaml](examples/release.yaml). How pointers resolve: [docs/secrets.md](docs/secrets.md).

## Tests

```bash
dotnet test BuildPort.sln --configuration Release
```

There is one test project, `tests/BuildPort.Core.Tests`. It covers the core, the CLI and the desktop app's view models. CI runs that command on `windows-latest` and `ubuntu-latest`.

## Known limitations

Honest detail is in [docs/roadmap.md](docs/roadmap.md). The ones that change how you use the tool:

- **Steam, VK Play and RTGames have not been published to a live store through BuildPort yet.** They are implemented and tested against captured vendor output.
- **VK Play's `bstool.exe` takes its token as a command-line argument.** Any user on the machine can see it in the process list, and bstool writes the command line into its own log. BuildPort cannot fix that. `buildport doctor` reports plaintext tokens it finds on disk.
- **steamcmd is auto-installed from a zip on Windows only.** The Linux and macOS archives are `.tar.gz`. Install those yourself and set `steamcmd_path`.
- **bstool and buildtool are auto-installed on Windows only.**
- **`--dry-run` still packs zip artifacts**, because validation needs the file to exist.
- **The Google Drive upload path is not covered by tests.**
- **Unity layout checks run when the build root contains an `.exe`.** A Linux Unity build has no extension on the executable, so those checks are skipped and the report says so.
- **No rollback.** A build that reached a store stays there. A failed target does not undo the ones that succeeded.

## Design rules

These are constraints, not preferences:

1. **No vendor binaries in this repository.**
2. **Secrets never reach a log.** Every value read from a secret store is registered with a redactor that filters output, including command text and vendor-tool output.
3. **Preflight everything, then upload.**
4. **No rollback is promised, because none is possible.**
5. **The GUI holds no publishing logic.** It calls the same core the CLI does.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Security reports: [SECURITY.md](SECURITY.md).

## License

Source code, and binaries from **0.2.1** onward, are under the [MIT License](LICENSE).

Copyright (c) 2026 Evgeniy Mal'ko.

Binaries released as 0.1.0 and 0.2.0 stay under the license that was inside those archives:
[public/licenses/BuildPort-License-through-0.2.0.md](public/licenses/BuildPort-License-through-0.2.0.md).

steamcmd, bstool and buildtool belong to their publishers. Other libraries are listed in
[public/THIRD-PARTY-NOTICES.md](public/THIRD-PARTY-NOTICES.md).
