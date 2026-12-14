# Changelog

All notable changes to BuildPort. Versions follow [Semantic Versioning](https://semver.org).

## [0.2.2] - 2026-12-15

### Changed

- First tagged build under the MIT License. The source moved to MIT in 0.2.1.
  Binaries released as 0.1.0 and 0.2.0 stay under the license that shipped inside those archives.
- A release tag must be named `vMAJOR.MINOR.PATCH`. Publishing waits for approval in the `release` environment.
- GitHub Actions are pinned to a commit. The Gitleaks download is checked against a SHA-256.
- The secret scanner ignores the synthetic fixture values, not the whole test files.

## [0.2.1] - 2026-12-14

### Changed

- Source code, and binaries from this version on, are under the MIT License.
  Binaries released as 0.1.0 and 0.2.0 stay under the license that shipped inside those archives.

## [0.2.0] - 2026-11-20

### Added

- Per-target Steam upload profiles.

### Fixed

- Unity builds no longer fail validation because of a leftover `steam_appid.txt`.

## [0.1.0] - 2026-10-25

First public release.

### Added

- Desktop app for Windows with Steam, VK Play and RTGames tabs, shared version, game name and build
  description, and **Upload all** to publish to every enabled store at once.
- One-click install of steamcmd, bstool and buildtool from their official sources.
- Steam branch management and Steam Guard code prompt.
- English and Russian interface.
- `buildport` CLI for Windows and Linux: `publish` (with `--dry-run` and `--retry-failed`), `validate`,
  `login`, `secret`, `doctor`, `tools`.
- Release manifest targets: `steam`, `vk`, `rtgames`, `sftp`, `yandex-disk`, `google-drive`, `exec`.
- Secrets in the OS key store (DPAPI, Keychain, secret-tool) or environment variables, redacted from
  every log line and report.
