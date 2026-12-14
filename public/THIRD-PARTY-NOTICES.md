# Third-party notices

BuildPort is MIT-licensed. The executables also include the libraries below.
License expressions were taken from the NuGet package metadata for the versions
pinned in the project on 2026-12-14. Test-only packages are not shipped.

None of these packages declares a GPL, AGPL or other copyleft license.

## Shipped in the desktop app and the CLI

| Package | Version | License |
|---|---|---|
| Avalonia | 12.1.3 | MIT |
| Avalonia.Desktop | 12.1.3 | MIT |
| Avalonia.Fonts.Inter | 12.1.3 | MIT |
| Avalonia.Themes.Fluent | 12.1.3 | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Google.Apis | 1.76.0 | Apache-2.0 |
| Google.Apis.Auth | 1.76.0 | Apache-2.0 |
| Google.Apis.Core | 1.76.0 | Apache-2.0 |
| Google.Apis.Drive.v3 | 1.76.0.4261 | Apache-2.0 |
| Newtonsoft.Json | 13.0.4 | MIT |
| SSH.NET | 2026.0.0 | MIT |
| BouncyCastle.Cryptography | 2.7.0 | MIT |
| System.CommandLine | 2.0.12 | MIT |
| System.Security.Cryptography.ProtectedData | 10.0.12 | MIT |
| YamlDotNet | 18.1.0 | MIT |

Avalonia brings SkiaSharp 3.119.4, HarfBuzzSharp 8.3.1.3, MicroCom.Runtime 0.11.6,
Tmds.DBus.Protocol 0.94.1 and the matching native-asset packages. Each of those
NuGet packages declares the MIT license.

`Avalonia.Fonts.Inter` is published as MIT. The Inter typeface it embeds is the
[Inter](https://github.com/rsms/inter) font, whose upstream license is the
SIL Open Font License 1.1. That license allows bundling the font with software.

Google.Apis, Google.Apis.Auth, Google.Apis.Core and Google.Apis.Drive.v3 are
Copyright Google LLC and used under the Apache License 2.0:
<https://www.apache.org/licenses/LICENSE-2.0>

## Used only to build and test

| Package | Version | License |
|---|---|---|
| Microsoft.NET.Test.Sdk | 18.10.1 | MIT |
| xunit | 2.9.3 | Apache-2.0 |
| xunit.runner.visualstudio | 4.0.0 | Apache-2.0 |

## Tools BuildPort downloads and does not ship

`steamcmd` (Valve), `bstool` (VK Play) and `buildtool` (RTGames) are not copied
into this repository or into the release archives. BuildPort downloads them from
the vendor URLs in `src/BuildPort.Core/Tools/ToolRegistry.cs`, or uses a path you
set. Their licenses and store terms stay with those vendors.
