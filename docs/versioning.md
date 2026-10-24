# Versioning

BuildPort follows [Semantic Versioning](https://semver.org): `MAJOR.MINOR.PATCH`.

The version lives in one place, `<Version>` in [Directory.Build.props](../Directory.Build.props).
The CLI and the desktop app both take it from there; the desktop app shows it in the top-right
corner of the window.

## Every commit bumps the version

Each commit to `main` changes the version, and the bump is part of that same commit, not a
separate one. Pick the part to bump from the commit type (Conventional Commits):

| Change | Commit types | Bump | Example |
|---|---|---|---|
| Breaking change: an existing manifest, CLI command or flag, exit code, or saved setting stops working as before | any type with `!`, or a `BREAKING CHANGE:` footer | **MAJOR** | `1.4.2` → `2.0.0` |
| New capability that keeps everything existing working: a target, a command, a GUI feature, a manifest field | `feat` | **MINOR** | `1.4.2` → `1.5.0` |
| Everything else: bug fixes and changes users don't see | `fix`, `perf`, `refactor`, `docs`, `test`, `chore`, `build`, `ci` | **PATCH** | `1.4.2` → `1.4.3` |

Rules:

- Bumping a part resets the parts to its right to zero.
- One commit, one bump, by the largest change it contains: a commit with a fix and a feature bumps
  MINOR only.
- Never reuse or lower a version.
- While the version is `0.x.y` the public surface is not stable yet: a breaking change bumps
  **MINOR** instead of MAJOR (`0.4.2` → `0.5.0`). `1.0.0` is set by hand when the project is
  declared stable.
