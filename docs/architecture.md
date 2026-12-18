# Architecture

VibeClone does not copy files itself. It is a graphical interface on top of [rclone](https://rclone.org/), an external program that it starts for each operation and whose output it reads.

Built with .NET 10 and Avalonia 12 (Fluent2 theme), tested with xUnit v3.

## Projects

| Project | Role | References |
|---|---|---|
| [VibeClone](../src/VibeClone/) | The application: screens, jobs, settings, updates | The three others |
| [VibeClone.Rclone](../src/VibeClone.Rclone/) | The contract: `IRclone` and the data that crosses it | Nothing |
| [VibeClone.Rclone.Cli](../src/VibeClone.Rclone.Cli/) | Drives the real rclone | The contract |
| [VibeClone.Rclone.Mock](../src/VibeClone.Rclone.Mock/) | Simulates rclone: copies nothing | The contract |

The screens only know `IRclone`. `Services/Rclone/RcloneSelector` is the only place that chooses between the real rclone and the simulation.

In the application, `Services/` holds the code without user interface, `Views/` the screens, and `Localization/` their texts in each language.

## From a job to a backup

1. **Job**: `JobDefinition` holds the source, destination, mode and filters. `ToSyncRequest()` turns it into what rclone needs.
2. **Preview**: `IRclone.CompareAsync` lists both sides (`rclone lsjson`) and compares them. The user can change the action of each file.
3. **Run**: `IRclone.RunAsync` receives the list of files to process, the plan, and starts one rclone command per kind of action. Progress comes from rclone's JSON log.
4. **History**: `JobRunner` records the result and writes the log file.

## Data folder

`%APPDATA%\VibeClone` on Windows, `~/Library/Application Support/VibeClone` on macOS, or the folder in the `VIBECLONE_DATA_DIR` environment variable.

| File | Content |
|---|---|
| `jobs.json` | The jobs |
| `runs.json` | Their state and history |
| `settings.json` | The settings |
| `logs/<job>/` | One log file per run (another folder can be set in Settings) |
| `bisync/<job>/` | Working files of rclone bisync, for bidirectional jobs |

## Updates

[Velopack](https://velopack.io/) builds the installer and the update packages. The version and the address where the application looks for updates are set at build time by `tools/Publish.cs`, and read by `UpdateSource`. The address is a GitHub repository, a Forgejo repository or a folder. A build without an address never looks for updates.

Windows, Apple Silicon Macs and Intel Macs each have their own Velopack channel (`win`, `osx-arm64`, `osx-x64`), so the same version can be published for all of them.

## Design decisions

- **Stop and resume, no pause.** "Stop" kills rclone, "Resume" runs only the files left in the plan. Suspending the process was tried and dropped: it relied on an undocumented Windows call.
- **A run follows a plan fixed before it starts** (the preview's, or a comparison made by "Run"): files that appear meanwhile wait for the next run.
- **Bidirectional jobs are left to rclone bisync.** The preview only predicts what it will do, from bisync's own listings, so it is read-only. Keeping our own history and running a plan instead was tried and dropped.
- **Dates one second apart are equal**, in the preview and in the runs (`--modify-window 1s`): copies made by other tools often lose the fraction of a second, and every file looked modified.
- **A new language applies at the next start.** The views read their texts once, when they load: no data binding to refresh them.
- **rclone is not shipped.** The user installs it. It is found with the path set in Settings, then the `PATH`.
