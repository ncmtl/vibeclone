# VibeClone

<img src="docs/vibeclone-icon.png" alt="VibeClone icon" width="96">

A desktop backup application for macOS and Windows: choose a source and a destination, preview what will change, then run the backup. The copying is done by [rclone](https://rclone.org/). The user interface is in English and French.

<p>
  <a href="docs/screenshot-preview.png"><img src="docs/screenshot-preview.png" width="400" alt="The preview of a Mirror job: 18 files to copy to the destination, 2 to delete from it"></a>
  <a href="docs/screenshot-configuration.png"><img src="docs/screenshot-configuration.png" width="400" alt="The configuration of a job: source, destination, mode, exclusions and the rclone command it runs"></a>
</p>

> [!WARNING]
> VibeClone can delete files: in Mirror and Two-way modes, files are deleted to match the other side. **Try it on test folders first, and keep another copy of your important data.** Always look at the preview before a run.
>
> It has not been tested on a Mac yet.

## Quick start

### 1. Install the tools

| Tool | Check in a new terminal |
|---|---|
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (the SDK, not only the runtime) | `dotnet --version` shows `10.` or later |
| [rclone](https://rclone.org/install/) | `rclone version` shows `1.66` or later |
| [Git](https://git-scm.com/downloads) | `git --version` |

On a Mac, choose **Arm64** for Apple Silicon (M1 and later), **x64** (or AMD64) for Intel.

### 2. Get the code

```
git clone https://github.com/ncmtl/vibeclone.git
cd vibeclone
```

### 3. Build the application

**macOS**: creates `VibeClone.app` and shows it in the Finder. Drag it to Applications, then open it.

```
dotnet run tools/BuildLocalMacApp.cs
```

**Windows**: creates `artifacts\portable\VibeClone.exe`, a single file to put and start anywhere.

```
dotnet run tools/BuildPortableWindowsApp.cs
```

### 4. Run a first backup

Use two test folders, with a few files in the first one.

1. Create a job: click **+ New**.
2. Choose the **Source** and **Destination** folders with the 📁 buttons, and keep the **Copy** mode.
3. Click **Preview** to see what would be copied. Nothing is changed at this point.
4. Click **▶ Run** to run the backup. The **Runs** tab then shows its log.

The modes:

| Mode | What it does |
|---|---|
| **Copy →** | Adds and updates files. Never deletes anything at the destination |
| **Mirror ⇉** | Makes the destination identical to the source: **deletes the extra files at the destination** |
| **Two-way ⇄** | Applies the changes of each side to the other, **deletions included** |

Always look at the preview before running a Mirror or Two-way job.

To go further: [User guide](docs/user-guide.md).

## Update

An application you built yourself never updates itself. Close VibeClone, then in the `vibeclone` folder run `git pull`, build the application again (step 3) and replace the old one.

Your jobs, history and settings are kept: they are in `~/Library/Application Support/VibeClone` (macOS) or `%APPDATA%\VibeClone` (Windows).

## Troubleshooting

**"rclone not found".** VibeClone does not find rclone. If `rclone version` works in a terminal, get its path with `which rclone` (macOS) or `where.exe rclone` (Windows), and set it in **Settings**.

**macOS: a folder cannot be read.** Accept the request when macOS asks for access. Otherwise, allow VibeClone in System Settings > Privacy & Security > Files and Folders (or Full Disk Access), then restart it. macOS may ask again after each new build.

**macOS: the application is blocked.** It only works on the Mac that built it: build it on the Mac where you want to use it.

**The application does not start, or closes at once.** Start it from a terminal to see the error, and send it with your report:

```
/Applications/VibeClone.app/Contents/MacOS/VibeClone
```

## Development

See [Contributing](docs/contributing.md) for the commands and conventions, and [Architecture](docs/architecture.md) for how it works. All the pages are in [docs](docs/README.md).

This is a personal project: pull requests are not accepted, but you are welcome to fork it.

## License

[MIT](LICENSE). The libraries shipped with the application have their own licenses: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
