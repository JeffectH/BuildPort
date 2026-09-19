# Vendor tools: what BuildPort drives and how

Reverse-engineered from three working uploaders. BuildPort ships none of these binaries.

## steamcmd (Valve)

```
steamcmd.exe +login <username> [<password>] +run_app_build <path-to.vdf> +quit
```

- Working directory **must** be the folder containing `steamcmd.exe`; it resolves its own DLLs relative to it.
- Redirect stdin/stdout/stderr. Steam Guard is detected by matching the lowercased output line against
  `steam guard|guard code|authentication code|auth code`; the code is written to stdin followed by a newline.
- Once matched, stop matching for the rest of the run - the phrase recurs in later output.
- A stale `steamcmd` process holding the same executable path blocks the next run. Kill processes named
  `steamcmd` whose full executable path equals the one about to be launched.
- Exit code 0 means success. A non-zero exit right after login usually means the Steam Guard prompt timed out.

### VDF generation

The app build script is a VDF document. The existing tool patches an existing file; BuildPort generates it.

- `"AppID" "<id>"`, `"Desc" "<text>"`, `"ContentRoot" "<path>"`, `"BuildOutput" "<path>"`, `"SetLive" "<branch>"`.
- `"Depots" { "<depotId>" { "FileMapping" { "LocalPath" "*" "DepotPath" "." "Recursive" "1" } } }`.
- Quotes inside a value are escaped as `\"`.
- `SetLive` empty means the build uploads but is not set live on any branch.
- Write the generated script to a temp file and delete it after the process exits.

## buildtool.exe (RTGames / partner.igrovoy.rt.ru)

```
buildtool.exe --src "<build folder>" --build "<artifacts folder>" --token "<token>" --locale russian --log verbose
```

- Working directory must be the folder containing `buildtool.exe`.
- **Exit code is not enough.** Success is `[INFO] Build upload: PASSED` in the output; failure is
  `[INFO] Build upload: FAILED`. Parse the output, then cross-check the exit code.
- The artifacts folder must live outside the build folder, and is created if missing.
- Self-update: the output may contain `Download new version of Buildtool from the link: <https url>`.
  The host of that URL must equal the host of `updateUrl` in `buildtool.ini` before anything is downloaded.
  The official config points at `https://cdn.igrovoy.rt.ru/public/downloads/buildtool/windows`.
- A valid update archive contains exactly one `buildtool.exe` plus `bt-utils.dll`.
- `--abort` exists but is only for cancelling an interrupted server-side upload. Never run it automatically.

## bstool.exe (VK Play / GameCenter)

```
bstool.exe <assembly folder>\ -src=<build folder>\ -token=<token> -skipselfupdate -skipuseractionurl
```

- Working directory is the assembly folder. **Both paths need a trailing separator** - that is how the
  vendor GUI passes them.
- The assembly folder holds `build.ini`, which carries `GameId`, `GameTitle`, `DistribName` and
  compression settings. BuildPort reads it for preflight and never writes the token into it.
- A full assembly run takes 15-50 minutes on a multi-gigabyte build. Do not impose a short timeout.
- **The token is passed as a command-line argument.** It is therefore visible to any user on the machine
  through the process list, and the vendor writes the full command line into its own `main.log`.
  BuildPort cannot fix this; it must not add leaks of its own and should warn about it.
