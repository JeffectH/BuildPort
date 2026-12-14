# Security policy

## Reporting a vulnerability

Report a vulnerability privately through
[GitHub Security Advisories](https://github.com/JeffectH/BuildPort/security/advisories/new)
on **JeffectH/BuildPort**.

Do not open a public issue, and do not include live tokens, passwords, Steam Guard codes, or a real keystore file in the report. Describe where the value appears and how to reproduce it. If a proof requires a secret, use a placeholder and say what the real value would be.

BuildPort is maintained by one person. There is no bug bounty and no response-time guarantee. You will get an acknowledgement when the report is seen, and a fix will be released when there is one.

The download repository [JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases) has no source. Report defects in the program against this repository.

## What is in scope

- Secret handling in BuildPort: the manifest, the OS keystore, environment variables, logs, command echoes, and the release report.
- The CLI, the desktop app, and the core they share.
- The release workflow, including use of `RELEASES_TOKEN`.
- Unexpected execution of repository content during `publish` or `exec` when the manifest is the attacker's input and the operator did not intend that command.

## What is already known

These are product limitations, documented in the README and in [docs/roadmap.md](docs/roadmap.md). A report that only restates them will be closed as a known limitation. A report that shows BuildPort making one of them worse is in scope.

- VK Play's `bstool.exe` receives its token as a command-line argument. The process list and bstool's own log can show it. BuildPort strips the token from its own output and cannot change bstool.
- steamcmd, bstool and buildtool are third-party programs. Vulnerabilities in those programs belong to their publishers.
- Steam, VK Play and RTGames uploads have not been run against live stores through BuildPort yet.
- The published executables are not code-signed.

## Supported versions

| Version | Receives fixes |
|---|---|
| 0.2.x source on `main` | yes |
| 0.1.0 and 0.2.0 binaries | no, except a serious secret-disclosure bug |

The project is still `0.x`. A fix ships as a new patch or minor version under [docs/versioning.md](docs/versioning.md). Old release archives are not rebuilt, and their license is not changed.

## CI secrets

`RELEASES_TOKEN` is a fine-grained personal access token whose repository access is only `JeffectH/BuildPort-releases`, with Contents read and write. The Release workflow reads it on tag pushes and `workflow_dispatch`. The CI workflow does not. Pull requests, including those from forks, do not run the Release workflow and do not receive the token.

If you believe a workflow change would expose that token to a fork, report it privately.
