[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Plugin.InternetSource.Smb?style=flat-square)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/SkyCD/SkyCD.Plugin.InternetSource.Smb?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.InternetSource.Smb/releases)
[![Build status](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Plugin.InternetSource.Smb/plugin-tests.yml?branch=main&style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.InternetSource.Smb/actions/workflows/plugin-tests.yml?branch=main)
[![Downloads](https://img.shields.io/github/downloads/SkyCD/SkyCD.Plugin.InternetSource.Smb/total?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.InternetSource.Smb/releases)
[![SkyCD v3.0+](https://img.shields.io/badge/SkyCD-v3.0%2B-blue?style=flat-square)](https://github.com/SkyCD/SkyCD/releases)

# SMB Internet Source

SMB is the file-sharing protocol behind [Windows](https://www.microsoft.com/en-us/windows) file
sharing and most network storage devices, so this plugin lets SkyCD read folders shared by other
computers, servers, and network-attached storage. The shared folder appears in your catalog like
any other folder, with an entry for each file it holds: name, size, and last modification date.
Nothing is copied first, and the source is read-only; you can copy individual files out to your
computer when you need them.

## Installation

### From the SkyCD marketplace (recommended)

1. Open SkyCD and go to **Options → Plugins**.
2. Search for "SMB Internet Source" in the marketplace and choose **Install**.
3. SkyCD activates the plugin; restart is not required.

### Manual installation

1. Download the latest `SkyCD.Plugin.InternetSource.Smb.*.nupkg` from the
   [releases page](https://github.com/SkyCD/SkyCD.Plugin.InternetSource.Smb/releases).
2. A `.nupkg` file is a ZIP archive: extract it and copy the plugin files into a new folder
   under your SkyCD plugin folder (set under **Options → Plugins → Plugin folder**).
3. In **Options → Plugins**, rescan the plugin folder if SkyCD does not pick the plugin up.

## Usage

1. In the SkyCD main window, click **Add** on the toolbar to open the **Add To List** dialog and
   choose **From Internet**.
2. Pick **SMB Internet Source** from the source list.
3. Fill in the setup fields:
   - **Host**: the server name or address of the computer sharing the folder, for example
     `files.example.com`.
   - **Port**: pre-filled with `445`, the standard SMB port. The plugin supports only this port.
   - **Share and folder**: the folder to catalog, for example `/docs`. The first segment names
     the share; the rest is the path inside it.
   - **Domain**, **Username**, **Password**: the account to sign in with. Leave **Domain** empty
     unless your server needs it.
   - **Anonymous**: tick to connect without a user name and password; the share must allow
     guest access. On Windows, an anonymous session uses your current logon when the server
     permits it.
4. Optionally tick **Sync automatically** so SkyCD re-reads the folder on refresh. Files that
   were removed from the share then drop out of the catalog folder as well.
5. Confirm. SkyCD connects to the server, reads the folder, and creates a catalog folder whose
   entries mirror the files in it.

You can also drag an `smb://server/share/folder` address onto the SkyCD window; the same setup
form opens.

## What this plugin supports

- Scans the chosen folder and all of its subfolders and adds one catalog entry per file.
- Each entry keeps its name, size, last modification date, and its path inside the source folder.
- On Windows the share is read through the operating system's built-in file-sharing support. On
  Linux and macOS a managed SMB client ([SMBLibrary](https://github.com/TalAloni/SMBLibrary))
  connects to the server directly.
- Share paths are matched case-insensitively, like Windows shares.

## Not supported

- Read-only: SkyCD cannot write, rename, or delete anything on the share.
- Only port 445; a connection to any other port is rejected.
- On Linux and macOS, directory links in listings are skipped so a recursive scan cannot loop.
- Anonymous access needs a server that accepts guest logins.

If something goes wrong, SkyCD reports it before the folder is created:

- The server cannot be reached: "Could not connect to the SMB server ...". Check the host name
  and your network connection.
- The credentials are wrong: "SMB authentication failed. Check the user name and password."
  Re-enter the user name and password.
- The path does not exist: "The remote directory was not found." Check the share name and path.

## License

[BSD-2-Clause](LICENSE). Bundled dependencies retain their own licenses:

- [SMBLibrary](third-party-licenses/SMBLibrary) (LGPL-3.0-or-later)
- [Vanara.PInvoke.Mpr](third-party-licenses/Vanara.PInvoke.Mpr) (MIT)

## Contributing

- Report bugs and request features through [GitHub Issues](https://github.com/SkyCD/SkyCD.Plugin.InternetSource.Smb/issues).
- To fix a bug or add a feature, fork the repository and open a pull request against `main`.
- Development setup: the current .NET SDK; check out [SkyCD](https://github.com/SkyCD/SkyCD) at
  `main` under `.host/SkyCD` (or point the MSBuild property `SkyCDHostRoot` at that checkout);
  restore requires access to the SkyCD GitHub Packages feed.
- Build and test:

  ```sh
  dotnet build src/SkyCD.Plugin.InternetSource.Smb/SkyCD.Plugin.InternetSource.Smb.csproj -c Release
  dotnet test tests/SkyCD.Plugin.InternetSource.Smb.Tests/SkyCD.Plugin.InternetSource.Smb.Tests.csproj -c Release
  ```

- The regular tests use a fake file system and never touch the network. The optional live test
  runs the managed client against a real SMB server on Linux and macOS: set `SKYCD_TEST_SMB_HOST`
  to its hostname and expose a share named `fixture` on port 445. Give user `catalog-test` with
  password `fixture-password` read access, and create `nested/example.txt` containing exactly
  `skycd`. Use a dedicated test server for these fixture credentials.
- After a version bump merges, tag the commit with the package version prefixed by `v`. GitHub
  Actions builds the package, publishes it to GitHub Packages, and attaches it to the GitHub
  Release. The Pages workflow regenerates the marketplace manifest and the NuGet registration feed
  from published releases:
  [marketplace manifest](https://skycd.github.io/SkyCD.Plugin.InternetSource.Smb/plugins.json) ·
  [NuGet service index](https://skycd.github.io/SkyCD.Plugin.InternetSource.Smb/index.json).

On Linux and macOS it bundles
[SMBLibrary](https://github.com/TalAloni/SMBLibrary), which is licensed LGPL-3.0-or-later; its
license and corresponding source are in
[third-party-licenses/SMBLibrary](third-party-licenses/SMBLibrary).
On Windows it uses the Vanara.PInvoke.Mpr package (MIT); its license text ships in the plugin
package and under `third-party-licenses/Vanara.PInvoke.Mpr`.