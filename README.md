# SkyCD.Plugin.InternetSource.Smb

Adds **SMB network share** internet sources to SkyCD 3.0.

Install **SMB Internet Source** from **Options → Plugins → Browse** and restart SkyCD.

The plugin uses the Windows redirector on Windows and SMBLibrary over SMB 2/3 on Linux and
macOS. Enter a share name and credentials in the Internet source dialog. On Linux and macOS
guest connections require server support, and directory reparse points are skipped to avoid
recursive scan cycles. This is a read-only source.

[SMBLibrary license and corresponding source](https://github.com/SkyCD/SkyCD.Plugin.InternetSource.Smb/tree/main/THIRD-PARTY-LICENSES/SMBLibrary-LGPL-3.0-or-later).

To build, install the .NET 10 SDK and configure the SkyCD GitHub Packages source with a
credential that has `read:packages` access.

The project and its assets live under `src/SkyCD.Plugin.InternetSource.Smb/`.

```sh
dotnet restore src/SkyCD.Plugin.InternetSource.Smb/SkyCD.Plugin.InternetSource.Smb.csproj --locked-mode
dotnet pack src/SkyCD.Plugin.InternetSource.Smb/SkyCD.Plugin.InternetSource.Smb.csproj -c Release --no-restore
```

## Standalone tests

~~~sh
dotnet test tests/SkyCD.Plugin.InternetSource.Smb.Tests/SkyCD.Plugin.InternetSource.Smb.Tests.csproj -c Release
~~~

The live SMB test can run against an SMB 2/3 server. Set `SKYCD_TEST_SMB_HOST` to its hostname
and expose a share named `fixture` on port 445. Give user `catalog-test` with password
`fixture-password` read access, and create `nested/example.txt` containing exactly `skycd`.
Use a dedicated test server for these fixture credentials.

## Host integration tests

The **SkyCD host integration** workflow runs on pull requests and can also be started from the
Actions tab. It builds this checkout and runs the corresponding SkyCD host tests.

To run locally, check out SkyCD beside this repository. From this repository:

```sh
pwsh -File ../SkyCD/tools/scripts/ci/test-standalone-plugin.ps1 -PluginProject src/SkyCD.Plugin.InternetSource.Smb/SkyCD.Plugin.InternetSource.Smb.csproj
```

## Releases

After a version bump merges, tag the commit with the package version prefixed by `v`. GitHub
Actions builds the package, publishes it to GitHub Packages, and attaches it to the GitHub
Release. The Pages workflow regenerates the marketplace manifest and the NuGet registration feed
from published releases.

[Marketplace manifest](https://skycd.github.io/SkyCD.Plugin.InternetSource.Smb/plugins.json) · [NuGet service index](https://skycd.github.io/SkyCD.Plugin.InternetSource.Smb/index.json)
