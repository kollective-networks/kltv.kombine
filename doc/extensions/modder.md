[Back to the extensions index](../extensions.md)

# modder.csx

Applies a set of modified files over a downloaded third-party project, verifying first
that the project files still match the originals the mod was created against, so an
upstream update that invalidates the mod is detected instead of silently clobbered.
Requires Kombine 1.5 (the file declares it with `#pragma kombine requires 1.5`); since it keeps
dates and writes files in one step it requires Kombine 1.7 (`#pragma kombine requires 1.7`), for
`Folders.IsLink` and `Files.Move` with overwrite. Those calls, and `Files.Hash`, came out after
the 1.7 releases, so the file declares Kombine 1.8 (`#pragma kombine requires 1.8`).

```csharp
#load "extensions/modder.csx"
```

It works with three folders, mirroring the same structure:

- `Prj`: the downloaded project to be modified.
- `Org`: copies of the original files, as they were before modification.
- `Mod`: the modified files to apply.

A file in `Mod` with no copy in `Org` is a file the mod adds: `RemoveMod` deletes it, and removes
the folders it needed once they are empty. Every file counts, also those without an extension
(`DEPS`, `OWNERS`, `BUILD`). The placeholder (`readme.md` by default) at the top of `Org` and `Mod`,
and one alone in a subfolder, is never applied: it only keeps the folder in the repository.

| Member | Description |
| --- | --- |
| `string Prj`, `string Org`, `string Mod` | The three folders described above. With or without a trailing separator. |
| `bool VerifyMod()` | Verifies the mod can be applied: every original file must still exist in the project with matching content. Call before `ApplyMod`. A file the mod adds must not be in the project yet (it would have been added upstream, and the mod would overwrite it). A file the journal says is applied counts as verified. |
| `bool ApplyMod()` | Copies the modified files over the project. A file already as the mod is left alone; a file written gets the current date, or the date of the last apply when its content is the same (`History`). |
| `bool RemoveMod()` | Restores the original files in the project. With a journal, the files the apply changed, with the dates (`KeepDates`) and attributes they had. |
| `bool CompleteMod()` | Retires a journal left in the phase `restored` (`RetireOnRemove = false`), once the caller has checked the project. Refused while an apply or a remove is not finished. |
| `ModCompare Compare` | How `VerifyMod` compares: `Whitespace` (the default, as earlier versions: spaces, tabs and line ends are ignored), `Eol` (only CRLF against LF is ignored) or `Exact`. |
| `string Placeholder` | The placeholder name, `readme.md` by default; empty for none. |
| `bool AllowLinks` | `false` by default: a junction or a symbolic link inside the project, on the way to a file of the mod or the file itself, stops the run before anything is written. `Prj` itself may be a link. |
| `string Journal` | The journal file, none by default. See [Journal](#journal). |
| `bool RetireOnRemove` | `true` by default: a finished `RemoveMod` deletes the journal. `false`: it waits for `CompleteMod`. |
| `bool KeepDates` | `false` by default. `true`: a restored file gets back the date it had before the mod. Needs `Journal`. |
| `string History` | The history file, none by default. See [Dates](#dates). |
| `Action<string, int, int>? Progress` | Called after each file of `ApplyMod` and `RemoveMod`: the file, the files done, the total. |
| `bool ExitOnError` | `true` by default: a failure aborts the script, as earlier versions. `false`: the methods return `false` and `LastError` says why. |
| `string LastError` | Why the last call failed. |
| `string State` | The phase of the journal: `applying`, `applied`, `restoring`, `restored`, or empty without one. |

```csharp
#load "extensions/modder.csx"

int patch(string[] args) {
	Modder modder = new Modder();
	modder.Prj = "ext/library";
	modder.Org = "mods/library/org";
	modder.Mod = "mods/library/mod";
	if (!modder.VerifyMod())
		Msg.PrintAndAbort("The library changed upstream, the mod must be reviewed");
	return modder.ApplyMod() ? 0 : 1;
}
```

## Safety

Every run plans every file before it writes one, and one problem stops it with nothing changed:

- a name that is not safe: an empty name, `.` or `..`, `.git`, a Windows device name (`con`, `nul`,
  `com1`…, with or without an extension), a name ending in a space or a dot;
- a path that leaves the project;
- a link inside the project, unless `AllowLinks`;
- a file the mod adds that the project already has, or an original the project no longer has.

Each file is written to a temporary file next to it (`<file>.modder-<12 hex digits>.tmp`, a name
no file has), given its date, and
renamed over the file in one step, so a crash never leaves a half-written file. Just before the
rename the project file must still be what the plan saw, and the copy what was meant: a file that
changes during the run stops it. The attributes of the file (read-only included) are kept; on
Linux and macOS, its mode. A file of the project is never deleted for its name: a file named like a
temporary file (`<file>.modder.tmp` included) is the project's, and stays.

## Journal

With `Journal` set, the journal is written before the first change and after each file. It holds
the phase and, for each file, what it was before the mod (content, date, attributes), what was
written and the folders created for it. Then:

- an apply or a remove interrupted (Ctrl+C, a crash) is finished by running the same call again:
  the files already done are skipped, and a temporary file left behind is removed (only the one
  the journal names: it is written in the journal before the copy is made);
- `ApplyMod` is refused while a remove is not finished, and `RemoveMod` restores only what the
  apply changed: a file changed by someone else since (neither the original nor the mod) stops it,
  and the journal stays for when it is sorted out;
- `VerifyMod` accepts the files the apply wrote;
- a project file that is not its original byte for byte (a local format, CRLF line ends, that
  `Compare` accepts) is kept: the apply copies it to the folder `<journal>.kept` before writing,
  with its SHA-256 in the journal, and `RemoveMod` gives back that copy, not the original. A copy
  missing or changed stops the remove before anything is written. Only recorded backups are deleted. The folder is removed when empty with the
  journal.
An existing addition requires evidence of a prior apply, even when its bytes match the mod.
Without a journal, repeat the apply on the same Modder instance.

Change `Compare` between `Exact` and the others only with no journal open: the journal records
which one it was written with.

With a configured but absent journal, `RemoveMod` leaves the project alone. This makes a
second removal safe after the first retired the journal. Removal checks the recorded originals
before restoring files. If one changed, restore it in `Org` and retry with the journal intact.

Without a journal configured, `RemoveMod` restores every file of the mod from `Org`, as earlier versions: a
local format of the project is lost.

## Dates

A build that compares dates (make, ninja) rebuilds what depends on a file that got a new date.
With `KeepDates` a restored file gets back its date from before the mod, and with `History` an apply
gives a file whose content is the same as last time the date it had then, so a remove and an apply
of the same mod rebuild nothing:

```csharp
Modder modder = new Modder();
modder.Prj = "chromium/src";
modder.Org = "mods/org";
modder.Mod = "mods/mod";
modder.Compare = ModCompare.Eol;
modder.Journal = "out/overlay.json";
modder.History = "out/overlay-history.json";
modder.KeepDates = true;
modder.RetireOnRemove = false;
modder.VerifyMod();
modder.ApplyMod();
// ... build ...
modder.RemoveMod();
// ... check the project ...
modder.CompleteMod();
```

A date kept is only right when the content goes back to what the last build saw: those tools
compare dates, not contents. Build between a `RemoveMod` and the next `ApplyMod` and the objects
built with the mod stay.

[Back to the extensions index](../extensions.md)
