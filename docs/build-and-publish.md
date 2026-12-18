# Building and publishing

There are two ways to get VibeClone from its code:

| | [Without updates](#build-without-updates) | [With updates](#build-with-updates) |
|---|---|---|
| You get | A single file (Windows) or an application (macOS) | An installer |
| New versions | Build again and replace the old one | Installed automatically, from a folder, GitHub or Forgejo |
| Systems | Windows, macOS | Windows, macOS (not tested on a Mac yet) |

Both need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build, and [rclone](https://rclone.org/install/) on the computers that use VibeClone.

Jobs and settings are kept apart from the application (`%APPDATA%\VibeClone` on Windows, `~/Library/Application Support/VibeClone` on macOS): changing version does not touch them.

## Build without updates

### Windows

```
dotnet run tools/BuildPortableWindowsApp.cs
```

This creates `artifacts\portable\VibeClone.exe`, a single file to put and start anywhere.

### macOS

```
dotnet run tools/BuildLocalMacApp.cs
```

This creates `artifacts/mac/VibeClone.app`, to drag to Applications. Build it on the Mac that will use it: another one would block it.

### Change version

Run `git pull`, build again and replace the old application.

## Build with updates

You publish each version in a folder, for example on your local network, on GitHub or on your own Forgejo server. Installed copies look for their updates in the same place, so **keep the same one every time**.

### 1. Install the packaging tool (once)

```powershell
dotnet tool install -g vpk --version 1.2.161
```

Its version must be the one of the `Velopack` package in `src/VibeClone/VibeClone.csproj`. Update both together.

### 2. Publish

Run `dotnet test` first, then give the place to publish to: a folder, or a repository on GitHub or Forgejo.

**In a folder**: any local or network folder, without an account.

```powershell
dotnet run tools/Publish.cs -- --upload \\nas\share\vibeclone
```

Use a `\\server\share` path rather than a drive letter. Only let people you trust write to it: what is published there gets installed on every computer that uses it.

**On GitHub**: the repository must be public. Push your commits first.

```powershell
$env:GITHUB_TOKEN = '...'
dotnet run tools/Publish.cs -- --upload https://github.com/ncmtl/vibeclone
```

To get the token: on GitHub, Settings › Developer settings › Fine-grained tokens, for this repository only, with **Contents: Read and write**.

**On Forgejo** (or Gitea): people must be able to open the repository without signing in.

```powershell
$env:FORGEJO_TOKEN = '...'
dotnet run tools/Publish.cs -- --upload https://git.example.org/owner/repository
```

To get the token: on Forgejo, Settings › Applications, with the **write:repository** permission.

**For Windows and macOS**: the tool builds for the system it runs on. Publish from Windows first, then run it on a Mac with the same code and the same version number. Its files are added to the same release:

```
git fetch --tags
git checkout v1.2.0
dotnet run tools/Publish.cs -- --upload https://github.com/ncmtl/vibeclone --version 1.2.0
```

To publish on someone else's GitHub repository, that person must add you as a collaborator.

### 3. Install (once on each computer)

**Windows**: run `VibeClone-win-Setup.exe` from the folder or the release page. No administrator rights are needed. Windows may warn that the installer is not signed: *More info* › *Run anyway*.

**macOS**: open the `.pkg` file. The application is not signed with an Apple account, so macOS blocks it on first start when it was downloaded: allow it in System Settings › Privacy & Security › *Open Anyway*.

### 4. Change version

Publish again, as in step 2. Installed copies download the new version when they start and install it when they close. This can be turned off in Settings › Updates.

After adding a package or updating Avalonia, SkiaSharp or .NET, update `THIRD-PARTY-NOTICES.txt`: it is shipped with the application, which must carry the licenses of what it contains.

### Version number

The tool adds one to the last published version. To choose:

| Option | 1.1.4 becomes |
|---|---|
| *(none)* | 1.1.5 |
| `--bump minor` | 1.2.0 |
| `--bump major` | 2.0.0 |
| `--version 1.3.0` | 1.3.0 (needed for a very first release) |

Without `--upload`, nothing is published: the files stay in `artifacts\releases`, to try them, and that build never looks for updates. `--help` lists all the options.

### If something goes wrong

| Problem | Solution |
|---|---|
| *No published version found* | First release: give its number with `--version`. Otherwise, check the address |
| The release or tag already exists | Publish a higher `--version` |
| A Mac does not get the updates | Each system has its own packages: publish that version from a Mac too |
| A copy does not find the updates | Check that its computer can open the folder or the release page, without signing in. If you changed the address, run the new installer once |
| An installation or update fails | On Windows, see `%LOCALAPPDATA%\VibeClone\velopack.log` |
