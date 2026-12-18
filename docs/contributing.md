# Contributing

Read [Architecture](architecture.md) first for an overview of the code.

## Commands

```
dotnet build
dotnet test
dotnet run --project src/VibeClone
```

`dotnet run`, like F5 in VS Code, uses a **simulated rclone**: nothing is read or copied, and an amber note says so in the application. Jobs are kept in a separate folder, `VibeClone-Dev`, so your real jobs are safe.

To use the real rclone with the same development jobs, choose "VibeClone (real rclone)" in VS Code, or:

```
dotnet run --project src/VibeClone --launch-profile "VibeClone (real rclone)"
```

These development profiles use a Windows path. On a Mac, set the variables yourself:

```bash
VIBECLONE_RCLONE=mock VIBECLONE_DATA_DIR=~/VibeClone-Dev dotnet run --project src/VibeClone --no-launch-profile
```

| Environment variable | Effect |
|---|---|
| `VIBECLONE_RCLONE=mock` | Uses the simulated rclone |
| `VIBECLONE_DATA_DIR` | Folder of the jobs, settings and logs |
| `VIBECLONE_TEST_RCLONE` | Path of the rclone used by the tests (otherwise the `PATH`) |

## Code

- **Code in English**: identifiers, comments, test names, documentation.
- **User interface in English and French.** The texts are in `Localization/Strings.resx` (English) and `Strings.fr.resx`, with the same keys. In the code: `Strings.Settings_Title`. In a `.axaml`: `{x:Static l:Strings.Settings_Title}`, with `xmlns:l="using:VibeClone.Localization"`. Write whole sentences with `{0}`, not pieces put together, and use `Plural.Format` for a number. `VibeClone.Rclone.Cli` and `VibeClone.Rclone.Mock` have their own files. Read a text when it is shown: never keep it in a `const` or a `static readonly` field. The tests run in French.
- **No MVVM**: WinForms style. Controls are named with `x:Name` in the `.axaml`, events are handled in the `.axaml.cs` (`Click="btnXxx_Click"`). No ViewModels, no data binding, no CommunityToolkit or ReactiveUI.
- **Little logic in code-behind**: it reads and writes controls and forwards events. Logic goes in `Services/`, or in plain classes next to the view that uses them (`CompareSort.cs`), where it can be tested.
- **A view notifies its parent with `IObservable<T>`, not C# events.** It keeps a private `Subject<T>` (`Unit` when there is no value). The parent subscribes in its constructor, before loading data: `ctlChild.Something.Subscribe(ctlChild_Something)`. Events of Avalonia controls stay XAML event handlers.
- **Names**: private fields in `_camelCase`, static ones included; constants in `PascalCase`; controls with a prefix (`btn`, `txt`, `lbl`, `lst`, `chk`, `ctl`); views with the `View` suffix.
- **Comments explain why.** A choice that spans several classes goes in [Design decisions](architecture.md#design-decisions).

## Files

Namespaces follow the folders (`VibeClone.Views.Main.JobDetail`). In a `.axaml`, the prefix is `local:` for the current namespace, otherwise the folder name (`main:`, `jobDetail:`).

**`Services/`**: one folder per service (`Jobs/`, `Settings/`), with the classes it reads, writes or returns. No shared `Models/` folder.

**`Views/`**: `MainWindow` at the root, then folders that follow the nesting of the screens (`Main/JobDetail/Compare/`).

- A control gets its own folder only if it has child controls or several classes of its own. Otherwise it is a file in its parent's folder.
- A class used by one control goes next to it. A class shared by several goes in the folder of their area.
- Several non-visual classes with the same role get a subfolder (`Main/Run/`, `Main/Messages/`).
- Dialogs go in `Dialogs/`. Generic controls reused in several places go in `Controls/`, to create when there is one.

**Business objects know nothing about the screens**: no display text, no state such as expanded or selected. When a view needs both, it wraps the business object in a class of its own, in `Views/`.

## Tests

- **Every change to logic comes with tests**: normal cases, edge cases, errors. Run `dotnet test` before considering a change done.
- Test folders mirror the code: `src/VibeClone/Views/Main/JobDisplay.cs` is tested by `tests/VibeClone.Tests/Views/Main/JobDisplayTests.cs`. Each rclone library has its own test project.
- A test class that grows too big is split by feature, with the common part in an abstract base class (`CompareViewTestBase`, `CompareViewSortTests`).
- Tests that write files use a temporary folder, never real ones.
- **Views** are tested without a screen with `[AvaloniaFact]`: show the view in a `Window`, find controls with `FindControl`, use the keyboard and focus for real. `FakeRclone` and `FakeAppUpdater` stand in for rclone and the updates.
- **rclone**: the tests of `VibeClone.Rclone.Cli` use a fake launcher, `FakeRcloneProcessRunner`. Only `RcloneProcessTests` start processes.

After changing anything that reads or imitates rclone's output, also run the tests against the real rclone. They are skipped when it is not found:

```
dotnet test --filter Category=RealRclone
```

## Tools

The programs in `tools/` are single C# files, started with `dotnet run tools/<name>.cs`.

| Tool | Role |
|---|---|
| `BuildPortableWindowsApp.cs`, `BuildLocalMacApp.cs` | Build the application for yourself, without updates |
| `Publish.cs` | Publish a version with an installer and updates |
| `NewAppIcon.cs` | Draw the icons. Change the drawing there, not the image files |

See [Building and publishing](build-and-publish.md).
