# User guide

The names in **bold** are the ones you see on the screen. VibeClone is in English and French: choose the language in **⚙ Settings**. To install it, see the [README](../README.md#quick-start).

- [Create a job](#create-a-job)
- [Choose the mode](#choose-the-mode)
- [Preview](#preview)
- [Run](#run)
- [Exclude files](#exclude-files)
- [Keep deleted and replaced files](#keep-deleted-and-replaced-files)
- [Other options](#other-options)
- [Common questions](#common-questions)

## Create a job

A job is a source, a destination and a way to copy from one to the other.

1. Click **+ New** and give the job a name.
2. In **Configuration**, choose the **Source** and **Destination** with the 📁 buttons.
3. Choose the mode.

Everything is saved as you type. The **⋯** button duplicates or deletes a job. To change the order of the list, drag a job or press `Alt+↑` and `Alt+↓`.

A source or destination can also be a cloud service. Set it up first with `rclone config` in a terminal ([list of services](https://rclone.org/overview/)), then type its name and folder: `mydrive:Backup/Photos`.

## Choose the mode

| Mode | New and changed files | Files deleted from the source |
|---|---|---|
| **Copy →** | Copied to the destination | Kept at the destination |
| **Mirror ⇉** | Copied to the destination | **Deleted from the destination** |
| **Two-way ⇄** | Copied both ways | Deleted from the other side too, and the reverse |

If you are not sure, take **Copy**: it never deletes anything.

**Copy and Mirror always follow the source.** A file changed at the destination is replaced by the source's version, even when the destination's is more recent. The preview shows it: look for `≠`.

**Two-way** works differently the first time: it brings both sides together, the most recent version wins and nothing is deleted. From the second run on, deletions are applied too. If a file was changed on both sides, both versions are kept, renamed `.conflict1` and `.conflict2`.

## Preview

Click **Preview** to compare both sides. Nothing is changed. On big folders it can take a while: **Cancel** stops it.

| Sign | Meaning |
|---|---|
| `+` | Only in the source |
| `−` | Only in the destination |
| `≠` | Different (the most recent date is in bold) |
| `⚠` | Changed on both sides |

The **Action** column shows what will be done. Move the pointer over a row to choose something else, for this run only:

- **→** makes the destination like the source;
- **←** makes the source like the destination;
- **○** does nothing.

An arrow is red when it deletes the file. On a folder, the choice applies to everything in it. In **Two-way** mode, the preview cannot be changed.

To find your way in a long list: click a counter at the top to see only its files, click a column title to sort, or type in **Search for a name**.

## Run

Click **▶ Run**. If there is a preview, its choices are followed. Otherwise, VibeClone compares first and applies the normal actions of the mode, **without asking for confirmation**.

**■ Stop** stops the run. **▶ Resume** then continues with the files that are left. A file that was being copied starts again from the beginning.

The **Runs** tab shows the history and the log of each run. **▶ Run all jobs**, under the list, starts all the jobs at the same time.

## Exclude files

The easiest way is from the preview: right-click a file or folder, then **Exclude**. You can exclude it alone, everything with the same name, or all the files of the same type.

You can also write the rules in **Configuration**, one per line:

| Rule | Excludes |
|---|---|
| `*.tmp` | All the files ending in `.tmp` |
| `Cache/**` | All the folders named `Cache` |
| `/Cache/**` | Only the `Cache` folder at the root of the source |

For a folder, do not forget `/**`: `Cache` alone only excludes files with that name. VibeClone warns you under the list.

**Also exclude** has ready-made rules. System and temporary files are excluded by default.

**Include** does the opposite: if you write something there, only the files that match are copied. Exclusions still apply.

In **Mirror** mode, excluded files already at the destination are left there.

## Keep deleted and replaced files

In **Configuration**, set **Deletions** to **Move to a versions folder** and type a folder. In **Copy** and **Mirror** modes, files deleted or replaced at the destination are moved there instead of being lost.

- The folder must be on the same disk or cloud service as the destination, but not inside it.
- If you leave it empty, files are deleted for good.
- Only the last version of each file is kept.

## Other options

| Option | Use |
|---|---|
| **Comparison** | How to tell that a file has changed. Size and date suit most cases. **Checksum** reads the whole files: safer, but much slower |
| **Parallel transfers** | Number of files copied at the same time |
| **Bandwidth** | Speed limit, for example `10M` for 10 MB per second |

**⚙ Settings** holds the language, the location of rclone, the logs folder, the number of logs to keep and the updates.

## Common questions

**How do I get a file back?** Backups are ordinary files: open the destination folder and copy what you need. With a cloud service, use its website or application.

**Can I close VibeClone during a run?** Yes: it asks first, then stops the run, like **■ Stop**. The files already copied stay, and the next run copies the others.

**Can jobs start on their own?** No, there is no schedule yet. Start them by hand.

**Many files look changed, but they are the same.** The dates were probably lost in an earlier copy. Try **Size only** or **Checksum**.

**A run ended with an error.** Open **Runs** and read the end of the log. The most frequent causes are a disconnected drive, a full disk, or a file open in another program. Once it is solved, run the job again: files already copied are skipped.
