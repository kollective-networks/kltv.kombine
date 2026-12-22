#pragma kombine requires 1.8
#pragma kombine module
/*---------------------------------------------------------------------------------------------------------

	Kombine Modder Extension

	Lays a set of modified files over a downloaded project, and puts the originals back later.

	(C) Kollective Networks 2026

	Three folders, with the same structure:

		Prj   the downloaded project to modify
		Org   copies of the project files as they were when the mod was made
		Mod   the modified files, and the files the mod adds

	VerifyMod checks that the project still has the originals, ApplyMod lays the mod over the project
	and RemoveMod puts the originals back and deletes the files the mod added.

	Every run first plans every file and checks it: names that are not safe, paths that leave the
	project, links inside the project (junctions and symbolic links are never written through) and
	files the mod adds that the project already has. One problem stops the run before any file is
	written. Files are written atomically (a temporary file next to the target, renamed over it), and
	a file already in the state wanted is not written at all.

	With a journal, a run interrupted by Ctrl+C or a crash is finished by the next one, and each file
	keeps its own date and attributes through the apply and the remove (KeepDates). With a history,
	applying the same mod again gives each file the date it had last time, so a build that compares
	dates rebuilds nothing.

---------------------------------------------------------------------------------------------------------*/

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;

/// <summary>
/// How VerifyMod compares a project file with its original, and how a file is told to be already in
/// the state wanted.
/// </summary>
public enum ModCompare {
	/// <summary>
	/// Spaces, tabs and line ends are all ignored when verifying, the behaviour of earlier versions
	/// and the default. To tell whether a file is already applied or restored only line ends are
	/// ignored, as with Eol.
	/// </summary>
	Whitespace,
	/// <summary>
	/// Only CRLF against LF is ignored: a Windows checkout that differs from the originals only in
	/// its line ends still verifies.
	/// </summary>
	Eol,
	/// <summary>
	/// Byte for byte.
	/// </summary>
	Exact
}

/// <summary>
/// It provides functionality to modify source files and verify if the mod can be applied
///
/// It requires three folders
/// a) The folder where we downloaded the project to be modified
/// b) The folder with the original files before being modified
/// c) The folder with the modified files.
///
/// We use the original files folder to check before mod if the mod can be applied
/// just to address if the project has been updated and our modified file is no longer valid
/// it will trigger one error pointing the file to be reviewed.
///
/// The folder structure is followed so everything must be placed in the right subfolder
///
/// </summary>
public class Modder {

	/// <summary>
	/// Project folder to be modified
	/// </summary>
	public string Prj { get; set; } = "";

	/// <summary>
	/// Original files folder to check for discrepancies
	/// </summary>
	public string Org { get; set; } = "";

	/// <summary>
	/// Modified files folder to be applied into the project
	/// </summary>
	public string Mod { get; set; } = "";

	/// <summary>
	/// How VerifyMod compares a project file with its original: Whitespace (the default, as earlier
	/// versions), Eol (line ends only) or Exact.
	/// </summary>
	public ModCompare Compare { get; set; } = ModCompare.Whitespace;

	/// <summary>
	/// The name of the placeholder file of Org and Mod, never applied: the one at the top of the folder,
	/// and one alone in a subfolder (it keeps an empty folder in the repository). Case is ignored.
	/// Empty: there is none, every file is part of the mod. Default "readme.md".
	/// </summary>
	public string Placeholder { get; set; } = "readme.md";

	/// <summary>
	/// False, the default: a junction or a symbolic link inside the project, on the way to a file of
	/// the mod or the file itself, stops the run before anything is written, so nothing outside the
	/// project is ever written through it. The project folder itself may be a link. True: links are
	/// followed.
	/// </summary>
	public bool AllowLinks { get; set; } = false;

	/// <summary>
	/// The journal file: empty, the default, for none. Written before the first change and after each
	/// file, it holds what each file was before the mod and what was written, and the phase of the run
	/// (applying, applied, restoring, restored). A run interrupted is finished by the next ApplyMod or
	/// RemoveMod, and RemoveMod restores the dates and attributes it holds (KeepDates).
	/// </summary>
	public string Journal { get; set; } = "";

	/// <summary>
	/// True, the default: a RemoveMod that finishes deletes the journal. False: the journal stays in the
	/// phase "restored" until CompleteMod is called, so the caller can check the project first.
	/// </summary>
	public bool RetireOnRemove { get; set; } = true;

	/// <summary>
	/// True: RemoveMod gives each restored file the date it had before the mod (it needs the journal).
	/// False, the default: a restored file gets the current date.
	/// </summary>
	public bool KeepDates { get; set; } = false;

	/// <summary>
	/// The history file: empty, the default, for none. ApplyMod records the content and the date of
	/// each file it writes, and the next ApplyMod gives a file whose content is the same as last time
	/// the date it had then, instead of the current date.
	/// </summary>
	public string History { get; set; } = "";

	/// <summary>
	/// Called after each file of ApplyMod and RemoveMod, with the file, the files done and the total.
	/// </summary>
	public Action<string, int, int>? Progress { get; set; } = null;

	/// <summary>
	/// True, the default: a failure aborts the script, as earlier versions. False: the methods return
	/// false, and LastError says why.
	/// </summary>
	public bool ExitOnError { get; set; } = true;

	// A repeated apply on this instance can recognize additions it made without a journal.
	private readonly HashSet<string> addedHere = new HashSet<string>();

	/// <summary>
	/// Why the last call failed, empty when it did not.
	/// </summary>
	public string LastError { get; private set; } = "";

	/// <summary>
	/// The phase the journal is in: "applying", "applied", "restoring" or "restored"; empty without a
	/// journal file.
	/// </summary>
	public string State {
		get {
			if (Journal == "" || !Files.Exists(Journal))
				return "";
			try {
				JsonObject? root = JsonNode.Parse(Files.ReadTextFile(Journal).ToString()) as JsonObject;
				return root?["phase"]?.GetValue<string>() ?? "";
			} catch (Exception) {
				return "";
			}
		}
	}

	/// <summary>
	/// It verifies if the mod can be applied.
	/// It should be called before mod is applied.
	/// Every original must still be in the project and match it (see Compare); a file the mod adds must
	/// not be in the project yet. A file the journal says is applied counts as verified.
	/// </summary>
	/// <returns>true if the mod can be applied, false otherwise (when ExitOnError is false)</returns>
	public bool VerifyMod() {
		LastError = "";
		Msg.Print("Verify Mod Sources in progress.");
		Msg.BeginIndent();
		try {
			if (!Setup(false))
				return false;
			if (!LoadJournal(out JournalData? journal))
				return false;
			Msg.Print("Getting files on: " + RealPath(Org));
			List<string> org = ListFiles(Org);
			List<string> mod = ListFiles(Mod);
			HashSet<string> originals = new HashSet<string>(org);
			Msg.Print("Verifying files against: " + RealPath(Prj));
			Msg.BeginIndent();
			bool bFailed = false;
			foreach (string file in org) {
				Msg.PrintTask("Checking file: " + file);
				string? problem = PathProblem(file);
				if (problem != null) {
					Msg.PrintTaskError("Failed. " + problem);
					bFailed = true;
					continue;
				}
				// Check if our original file still exists in the project we downloaded
				string prjF = Target(file);
				string orgF = Join(Org, file);
				if (Files.Exists(prjF) == false) {
					Msg.PrintTaskError("Failed. File no longer exists in the project");
					bFailed = true;
					continue;
				}
				if (FileCompare(prjF, orgF) == true) {
					Msg.PrintTaskSuccess(" Passed");
					continue;
				}
				if (IsApplied(journal, file, prjF)) {
					Msg.PrintTaskSuccess(" Applied");
					continue;
				}
				Msg.PrintTaskError("Failed. File does not match the original");
				bFailed = true;
			}
			foreach (string file in mod) {
				if (originals.Contains(file))
					continue;
				Msg.PrintTask("Checking added file: " + file);
				string? problem = PathProblem(file);
				if (problem != null) {
					Msg.PrintTaskError("Failed. " + problem);
					bFailed = true;
					continue;
				}
				string prjF = Target(file);
				if (Files.Exists(prjF) == false) {
					Msg.PrintTaskSuccess(" Passed");
					continue;
				}
				if (IsApplied(journal, file, prjF)) {
					Msg.PrintTaskSuccess(" Applied");
					continue;
				}
				Msg.PrintTaskError("Failed. The project already has this file and there is no original of it");
				bFailed = true;
			}
			Msg.EndIndent();
			if (bFailed == true)
				return Fail("Verification Failed. Modifications cannot be applied. Review it manually and fix the mods.");
			return true;
		} finally {
			Msg.EndIndent();
		}
	}

	/// <summary>
	/// Applies the mod over the sources.
	/// Copies everything on the mod folder over the sources, a file already modified is left alone.
	/// Every file is planned and checked first; one problem stops it before anything is written.
	/// With a journal, an interrupted apply is finished by running it again.
	/// </summary>
	/// <returns>true if everything fine, false otherwise (when ExitOnError is false)</returns>
	public bool ApplyMod() {
		LastError = "";
		Msg.Print("Applying Mod Sources in progress.");
		Msg.BeginIndent();
		try {
			if (!Setup(true))
				return false;
			if (!LoadJournal(out JournalData? journal))
				return false;
			if (journal != null && journal.Phase == "restoring")
				return Fail("A remove of the mod did not finish: run RemoveMod to finish it first. Journal: " + Journal);
			if (journal != null && journal.Phase == "restored")
				return Fail("The last remove of the mod is not completed: call CompleteMod first. Journal: " + Journal);
			Msg.Print("Getting files on: " + RealPath(Mod));
			List<string> mod = ListFiles(Mod);

			// The plan: every file, what it is now and what it will be. Nothing is written yet
			JournalData plan = journal ?? new JournalData { Keys = KeysName };
			List<Entry> entries = new List<Entry>();
			List<string> problems = new List<string>();
			foreach (string file in mod) {
				string? problem = PathProblem(file);
				if (problem != null) {
					problems.Add(file + ": " + problem);
					continue;
				}
				Entry? entry = plan.Find(file);
				if (entry == null) {
					string target = Target(file);
					string orgF = Join(Org, file);
					bool original = Org != "" && Files.Exists(orgF);
					bool present = Files.Exists(target);
					string current = Key(target);
					// Already the mod: applied before without a journal
					bool applied = present && current == Key(Join(Mod, file));
					if (original && !present) {
						problems.Add(file + ": the project no longer has this file");
						continue;
					}
					if (!original && present && !(Journal == "" && applied && addedHere.Contains(target))) {
						problems.Add(file + ": the project already has this file and there is no original of it");
						continue;
					}
					entry = new Entry { Path = file, Added = !original };
					if (present) {
						entry.OrgKey = current;
						entry.OrgTime = TimeOf(target);
						entry.OrgAttr = AttrOf(target);
						entry.OrgMode = ModeOf(target);
					}
					if (applied) {
						// What it was before is not known: the original, or nothing for a file the mod adds
						entry.OrgKey = original ? Key(orgF) : "";
						entry.ModKey = current;
						entry.ModTime = entry.OrgTime;
					} else if (present && original && Journal != "") {
						// Not the original byte for byte (a local format the comparison accepts): the journal
						// keeps a copy of it, and the remove gives back that copy
						string exact = Files.Hash(target);
						if (exact == "")
							return Fail(file + ": the original project file could not be read");
						if (exact != Files.Hash(orgF)) {
							if (Files.Exists(KeptPath(file)) || Folders.Exists(KeptPath(file)))
								problems.Add(file + ": the journal backup path is already occupied");
							entry.KeptKey = exact;
						}
					}
					if (original && Journal != "" && entry.KeptKey == "") {
						entry.OrgHash = Files.Hash(orgF);
						if (entry.OrgHash == "")
							return Fail(file + ": the original could not be read");
					}
					entry.Created = MissingFolders(target);
					plan.Add(entry);
				}
				entries.Add(entry);
			}
			if (problems.Count > 0)
				return Fail("The mod cannot be applied, nothing was changed:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", problems));

			// Reserve the backup paths before copying, so a retry knows which files belong to this apply.
			plan.Phase = "applying";
			if (!SaveJournal(plan))
				return false;
			foreach (Entry entry in entries) {
				if (entry.KeptKey != "" && entry.ModKey == "" && !KeepCopy(entry))
					return false;
			}
			if (!LoadHistory(out JsonObject history))
				return false;

			Msg.Print("Applying files on: " + RealPath(Prj));
			Msg.BeginIndent();
			try {
				int done = 0;
				foreach (Entry entry in entries) {
					Msg.PrintTask("Applying file: " + entry.Path);
					string target = Target(entry.Path);
					string source = Join(Mod, entry.Path);
					if (!DropTemporary(entry, plan))
						return false;
					string wanted = Key(source);
					string current = Key(target);
					if (current == wanted) {
						// Already the mod: the journal records it as written, so the remove restores it
						if (entry.ModKey != wanted) {
							entry.ModKey = wanted;
							entry.ModTime = TimeOf(target);
							if (!SaveJournal(plan))
								return false;
						}
						Msg.PrintTaskSuccess(" Already applied");
					} else {
						if (current != entry.OrgKey && current != entry.ModKey) {
							Msg.PrintTaskError(" Failed");
							return Fail(entry.Path + ": the project file changed since the journal was written, it is neither the original nor the mod. Journal: " + Journal);
						}
						long ticks = DateTime.UtcNow.Ticks;
						if (history[entry.Path] is JsonObject last && last["key"]?.GetValue<string>() == wanted)
							ticks = last["time"]?.GetValue<long>() ?? ticks;
						string? folder = Path.GetDirectoryName(target);
						if (folder != null && !Folders.Exists(folder) && !Folders.Create(folder)) {
							Msg.PrintTaskError(" Failed");
							return Fail(entry.Path + ": the folder cannot be created: " + Folders.LastError);
						}
						if (!WriteFile(entry, plan, source, target, ticks, entry.Added ? -1 : entry.OrgAttr, entry.OrgMode, current, wanted))
							return false;
					if (entry.Added && Journal == "")
						addedHere.Add(target);
						entry.ModKey = wanted;
						entry.ModTime = ticks;
						history[entry.Path] = new JsonObject { ["key"] = wanted, ["time"] = ticks };
						if (!SaveJournal(plan) || !SaveHistory(history))
							return false;
						Msg.PrintTaskSuccess(" Passed");
					}
					Progress?.Invoke(entry.Path, ++done, entries.Count);
				}
			} finally {
				Msg.EndIndent();
			}
			plan.Phase = "applied";
			return SaveJournal(plan);
		} finally {
			Msg.EndIndent();
		}
	}

	/// <summary>
	/// Removes the mod.
	/// It copies all the original files and also delete the ones missing on the original
	/// but added as part of the mod.
	/// With a journal, the files the apply changed are restored (and only those, the dates and the
	/// attributes they had with KeepDates), the folders it created are removed when empty, and an
	/// interrupted remove is finished by running it again. Without one, every file of the mod is
	/// restored from the originals.
	/// </summary>
	/// <returns>True if everything fine, false otherwise (when ExitOnError is false)</returns>
	public bool RemoveMod() {
		LastError = "";
		Msg.Print("Removing Mod Sources in progress.");
		Msg.BeginIndent();
		try {
			if (!Setup(true))
				return false;
			if (!LoadJournal(out JournalData? journal))
				return false;
			if (Journal != "" && journal == null) {
				Msg.Print("No journal to restore. The project is unchanged.");
				return true;
			}
			if (journal != null && journal.Phase == "restored") {
				if (RetireOnRemove)
					return RetireJournal(journal);
				Msg.Print("The mod is already removed, the journal waits for CompleteMod.");
				return true;
			}
			if (KeepDates && journal == null)
				Msg.PrintWarning("There is no journal: the restored files get the current date.");

			// The plan: from the journal, or from the mod and the originals
			JournalData plan = journal ?? new JournalData { Keys = KeysName };
			List<string> problems = new List<string>();
			if (journal == null) {
				Msg.Print("Getting files on: " + RealPath(Mod));
				foreach (string file in ListFiles(Mod)) {
					bool original = Org != "" && Files.Exists(Join(Org, file));
					plan.Add(new Entry { Path = file, Added = !original });
				}
			}
			foreach (Entry entry in plan.Files) {
				string? problem = PathProblem(entry.Path);
				if (problem != null)
					problems.Add(entry.Path + ": " + problem);
				else if (!entry.Added && entry.KeptKey != "" && Files.Hash(KeptPath(entry.Path)) != entry.KeptKey)
					problems.Add(entry.Path + ": the copy the journal keeps of it is missing or changed: " + KeptPath(entry.Path));
				else if (!entry.Added && entry.KeptKey == "" && !Files.Exists(Join(Org, entry.Path)))
					problems.Add(entry.Path + ": the original is missing in " + Org);
				else if (journal != null && !entry.Added && entry.KeptKey == "") {
					string original = Join(Org, entry.Path);
					// Older journals recorded only the comparison key.
					if (entry.OrgHash != "" ? Files.Hash(original) != entry.OrgHash : Key(original) != entry.OrgKey)
						problems.Add(entry.Path + ": the original has changed since apply");
				}
			}
			if (problems.Count > 0)
				return Fail("The mod cannot be removed, nothing was changed:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", problems));

			plan.Phase = "restoring";
			if (!SaveJournal(plan))
				return false;

			Msg.Print("Removing files on: " + RealPath(Prj));
			Msg.BeginIndent();
			try {
				int done = 0;
				foreach (Entry entry in plan.Files) {
					Msg.PrintTask("Removing on file: " + entry.Path);
					string target = Target(entry.Path);
					if (!DropTemporary(entry, plan))
						return false;
					string current = Key(target);
					if (entry.Added) {
						if (current == "") {
							Msg.PrintTaskSuccess(" Already removed");
						} else {
							if (journal != null && current != entry.ModKey) {
								Msg.PrintTaskError(" Failed");
								return Fail(entry.Path + ": the project file changed since the mod was applied. Journal: " + Journal);
							}
							if (Files.Delete(target) == false) {
								Msg.PrintTaskError(" Failed");
								return Fail(entry.Path + ": the file cannot be removed: " + Files.LastError);
							}
							Msg.PrintTaskSuccess(" Removed");
						}
						addedHere.Remove(target);
						if (!RemoveFolders(entry, target))
							return false;
					} else {
						// The copy the journal keeps, when the project file was not the original byte for byte
						string orgF = entry.KeptKey != "" ? KeptPath(entry.Path) : Join(Org, entry.Path);
						string wanted = Key(orgF);
						bool keep = KeepDates && journal != null;
						if (current == wanted || (journal != null && current == entry.OrgKey)) {
							// The original already: with KeepDates it still gets back its date and attributes
							if (keep && !Restamp(entry, target))
								return false;
							Msg.PrintTaskSuccess(" Already restored");
						} else {
							if (journal != null && current != entry.ModKey) {
								Msg.PrintTaskError(" Failed");
								return Fail(entry.Path + ": the project file changed since the mod was applied, it is neither the original nor the mod. Journal: " + Journal);
							}
							long ticks = keep ? entry.OrgTime : DateTime.UtcNow.Ticks;
							int attr = journal != null ? entry.OrgAttr : (current != "" ? AttrOf(target) : -1);
							int mode = journal != null ? entry.OrgMode : (current != "" ? ModeOf(target) : 0);
							if (!WriteFile(entry, plan, orgF, target, ticks, attr, mode, current, wanted))
								return false;
							entry.ModKey = "";
							if (!SaveJournal(plan))
								return false;
							Msg.PrintTaskSuccess(" Passed");
						}
					}
					Progress?.Invoke(entry.Path, ++done, plan.Files.Count);
				}
			} finally {
				Msg.EndIndent();
			}
			plan.Phase = "restored";
			if (!SaveJournal(plan))
				return false;
			return !RetireOnRemove || RetireJournal(plan);
		} finally {
			Msg.EndIndent();
		}
	}

	/// <summary>
	/// Retires the journal once the caller has checked the restored project (RetireOnRemove false).
	/// </summary>
	/// <returns>True when the journal is retired or there is none; false (when ExitOnError is false)
	/// when an apply or a remove is not finished.</returns>
	public bool CompleteMod() {
		LastError = "";
		if (!LoadJournal(out JournalData? journal))
			return false;
		if (journal == null)
			return true;
		if (journal.Phase != "restored")
			return Fail("The mod cannot be completed: the journal is in the phase '" + journal.Phase + "', RemoveMod must finish first. Journal: " + Journal);
		return RetireJournal(journal);
	}


	// It compares two files and return true if they're the same
	// spaces and tabs are converted to a unique space
	// lf/cr is converted as well
	// That is the Whitespace mode; Eol and Exact compare the keys of the files
	private bool FileCompare(string file1, string file2) {
		if (Compare != ModCompare.Whitespace)
			return Key(file1) == Key(file2);

		// Compare if both files are the same
		string n1 = Files.ReadTextFile(file1);
		string n2 = Files.ReadTextFile(file2);
		// Remove all formatting characters
		n1 = n1.Replace(" ", "");
		n1 = n1.Replace("\t", "");
		n1 = n1.Replace("\r", "");
		n1 = n1.Replace("\n", "");
		n2 = n2.Replace(" ", "");
		n2 = n2.Replace("\t", "");
		n2 = n2.Replace("\r", "");
		n2 = n2.Replace("\n", "");
		// Now just compare the strings
		// It will trigger different even for comments but is not a problem
		if (n1 != n2) {
			return false;
		}
		return true;
	}

	// ------------------------------------------------------------------------------------------------
	// The plan: folders, names, links
	// ------------------------------------------------------------------------------------------------

	// A name for a temporary file next to a file, that no file has: the suffix after the file's name
	private static string TempSuffixFor(string file) {
		while (true) {
			string suffix = ".modder-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp";
			if (!Files.Exists(file + suffix) && !Folders.Exists(file + suffix))
				return suffix;
		}
	}

	// The folder where the journal keeps the copies of project files that were not the originals byte for byte
	private string KeptFolder => Journal + ".kept";
	private string KeptPath(string file) => KeptFolder + "/" + file;

	// The full path of the project, without a trailing separator
	private string PrjFull = "";

	// Checks the folders given before a run
	private bool Setup(bool needMod) {
		if (Prj == "" || !Folders.Exists(Prj))
			return Fail("The project folder does not exist: '" + Prj + "'");
		if (needMod && (Mod == "" || !Folders.Exists(Mod)))
			return Fail("The mod folder does not exist: '" + Mod + "'");
		if (!needMod && (Org == "" || !Folders.Exists(Org)))
			return Fail("The originals folder does not exist: '" + Org + "'");
		if (KeepDates && Journal == "")
			return Fail("KeepDates needs a journal: set Journal");
		PrjFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Prj));
		return true;
	}

	private static string Join(string root, string file) {
		if (root == "")
			return file;
		return root.TrimEnd('/', '\\') + "/" + file;
	}

	private string Target(string file) {
		return Path.GetFullPath(PrjFull + Path.DirectorySeparatorChar + file);
	}

	// The files of a folder of the mod, relative and with '/', the placeholders left out
	private List<string> ListFiles(string root) {
		List<string> files = new List<string>();
		if (root == "" || !Folders.Exists(root))
			return files;
		foreach (KValue f in Glob(root, "**/*"))
			files.Add(f.ToString().Replace('\\', '/'));
		if (Placeholder == "")
			return files;
		// A placeholder is skipped at the top, and in a subfolder where it is the only file
		Dictionary<string, int> perFolder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (string file in files) {
			string folder = FolderOf(file);
			perFolder[folder] = perFolder.TryGetValue(folder, out int n) ? n + 1 : 1;
		}
		return files.Where(file => {
			string name = file.Substring(file.LastIndexOf('/') + 1);
			if (!name.Equals(Placeholder, StringComparison.OrdinalIgnoreCase))
				return true;
			string folder = FolderOf(file);
			return folder != "" && perFolder[folder] > 1;
		}).ToList();
	}

	private static string FolderOf(string file) {
		int slash = file.LastIndexOf('/');
		return slash < 0 ? "" : file.Substring(0, slash);
	}

	private static readonly HashSet<string> Devices = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
		"con", "prn", "aux", "nul", "conin$", "conout$",
		"com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
		"lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"
	};

	// What is wrong with a file of the mod: an unsafe name, a path out of the project or through a link
	private string? PathProblem(string file) {
		string? name = NameProblem(file);
		if (name != null)
			return name;
		string target = Target(file);
		StringComparison cmp = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
		if (!target.StartsWith(PrjFull + Path.DirectorySeparatorChar, cmp))
			return "the path leaves the project";
		string? link = LinkOnTheWay(file);
		if (link != null)
			return "the path goes through a link: " + link;
		return null;
	}

	private static string? NameProblem(string file) {
		if (file.StartsWith("/") || file.StartsWith("\\") || file.Contains(':'))
			return "the name is not safe: an absolute path, a drive or a stream";
		foreach (string part in file.Split('/', '\\')) {
			if (part.Length == 0)
				return "the name is not safe: an empty name";
			if (part == "." || part == "..")
				return "the name is not safe: '" + part + "'";
			if (part.Equals(".git", StringComparison.OrdinalIgnoreCase))
				return "the name is not safe: '.git'";
			if (part.EndsWith(" ") || part.EndsWith("."))
				return "the name is not safe: '" + part + "' ends in a space or a dot";
			if (Devices.Contains(part.Split('.')[0].TrimEnd(' ')))
				return "the name is not safe: '" + part + "' is a Windows device name";
		}
		return null;
	}

	// The first link from below the project down to the file, null when there is none
	private string? LinkOnTheWay(string file) {
		if (AllowLinks)
			return null;
		string path = PrjFull;
		foreach (string part in file.Split('/')) {
			path = path + Path.DirectorySeparatorChar + part;
			if (Folders.IsLink(path))
				return path;
			if (!Folders.Exists(path) && !Files.Exists(path))
				break;
		}
		return null;
	}

	// The folders between the project and the file that do not exist yet, outermost first
	private List<string> MissingFolders(string target) {
		List<string> missing = new List<string>();
		string? folder = Path.GetDirectoryName(target);
		while (folder != null && folder.Length > PrjFull.Length && !Folders.Exists(folder)) {
			missing.Insert(0, folder.Substring(PrjFull.Length + 1).Replace('\\', '/'));
			folder = Path.GetDirectoryName(folder);
		}
		return missing;
	}

	// Removes the folders an added file needed, innermost first, while they are empty
	private bool RemoveFolders(Entry entry, string target) {
		List<string> folders = entry.Created.Select(f => Target(f)).Reverse().ToList();
		// Without a journal, as earlier versions: the folder of the file, when it is empty
		if (folders.Count == 0 && Journal == "") {
			string? folder = Path.GetDirectoryName(target);
			if (folder != null && folder.Length > PrjFull.Length)
				folders.Add(folder);
		}
		foreach (string folder in folders) {
			if (!Folders.Exists(folder) || Folders.IsLink(folder))
				continue;
			if (Directory.EnumerateFileSystemEntries(folder).Any())
				break;
			if (!Folders.Delete(folder, false))
				return Fail(entry.Path + ": the folder cannot be removed: " + Folders.LastError);
		}
		return true;
	}

	// ------------------------------------------------------------------------------------------------
	// Files: keys, dates, attributes, the atomic write
	// ------------------------------------------------------------------------------------------------

	// The name of the keys the journal holds: they change with Compare
	private string KeysName => Compare == ModCompare.Exact ? "exact" : "eol";

	// The SHA-256 of a file, of its content with CRLF read as LF unless Compare is Exact; empty when missing
	private string Key(string file) {
		if (!Files.Exists(file))
			return "";
		if (Compare == ModCompare.Exact)
			return Files.Hash(file);
		byte[] data = File.ReadAllBytes(file);
		byte[] text = new byte[data.Length];
		int n = 0;
		for (int i = 0; i < data.Length; i++) {
			if (data[i] == (byte)'\r' && i + 1 < data.Length && data[i + 1] == (byte)'\n')
				continue;
			text[n++] = data[i];
		}
		return Convert.ToHexString(SHA256.HashData(text.AsSpan(0, n))).ToLowerInvariant();
	}

	private static long TimeOf(string file) => File.GetLastWriteTimeUtc(file).Ticks;
	private static int AttrOf(string file) => (int)File.GetAttributes(file);
	private static int ModeOf(string file) => OperatingSystem.IsWindows() ? 0 : (int)File.GetUnixFileMode(file);

	// The attributes kept on Windows; the mode on Linux and macOS
	private static void SetAttributes(string file, int attr, int mode) {
		if (!OperatingSystem.IsWindows()) {
			if (mode != 0)
				File.SetUnixFileMode(file, (UnixFileMode)mode);
			return;
		}
		if (attr < 0)
			return;
		FileAttributes kept = (FileAttributes)attr & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive | FileAttributes.NotContentIndexed);
		File.SetAttributes(file, kept == 0 ? FileAttributes.Normal : kept);
	}

	// A file the journal says was applied, and that is still what was written
	private bool IsApplied(JournalData? journal, string file, string target) {
		Entry? entry = journal?.Find(file);
		return entry != null && entry.ModKey != "" && Key(target) == entry.ModKey;
	}

	// Gives back to a restored file the date and attributes it had before the mod
	private bool Restamp(Entry entry, string target) {
		try {
			if (TimeOf(target) != entry.OrgTime) {
				bool readOnly = File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly);
				if (readOnly)
					File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
				File.SetLastWriteTimeUtc(target, new DateTime(entry.OrgTime, DateTimeKind.Utc));
			}
			SetAttributes(target, entry.OrgAttr, entry.OrgMode);
			return true;
		} catch (Exception ex) {
			return Fail(entry.Path + ": the date or the attributes cannot be restored: " + ex.Message);
		}
	}

	// The temporary file an interrupted run left is removed: only the one the journal names
	private bool DropTemporary(Entry entry, JournalData plan) {
		if (entry.Temp == "")
			return true;
		string temp = Target(entry.Path) + entry.Temp;
		if (Files.Exists(temp) && !Files.Delete(temp))
			return Fail("A temporary file of an earlier run cannot be removed: " + temp + ": " + Files.LastError);
		entry.Temp = "";
		return SaveJournal(plan);
	}

	// Copies the project file into the journal's folder, before the journal names the copy
	private bool KeepCopy(Entry entry) {
		string target = Target(entry.Path);
		string kept = KeptPath(entry.Path);
		// Kept already by an interrupted apply
		if (Files.Exists(kept) && Files.Hash(kept) == entry.KeptKey)
			return true;
		string? folder = Path.GetDirectoryName(Path.GetFullPath(kept));
		if (folder != null && !Folders.Exists(folder) && !Folders.Create(folder))
			return Fail(entry.Path + ": the folder of the copy the journal keeps cannot be created: " + folder);
		if (Files.Exists(kept))
			return Fail(entry.Path + ": the journal backup has changed: " + kept);
		try {
			File.Copy(target, kept, false);
		} catch (Exception ex) {
			return Fail(entry.Path + ": the journal backup could not be created: " + ex.Message);
		}
		if (OperatingSystem.IsWindows())
			File.SetAttributes(kept, FileAttributes.Normal);
		if (Files.Hash(kept) != entry.KeptKey)
			return Fail(entry.Path + ": the project file changed while the journal kept a copy of it, nothing was changed");
		return true;
	}

	// Writes the source over the target in one step: a temporary copy next to it, with its date, then
	// renamed over it. Just before the rename the target must still be what was planned (expected) and
	// the copy what was meant to be written (wanted), and the path must still have no link
	private bool WriteFile(Entry entry, JournalData plan, string source, string target, long ticks, int attr, int mode, string expected, string wanted) {
		string file = entry.Path;
		// The journal names the temporary file before it exists: only that one is removed by a later run
		entry.Temp = TempSuffixFor(target);
		string temp = target + entry.Temp;
		if (!SaveJournal(plan))
			return false;
		try {
			if (!Files.Copy(source, temp, false)) {
				Msg.PrintTaskError(" Failed");
				return Fail(file + ": the file cannot be copied: " + Files.LastError);
			}
			// A read-only copy would refuse its date
			if (OperatingSystem.IsWindows())
				File.SetAttributes(temp, FileAttributes.Normal);
			File.SetLastWriteTimeUtc(temp, new DateTime(ticks, DateTimeKind.Utc));
			string? problem = null;
			if (Key(temp) != wanted || (plan.Phase == "restoring" && entry.OrgHash != "" && Files.Hash(temp) != entry.OrgHash))
				problem = "the source changed during the run";
			else if (Key(target) != expected)
				problem = "the project file changed during the run";
			else if (LinkOnTheWay(file) != null)
				problem = "the path goes through a link: " + LinkOnTheWay(file);
			if (problem != null) {
				if (Files.Delete(temp))
					entry.Temp = "";
				SaveJournal(plan);
				Msg.PrintTaskError(" Failed");
				return Fail(file + ": " + problem + ", nothing was written. Journal: " + Journal);
			}
			if (!Files.Move(temp, target, true)) {
				Msg.PrintTaskError(" Failed");
				return Fail(file + ": the file cannot be replaced: " + Files.LastError);
			}
			entry.Temp = "";
			SetAttributes(target, attr, mode);
			return true;
		} catch (Exception ex) {
			if (!Files.Exists(temp) || Files.Delete(temp))
				entry.Temp = "";
			SaveJournal(plan);
			Msg.PrintTaskError(" Failed");
			return Fail(file + ": " + ex.Message);
		}
	}

	// ------------------------------------------------------------------------------------------------
	// Journal and history
	// ------------------------------------------------------------------------------------------------

	// What the journal holds of a file
	private class Entry {
		public string Path = "";                         // relative to the project, with '/'
		public bool Added;                               // there is no original: the mod adds it
		public string OrgKey = "";                       // the key of the project file before the mod, empty when added
		public string OrgHash = "";                      // exact bytes in Org when there is no kept copy
		public long OrgTime;                             // its date, UTC ticks
		public int OrgAttr = -1;                         // its attributes (Windows)
		public int OrgMode;                              // its mode (Linux, macOS)
		public string ModKey = "";                       // the key of what was written, empty when not written
		public long ModTime;                             // the date it was given
		public string KeptKey = "";                      // the SHA-256 of the copy the journal keeps, empty when none
		public string Temp = "";                         // the suffix of the temporary file being written, empty when none
		public List<string> Created = new List<string>(); // folders created for it, outermost first
	}

	private class JournalData {
		public string Phase = "";
		public string Keys = "";
		public List<Entry> Files = new List<Entry>();
		private Dictionary<string, Entry> index = new Dictionary<string, Entry>();
		public Entry? Find(string file) => index.TryGetValue(file, out Entry? e) ? e : null;
		public void Add(Entry entry) {
			Files.Add(entry);
			index[entry.Path] = entry;
		}
	}

	private bool LoadJournal(out JournalData? journal) {
		journal = null;
		if (Journal == "" || !Files.Exists(Journal))
			return true;
		try {
			JsonObject root = JsonNode.Parse(Files.ReadTextFile(Journal).ToString()) as JsonObject ?? throw new InvalidDataException("not an object");
			JournalData data = new JournalData {
				Phase = root["phase"]?.GetValue<string>() ?? "",
				Keys = root["keys"]?.GetValue<string>() ?? ""
			};
			foreach (JsonNode? node in root["files"] as JsonArray ?? new JsonArray()) {
				if (node is not JsonObject o)
					continue;
				Entry entry = new Entry {
					Path = o["path"]?.GetValue<string>() ?? "",
					Added = o["added"]?.GetValue<bool>() ?? false,
					OrgKey = o["orgKey"]?.GetValue<string>() ?? "",
					OrgHash = o["orgHash"]?.GetValue<string>() ?? "",
					OrgTime = o["orgTime"]?.GetValue<long>() ?? 0,
					OrgAttr = o["orgAttr"]?.GetValue<int>() ?? -1,
					OrgMode = o["orgMode"]?.GetValue<int>() ?? 0,
					ModKey = o["modKey"]?.GetValue<string>() ?? "",
					ModTime = o["modTime"]?.GetValue<long>() ?? 0,
					KeptKey = o["keptKey"]?.GetValue<string>() ?? "",
					Temp = o["temp"]?.GetValue<string>() ?? ""
				};
				if (entry.Temp != "" && (entry.Temp.Contains('/') || entry.Temp.Contains('\\') || !entry.Temp.StartsWith(".modder-") || !entry.Temp.EndsWith(".tmp")))
					return Fail("The journal names a temporary file that modder does not write: " + entry.Temp + ". Journal: " + Journal);
				foreach (JsonNode? f in o["created"] as JsonArray ?? new JsonArray())
					entry.Created.Add(f?.GetValue<string>() ?? "");
				data.Add(entry);
			}
			if (data.Keys != KeysName)
				return Fail("The journal was written with Compare " + (data.Keys == "exact" ? "Exact" : "Whitespace or Eol") + ": finish the run with the same Compare. Journal: " + Journal);
			journal = data;
			return true;
		} catch (Exception ex) when (ex is not OperationCanceledException) {
			return Fail("The journal cannot be read: " + Journal + ": " + ex.Message);
		}
	}

	private bool SaveJournal(JournalData journal) {
		if (Journal == "")
			return true;
		JsonArray files = new JsonArray();
		foreach (Entry e in journal.Files) {
			JsonArray created = new JsonArray();
			foreach (string f in e.Created)
				created.Add(f);
			files.Add(new JsonObject {
				["path"] = e.Path, ["added"] = e.Added,
				["orgKey"] = e.OrgKey, ["orgHash"] = e.OrgHash, ["orgTime"] = e.OrgTime, ["orgAttr"] = e.OrgAttr, ["orgMode"] = e.OrgMode,
				["modKey"] = e.ModKey, ["modTime"] = e.ModTime, ["keptKey"] = e.KeptKey, ["temp"] = e.Temp, ["created"] = created
			});
		}
		JsonObject root = new JsonObject { ["version"] = 1, ["phase"] = journal.Phase, ["keys"] = journal.Keys, ["files"] = files };
		return SaveJson(Journal, root, "journal");
	}

	private bool RetireJournal(JournalData plan) {
		if (Journal == "" || !Files.Exists(Journal))
			return true;
		string root = Path.GetFullPath(KeptFolder);
		foreach (Entry entry in plan.Files) {
			if (entry.KeptKey == "")
				continue;
			if (NameProblem(entry.Path) != null)
				return Fail("Invalid backup path in journal: " + entry.Path);
			string kept = Path.GetFullPath(KeptPath(entry.Path));
			if (Files.Exists(kept)) {
				if (Files.Hash(kept) != entry.KeptKey)
					return Fail("The journal backup changed: " + kept);
				if (!Files.Delete(kept))
					return Fail("Cannot retire backup: " + kept + ": " + Files.LastError);
			}
			// Stop at the first nonempty directory. Unrelated files belong to the caller.
			string? folder = Path.GetDirectoryName(kept);
			while (folder != null && folder.Length >= root.Length && Folders.Exists(folder)) {
				if (Folders.IsLink(folder))
					break;
				try {
					if (Directory.EnumerateFileSystemEntries(folder).Any())
						break;
					// Folders.Delete would also remove a file created after the emptiness check.
					Directory.Delete(folder, false);
				} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
					return Fail("Cannot retire backup folder: " + folder + ": " + ex.Message);
				}
				folder = Path.GetDirectoryName(folder);
			}
		}
		if (!Files.Delete(Journal))
			return Fail("The journal cannot be removed: " + Journal + ": " + Files.LastError);
		return true;
	}

	private bool LoadHistory(out JsonObject history) {
		history = new JsonObject();
		if (History == "" || !Files.Exists(History))
			return true;
		try {
			if (JsonNode.Parse(Files.ReadTextFile(History).ToString()) is JsonObject root && root["files"] is JsonObject files && root["keys"]?.GetValue<string>() == KeysName) {
				root.Remove("files");
				history = files;
			}
			return true;
		} catch (Exception ex) {
			return Fail("The history cannot be read: " + History + ": " + ex.Message);
		}
	}

	private bool SaveHistory(JsonObject history) {
		if (History == "")
			return true;
		JsonObject root = new JsonObject { ["version"] = 1, ["keys"] = KeysName };
		JsonObject copy = JsonNode.Parse(history.ToJsonString())!.AsObject();
		root["files"] = copy;
		return SaveJson(History, root, "history");
	}

	// Writes a JSON file in one step: a temporary file, renamed over it
	private bool SaveJson(string file, JsonObject root, string what) {
		string? folder = Path.GetDirectoryName(Path.GetFullPath(file));
		if (folder != null && !Folders.Exists(folder) && !Folders.Create(folder))
			return Fail("The folder of the " + what + " cannot be created: " + folder);
		string temp = file + TempSuffixFor(file);
		string text = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
		if (!Files.WriteTextFile(temp, text))
			return Fail("The " + what + " cannot be written: " + temp + ": " + Files.LastError);
		if (!Files.Move(temp, file, true)) {
			Files.Delete(temp);
			return Fail("The " + what + " cannot be written: " + file + ": " + Files.LastError);
		}
		return true;
	}

	// Reports a failure: it aborts the script, or with ExitOnError false it returns false
	private bool Fail(string message) {
		LastError = message;
		if (ExitOnError)
			Msg.PrintAndAbort(message);
		Msg.PrintError(message);
		return false;
	}
}
