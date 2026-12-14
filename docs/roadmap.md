# What works, what doesn't yet

Honest status. Everything listed as working is covered by tests and has been run end to end.

## Working

- Release manifest: loading, full validation (all errors reported at once), rejection of raw secrets
  written into the manifest.
- Secrets: OS keystore per platform, environment override for CI, redaction of every value out of
  all output including command text.
- Artifacts: directory, file, and zip packed once and shared by every target that needs it.
- Build validation: Unity layout rules plus declarative forbidden/required globs and pinned SDK hashes.
- Targets: `sftp` (atomic replace), `yandex-disk`, `google-drive`, `exec`.
- Pipeline: preflight everything first, continue-on-error while publishing, partial-release report,
  `--retry-failed`, distinct exit codes.
- Targets: `steam`, `vk`, `rtgames` (see below).
- CLI: `publish`, `validate`, `login`, `secret`, `doctor`, `tools`.
- Desktop app: Steam, VK Play and RTGames tabs, plus one-click vendor-tool install, over the same core.

## Not verified against live stores yet

- **`steam`, `vk` and `rtgames` targets** are implemented and tested against vendor output captured
  from real runs, but none has pushed a build to a real store through BuildPort yet. In particular the
  steamcmd success line carrying the BuildID was not present in any captured log - success is decided
  by the exit code and the absence of `ERROR!` lines, so a successful upload is still recognised even
  if that line reads differently. Whether steamcmd accepts a password on redirected stdin is unverified;
  logging in with a cached steamcmd session (no password in the manifest) is the tested path.

## Known limitations

- **`steamcmd` cannot be auto-installed on Linux or macOS.** Valve ships a `tar.gz` there, and the
  BCL has no tar reader that can be trusted with executable permissions and symlinks. Windows (zip)
  works; elsewhere, install it yourself and set `steamcmd_path` on the steam target.
- **`buildtool` and `bstool` are auto-installed on Windows only.** Both are zip downloads
  (the RTGames CDN and VK Play's guptools archive). Neither has a Linux or macOS build.
  Off Windows, set `buildtool_path` or `bstool_path`.
- **`--dry-run` still packages zip artifacts.** Validation needs the file to exist. For a
  multi-gigabyte build this makes a dry run far slower than it should be.
- **`GoogleDriveTarget`'s upload path is untested.** It constructs its `DriveService` inline rather
  than through an injectable factory, so the success path cannot be covered without network access.
  `YandexDiskTarget` takes an `HttpClient` and is fully covered.
- **Unity layout checks only apply when the build root contains an `.exe`.** A Linux Unity build has
  an extension-less executable, and guessing which file that is would cause false failures. Such
  builds skip the layout checks, and say so in the report.
