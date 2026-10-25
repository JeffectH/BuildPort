# BuildPort

One manifest, one command, every store.

BuildPort publishes a game build to Steam, VK Play, RTGames, Yandex.Disk, Google Drive and your own
server from a single release manifest — with the version defined in exactly one place and no secret
ever written to disk in the clear.

> Status: early development. Every target is implemented; the store targets have not yet been run against live stores.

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

## How it works

```yaml
version: "1.4.0"
game: "My Game"
description: "Update build to v{version}"

artifacts:
  steam-win:  { path: "Builds/Windows",  type: directory }
  public-zip: { from: steam-win, type: zip, name: "{game}_{version}.zip" }

targets:
  - type: steam
    artifact: steam-win
    app_id: "480"
    depot_id: "481"
    branch: default

  - type: sftp
    artifact: public-zip
    host: "builds.example.com"
    remote_path: "/var/www/downloads/game.zip"
    key: "keystore:buildport/server/ssh-key"
```

```bash
buildport publish --dry-run       # print the exact plan and the exact commands, touch nothing
buildport publish                 # preflight everything, then upload
buildport publish --retry-failed  # re-run only what failed
```

## Desktop app

```bash
dotnet run --project src/BuildPort.Gui
```

<img src="public/images/steam.png" width="760" alt="BuildPort desktop app, Steam tab">

One window: a shared version, game name and build description at the top, and a tab per store.

- **Steam, VK, RT** — build folder, credentials, branch; **Check** verifies, **Upload** publishes,
  **Upload all** ships to every enabled store. Publishing asks for confirmation first, because a build
  that reached a store cannot be pulled back.
- **Tools** — installs steamcmd, bstool and buildtool in one click, or points to existing ones.
- **Settings** — English / Russian interface, switched instantly.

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

A Steam Guard code is asked for in a dialog when steamcmd needs it.

## Design rules

These are constraints, not preferences:

1. **No vendor binaries in this repository.** `steamcmd`, `buildtool.exe` and `bstool.exe` are
   downloaded from their official sources or pointed at by you. See [docs/vendor-tools.md](docs/vendor-tools.md).
2. **Secrets never reach a log.** Every value read from a secret store is registered with a redactor
   that filters all output, including the text of commands and the output of vendor tools.
3. **Preflight everything, then upload.** A missing token must not surface after twenty minutes of
   uploading somewhere else.
4. **No rollback is promised, because none is possible.** A Steam build cannot be un-uploaded. When one
   target of six fails, the other five still run and the report says plainly what shipped and what did not.
5. **The GUI holds no logic.** It calls the same core the CLI does, so anything you can click you can
   also run in CI.

## Known limitation you should know about

VK Play's `bstool.exe` takes its token as a command-line argument. That makes the token visible to any
user on the machine through the process list, and the vendor writes the full command line into its own
log file. BuildPort cannot fix this. It adds no leaks of its own, and `buildport doctor` will tell you
where plaintext tokens are sitting on your disk.

## Versioning

Every commit bumps the version in `Directory.Build.props`. Which part to bump: [docs/versioning.md](docs/versioning.md).

## Releasing

The source stays in this private repository. Builds ship from the public
[JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases), whose page is generated
from [public/](public/). How to cut a release: [docs/releasing.md](docs/releasing.md).

## License

Proprietary, free to use. See [LICENSE](LICENSE).
