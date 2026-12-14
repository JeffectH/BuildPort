## What changed

<!-- One or two sentences. Link the issue if there is one. -->

## How it was tested

- [ ] `dotnet test BuildPort.sln --configuration Release`
- [ ] CLI or GUI checked, if the change is user-visible

## Checklist

- [ ] No tokens, passwords, keystores, or vendor binaries (`steamcmd`, `bstool`, `buildtool`)
- [ ] `<Version>` in `Directory.Build.props` bumped per `docs/versioning.md`
- [ ] User-visible changes have a section in `public/CHANGELOG.md`
- [ ] New GUI strings exist in English and Russian (`UiText.cs`, `Captions.cs`)
- [ ] `public/` updated here, not by editing BuildPort-releases directly
