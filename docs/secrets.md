# Secrets

A release manifest is committed to your repository, so it never holds a credential. It holds a
*pointer* to one. BuildPort resolves that pointer at publish time and registers whatever it gets with
a redactor, so the value cannot reach a log line, a command echo, or the release report.

## Two kinds of pointer

```yaml
token: "env:BUILDPORT_VK_TOKEN"            # read from an environment variable
private_key: "keystore:buildport/sftp/key" # read from the OS keystore
```

A bare value where a pointer is expected is rejected when the manifest loads, not at upload time.

## Where values actually live

| Platform | Store | Backing |
|---|---|---|
| any | `env` | Environment variables. How CI supplies secrets. |
| Windows | `dpapi` | `%LOCALAPPDATA%\BuildPort\secrets.json`, each value encrypted with DPAPI under your Windows account |
| macOS | `keychain` | Login keychain, service `BuildPort`, via the `security` tool |
| Linux | `secret-tool` | The session keyring, service `buildport`, via `secret-tool` |

The Windows store is bound to one Windows account on one machine — that is the point of DPAPI. Copying
`secrets.json` to another machine gives you a file that cannot be decrypted, and BuildPort says so
rather than silently treating the secret as missing.

## The environment always wins

A `keystore:` pointer is resolved by checking an environment variable **first**, then the keystore.
The variable name is derived from the key: `/`, `-`, `.` and spaces become `_`, and the whole thing is
upper-cased.

```
keystore:buildport/vk/token   ->   BUILDPORT_VK_TOKEN
keystore:buildport/sftp/key   ->   BUILDPORT_SFTP_KEY
```

So one manifest works in both places: on a developer machine the value comes from the OS keystore,
and on a CI runner the same manifest picks up the pipeline secret with no edit.

## What BuildPort cannot protect you from

Some vendor tools take their token as a command-line argument. VK Play's `bstool.exe` is one of them.
Command-line arguments are visible to every user on the machine through the process list, and that
vendor writes the full command line into its own log file. BuildPort strips the token from *its* output,
but it cannot reach into someone else's logger.

Where BuildPort has the choice, it passes secrets through stdin instead — that is why the Linux store
writes to `secret-tool` on stdin rather than as an argument.

Run `buildport doctor` to find plaintext tokens already sitting on your disk.
