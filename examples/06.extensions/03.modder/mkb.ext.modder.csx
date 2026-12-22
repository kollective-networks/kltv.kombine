/*---------------------------------------------------------------------------------------------------------

	Kombine Modder Extension Example

	(C)Kollective Networks 2026

	Test of the modder extension (extensions/modder.csx), by groups. The fixture folder holds a small
	project (prj), the originals of the files the mod changes (org) and the mod (mod). Every group
	works on a fresh copy of it in a sandbox:

		[1/8] Verify                 the compare modes; a file the mod adds that the project already has
		[2/8] Apply and remove       without a journal: an extensionless file, the placeholders, an added
		                             file in new folders, files already applied left alone
		[3/8] Journal and dates      KeepDates, read-only kept, created folders removed, the journal retired,
		                             a locally formatted project given back byte for byte
		[4/8] Interrupted runs       an apply and a remove stopped half way, finished by the next run; only
		                             the temporary file the journal names is removed
		[5/8] Changed files          a project file changed by someone else stops the run
		[6/8] Links                  a junction inside the project, AllowLinks, a project that is a link
		[7/8] Unsafe names           .git, a Windows device name, a name ending in a dot
		[8/8] History and CompleteMod

	A run is interrupted by a Progress callback that throws: the files done so far stay done, as
	after a Ctrl+C. The failures the checks expect print their error line, as they would in a build.

---------------------------------------------------------------------------------------------------------*/

#load "../../../extensions/modder.csx"

// Remember, this is just used for intellisense, nothing else
#r "mkb.dll"
// The results of the checks, for the examples runner
#load "mkb.results.csx"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using static Kltv.Kombine.Api.Statics;

int passed = 0;
int failed = 0;
int skipped = 0;
string Fixture = Path.GetFullPath(Path.Combine(CurrentScriptFolder, "fixture"));
string Sandbox = Path.GetFullPath(Path.Combine(CurrentScriptFolder, ".tmp.modder"));
string JournalFile = Path.GetFullPath(Path.Combine(CurrentScriptFolder, ".tmp.modder", "state", "journal.json"));
string HistoryFile = Path.GetFullPath(Path.Combine(CurrentScriptFolder, ".tmp.modder", "state", "history.json"));
DateTime OldDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

/// <summary>
/// Runs every group.
/// </summary>
/// <param name="args"></param>
/// <returns>0 when every check passed, 1 otherwise.</returns>
int test(string[] args){
	Msg.Print("----------------------------------------------------------");
	Msg.BeginIndent();
	Msg.Print("-Testing the modder extension");
	Msg.BeginIndent();
	TestVerify();
	TestApply();
	TestJournal();
	TestInterrupted();
	TestChanged();
	TestLinks();
	TestNames();
	TestHistory();
	int total = passed + failed;
	TestSummary(passed, failed, skipped);
	Msg.EndIndent();
	Msg.EndIndent();
	// The sandbox is removed once the report is printed; run "clean" to remove one left by an interrupted run
	Nuke();
	Msg.Print("----------------------------------------------------------");
	Msg.Print("");
	if (failed != 0){
		Msg.PrintError($"modder extension tests failed: {failed} of {total}");
		return 1;
	}
	return 0;
}

/// <summary>
/// Removes the sandbox.
/// </summary>
int clean(string[] args){
	Nuke();
	return 0;
}

// ------------------------------------------------------------------------------------------------
// [1/8] Verify
// ------------------------------------------------------------------------------------------------

void TestVerify(){
	Banner("[1/8] Verify");
	Modder m = Fresh();
	Check("Verify a clean project", Show(m.VerifyMod()), "true", m.LastError);
	// The project checked out with CRLF line ends
	Files.WriteTextFile(P("src/util.h"), Text(P("src/util.h")).Replace("\n", "\r\n"));
	m.Compare = ModCompare.Eol;
	Check("CRLF, Compare Eol", Show(m.VerifyMod()), "true", m.LastError);
	m.Compare = ModCompare.Exact;
	Check("CRLF, Compare Exact", Show(m.VerifyMod()), "false");
	m.Compare = ModCompare.Whitespace;
	Check("CRLF, Compare Whitespace", Show(m.VerifyMod()), "true", m.LastError);
	// Spaces count with Eol, not with Whitespace
	Files.WriteTextFile(P("src/main.cc"), Text(P("src/main.cc")).Replace("return 0", "return  0"));
	Check("Spaces, Compare Whitespace", Show(m.VerifyMod()), "true", m.LastError);
	m.Compare = ModCompare.Eol;
	Check("Spaces, Compare Eol", Show(m.VerifyMod()), "false");

	// A file the mod adds that the project already has (added upstream)
	m = Fresh();
	Folders.Create(P("src/new/deep"));
	Files.WriteTextFile(P("src/new/deep/added.cc"), "int added();\n");
	Check("Added file already there", Show(m.VerifyMod()), "false");
	Check("Apply refuses it", Show(m.ApplyMod()) + " " + Has(m.LastError, "already has this file"), "false true");
	Check("Nothing was changed", Tree(), "main=org util=org deps=org added=yes");
	m.Journal = JournalFile;
	Files.Copy(m.Mod + "src/new/deep/added.cc", P("src/new/deep/added.cc"), false);
	Check("identical pre-existing addition refused", Show(m.ApplyMod()), "false");
	Check("addition preserved without claiming it", Show(Files.Exists(P("src/new/deep/added.cc")) && !Files.Exists(JournalFile)), "true");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [2/8] Apply and remove without a journal
// ------------------------------------------------------------------------------------------------

void TestApply(){
	Banner("[2/8] Apply and remove");
	Modder m = Fresh();
	long before = DateTime.UtcNow.AddSeconds(-2).Ticks;
	Check("Apply", Show(m.ApplyMod()), "true", m.LastError);
	Check("Tree after apply", Tree(), "main=mod util=mod deps=mod added=yes");
	Check("Project readme untouched", Show(Text(P("README.md")) == Text(Fixture + "/prj/README.md")), "true");
	Check("Lone placeholder skipped", Show(Folders.Exists(P("tools"))), "false");
	Check("Written files dated now", Show(Time(P("src/main.cc")) >= before), "true");
	long applied = Time(P("src/main.cc"));
	Check("Apply again", Show(m.ApplyMod()), "true", m.LastError);
	Check("Applied files not written again", Show(Time(P("src/main.cc")) == applied), "true");
	Check("Remove", Show(m.RemoveMod()), "true", m.LastError);
	Check("Tree after remove", Tree(), "main=org util=org deps=org added=no");
	Check("Folder of the added file removed", Show(Folders.Exists(P("src/new/deep"))), "false");
	Check("Remove again", Show(m.RemoveMod()), "true", m.LastError);
	Check("No temporary file left", Temporaries().ToString(), "0");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [3/8] Journal and dates
// ------------------------------------------------------------------------------------------------

void TestJournal(){
	Banner("[3/8] Journal and dates");
	Modder m = Fresh();
	m.Journal = JournalFile;
	m.KeepDates = true;
	Folders.Create(JournalFile + ".kept");
	Files.WriteTextFile(JournalFile + ".kept/unrelated", "mine");
	File.SetLastWriteTimeUtc(P("src/main.cc"), OldDate);
	File.SetAttributes(P("DEPS"), File.GetAttributes(P("DEPS")) | FileAttributes.ReadOnly);
	Check("Apply with a journal", Show(m.ApplyMod()), "true", m.LastError);
	Check("Journal phase", m.State, "applied");
	Check("Read-only kept on apply", Show(ReadOnly(P("DEPS"))) + " " + Tree(), "true main=mod util=mod deps=mod added=yes");
	Check("Verify while applied", Show(m.VerifyMod()), "true", m.LastError);
	Check("Remove", Show(m.RemoveMod()), "true", m.LastError);
	Check("Tree after remove", Tree(), "main=org util=org deps=org added=no");
	Check("Original date restored", Show(Time(P("src/main.cc")) == OldDate.Ticks), "true");
	Check("Read-only kept on remove", Show(ReadOnly(P("DEPS"))), "true");
	Check("Created folders removed", Show(Folders.Exists(P("src/new"))), "false");
	Check("Journal retired", Show(Files.Exists(JournalFile)) + " '" + m.State + "'", "false ''");
	Check("unrelated backup preserved", Text(JournalFile + ".kept/unrelated"), "mine");
	Folders.Create(P("src/new/deep"));
	Files.WriteTextFile(P("src/new/deep/added.cc"), "new work");
	Files.WriteTextFile(P("src/main.cc"), "edited");
	Check("retired journal leaves new work alone", Show(m.RemoveMod()) + " " + Text(P("src/main.cc")) + " " + Text(P("src/new/deep/added.cc")), "true edited new work");
	m = Fresh();
	m.Journal = JournalFile;
	Check("apply before original changes", Show(m.ApplyMod()), "true");
	Files.WriteTextFile(Sandbox + "/org/DEPS", "changed upstream");
	Check("changed original stops all restoration", Show(m.RemoveMod()) + " " + m.State + " " + Tree(), "false applied main=mod util=mod deps=mod added=yes");
	Modder n = Fresh();
	n.KeepDates = true;
	Check("KeepDates needs a journal", Show(n.ApplyMod()) + " " + Has(n.LastError, "needs a journal"), "false true");

	// A project formatted locally: the comparison accepts it, the remove gives back its own bytes
	m = Fresh();
	m.Journal = JournalFile;
	Files.WriteTextFile(P("src/main.cc"), Text(P("src/main.cc")).Replace("return 0", "return  0").Replace("\n", "\r\n"));
	Files.WriteTextFile(P("src/util.h"), Text(P("src/util.h")).Replace("\n", "\r\n"));
	string mainBytes = Files.Hash(P("src/main.cc"));
	string utilBytes = Files.Hash(P("src/util.h"));
	Check("Verify the formatted project", Show(m.VerifyMod()), "true", m.LastError);
	Check("Apply over it", Show(m.ApplyMod()) + " " + Tree(), "true main=mod util=mod deps=mod added=yes", m.LastError);
	Check("The journal keeps the two", Show(Files.Exists(JournalFile + ".kept/src/main.cc")) + " " + Show(Files.Exists(JournalFile + ".kept/src/util.h")) + " " + Show(Files.Exists(JournalFile + ".kept/DEPS")), "true true false");
	Check("Remove", Show(m.RemoveMod()), "true", m.LastError);
	Check("Bytes restored", Show(Files.Hash(P("src/main.cc")) == mainBytes) + " " + Show(Files.Hash(P("src/util.h")) == utilBytes) + " " + Is("DEPS"), "true true org");
	Check("Kept copies retired", Show(Folders.Exists(JournalFile + ".kept")), "false");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [4/8] Interrupted runs
// ------------------------------------------------------------------------------------------------

void TestInterrupted(){
	Banner("[4/8] Interrupted runs");
	Modder m = Fresh();
	m.Journal = JournalFile;
	m.Progress = (file, done, total) => { if (done == 2) throw new OperationCanceledException("interrupted on purpose"); };
	Check("Apply interrupted", Interrupt(() => m.ApplyMod()) + " " + m.State, "interrupted applying");
	Check("Files applied so far", InState("mod").ToString(), "2");
	// What a crash in the middle of a write leaves next to the file: the temporary the journal names
	string leftover = ".modder-0123456789ab.tmp";
	Check("Journal names a leftover", Show(NameTemporary("src/util.h", leftover)), "true");
	Files.WriteTextFile(P("src/util.h") + leftover, "half written");
	// A project file that only looks like a temporary is not modder's: it stays
	Files.WriteTextFile(P("src/main.cc") + ".modder.tmp", "a project file");
	m.Progress = null;
	Check("Apply again finishes it", Show(m.ApplyMod()) + " " + m.State, "true applied", m.LastError);
	Check("Tree after apply", Tree(), "main=mod util=mod deps=mod added=yes");
	Check("Journaled temporary removed", Temporaries().ToString(), "0");
	Check("Look-alike kept on apply", Text(P("src/main.cc") + ".modder.tmp"), "a project file");
	m.Progress = (file, done, total) => { if (done == 1) throw new OperationCanceledException("interrupted on purpose"); };
	Check("Remove interrupted", Interrupt(() => m.RemoveMod()) + " " + m.State, "interrupted restoring");
	m.Progress = null;
	Check("Apply refused, remove open", Show(m.ApplyMod()) + " " + Has(m.LastError, "did not finish"), "false true");
	Check("Remove again finishes it", Show(m.RemoveMod()) + " '" + m.State + "'", "true ''", m.LastError);
	Check("Tree after remove", Tree(), "main=org util=org deps=org added=no");
	Check("Look-alike kept on remove", Text(P("src/main.cc") + ".modder.tmp"), "a project file");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [5/8] Changed files
// ------------------------------------------------------------------------------------------------

void TestChanged(){
	Banner("[5/8] Changed files");
	Modder m = Fresh();
	m.Journal = JournalFile;
	Check("Apply", Show(m.ApplyMod()), "true", m.LastError);
	Files.WriteTextFile(P("src/main.cc"), "int main() { return 3; }\n");
	Check("Remove stops on a changed file", Show(m.RemoveMod()) + " " + Has(m.LastError, "changed since the mod was applied"), "false true");
	Check("Journal kept", m.State, "restoring");
	Check("The changed file kept", Text(P("src/main.cc")), "int main() { return 3; }\n");
	Files.Copy(Sandbox + "/mod/src/main.cc", P("src/main.cc"), false);
	Check("Remove once it is put back", Show(m.RemoveMod()), "true", m.LastError);
	Check("Tree after remove", Tree(), "main=org util=org deps=org added=no");

	// Files changed while the apply runs: after the first file, every other one of the project
	m = Fresh();
	m.Journal = JournalFile;
	m.Progress = (file, done, total) => {
		if (done != 1)
			return;
		foreach (string other in new string[] { "src/main.cc", "src/util.h", "DEPS" })
			if (other != file)
				Files.WriteTextFile(P(other), Text(P(other)) + "// changed\n");
	};
	Check("Apply stops on a changed file", Show(m.ApplyMod()) + " " + Has(m.LastError, "changed since the journal was written"), "false true");
	Check("Journal kept", m.State, "applying");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [6/8] Links
// ------------------------------------------------------------------------------------------------

void TestLinks(){
	Banner("[6/8] Links");
	Modder m = Fresh();
	string outside = Sandbox + "/outside";
	Folders.Create(outside);
	if (!MakeFolderLink(P("src/new"), outside)){
		EndBanner();
		Skip("[6/8] Links", "the system refused to make a link");
		return;
	}
	Check("Folders.IsLink sees it", Show(Folders.IsLink(P("src/new"))) + " " + Show(Folders.IsLink(P("src"))), "true false");
	Check("Apply stops on the link", Show(m.ApplyMod()) + " " + Has(m.LastError, "goes through a link"), "false true");
	Check("Nothing was written", Tree() + " " + Show(Folders.Exists(outside + "/deep")), "main=org util=org deps=org added=no false");
	m.AllowLinks = true;
	Check("AllowLinks writes through it", Show(m.ApplyMod()) + " " + Show(Files.Exists(outside + "/deep/added.cc")), "true true", m.LastError);
	Check("Remove through it", Show(m.RemoveMod()) + " " + Tree(), "true main=org util=org deps=org added=no", m.LastError);
	Check("The link stays", Show(Folders.IsLink(P("src/new"))), "true");
	Folders.Delete(P("src/new"), true);

	// The project folder itself may be a link
	string project = Sandbox + "/prjlink";
	MakeFolderLink(project, Sandbox + "/prj");
	Modder l = new Modder { Prj = project + "/", Org = Sandbox + "/org/", Mod = Sandbox + "/mod/", ExitOnError = false };
	Check("The project may be a link", Show(l.ApplyMod()) + " " + Tree(), "true main=mod util=mod deps=mod added=yes", l.LastError);
	Check("Remove through it", Show(l.RemoveMod()) + " " + Tree(), "true main=org util=org deps=org added=no", l.LastError);
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [7/8] Unsafe names
// ------------------------------------------------------------------------------------------------

void TestNames(){
	Banner("[7/8] Unsafe names");
	Modder m = Fresh();
	string bad = Sandbox + "/bad";
	Folders.Create(bad + "/.git");
	Folders.Create(bad + "/src");
	Files.WriteTextFile(bad + "/.git/config", "[core]\n");
	Files.WriteTextFile(bad + "/ok.txt", "ok\n");
	m.Mod = bad;
	Check(".git refused", Show(m.ApplyMod()) + " " + Has(m.LastError, "'.git'"), "false true");
	Check("Nothing was written", Show(Files.Exists(P("ok.txt"))), "false");
	Folders.Delete(bad + "/.git", true);
	// Names Windows only makes through the \\?\ prefix
	string device = Odd(bad + "/src", "nul.txt");
	Files.WriteTextFile(device, "device\n");
	Check("Device name refused", Show(m.ApplyMod()) + " " + Has(m.LastError, "Windows device name"), "false true");
	Files.Delete(device);
	string dot = Odd(bad + "/src", "name.");
	Files.WriteTextFile(dot, "dot\n");
	Check("Trailing dot refused", Show(m.ApplyMod()) + " " + Has(m.LastError, "ends in a space or a dot"), "false true");
	Files.Delete(dot);
	Check("Nothing was written", Show(Files.Exists(P("ok.txt"))), "false");
	Check("A safe mod applies", Show(m.ApplyMod()) + " " + Show(Files.Exists(P("ok.txt"))), "true true", m.LastError);
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [8/8] History and CompleteMod
// ------------------------------------------------------------------------------------------------

void TestHistory(){
	Banner("[8/8] History and CompleteMod");
	Modder m = Fresh();
	m.Journal = JournalFile;
	m.History = HistoryFile;
	m.KeepDates = true;
	m.RetireOnRemove = false;
	File.SetLastWriteTimeUtc(P("src/main.cc"), OldDate);
	Check("Apply", Show(m.ApplyMod()), "true", m.LastError);
	long applied = Time(P("src/main.cc"));
	Check("CompleteMod refused, applied", Show(m.CompleteMod()) + " " + Has(m.LastError, "RemoveMod must finish first"), "false true");
	Check("Remove keeps the journal", Show(m.RemoveMod()) + " " + m.State, "true restored", m.LastError);
	Check("Original date restored", Show(Time(P("src/main.cc")) == OldDate.Ticks), "true");
	Check("Apply refused, not completed", Show(m.ApplyMod()) + " " + Has(m.LastError, "call CompleteMod first"), "false true");
	Check("CompleteMod", Show(m.CompleteMod()) + " '" + m.State + "'", "true ''", m.LastError);
	Check("Apply the same mod again", Show(m.ApplyMod()), "true", m.LastError);
	Check("Same date as last time", Show(Time(P("src/main.cc")) == applied), "true");
	Check("Remove and complete", Show(m.RemoveMod()) + " " + Show(m.CompleteMod()), "true true", m.LastError);
	// A file of the mod that changed gets a new date
	Files.WriteTextFile(Sandbox + "/mod/src/main.cc", "int main() {\n\treturn 4;\n}\n");
	Check("A changed file, a new date", Show(m.ApplyMod()) + " " + Show(Time(P("src/main.cc")) != applied), "true true", m.LastError);
	Check("Remove and complete", Show(m.RemoveMod()) + " " + Show(m.CompleteMod()) + " " + Tree(), "true true main=org util=org deps=org added=no", m.LastError);
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// Helpers
// ------------------------------------------------------------------------------------------------

/// <summary>
/// A fresh copy of the fixture in the sandbox, and a modder over it that returns its failures.
/// The folders end in a separator, as the scripts written for earlier versions give them.
/// </summary>
Modder Fresh(){
	Nuke();
	foreach (string folder in new string[] { "prj", "org", "mod" })
		Folders.Copy(Fixture + "/" + folder, Sandbox + "/" + folder, Folders.CopyOptions.IncludeSubFolders, "*");
	return new Modder { Prj = Sandbox + "/prj/", Org = Sandbox + "/org/", Mod = Sandbox + "/mod/", ExitOnError = false };
}

void Nuke(){
	if (Folders.Exists(Sandbox))
		Folders.Delete(Sandbox, true);
}

string P(string file){
	return Sandbox + "/prj/" + file;
}

string Text(string file){
	return Files.Exists(file) ? Files.ReadTextFile(file).ToString() : "(missing)";
}

// Where a project file stands: as the mod, as the original, or neither
string Is(string file){
	if (Text(P(file)) == Text(Sandbox + "/mod/" + file))
		return "mod";
	if (Text(P(file)) == Text(Sandbox + "/org/" + file))
		return "org";
	return "other";
}

string Tree(){
	return "main=" + Is("src/main.cc") + " util=" + Is("src/util.h") + " deps=" + Is("DEPS") + " added=" + (Files.Exists(P("src/new/deep/added.cc")) ? "yes" : "no");
}

int InState(string state){
	int n = 0;
	foreach (string file in new string[] { "src/main.cc", "src/util.h", "DEPS" })
		if (Is(file) == state)
			n++;
	if (state == "mod" && Files.Exists(P("src/new/deep/added.cc")))
		n++;
	return n;
}

int Temporaries(){
	int n = 0;
	foreach (KValue file in Glob(Sandbox + "/prj", "**/*.modder-*.tmp"))
		n++;
	return n;
}

// Writes in the journal the temporary file a write of the file was making, as a crash leaves it
bool NameTemporary(string file, string suffix){
	if (System.Text.Json.Nodes.JsonNode.Parse(Files.ReadTextFile(JournalFile).ToString()) is not System.Text.Json.Nodes.JsonObject root)
		return false;
	foreach (System.Text.Json.Nodes.JsonNode? node in root["files"]!.AsArray()) {
		if (node?["path"]?.GetValue<string>() != file)
			continue;
		node["temp"] = suffix;
		return Files.WriteTextFile(JournalFile, root.ToJsonString());
	}
	return false;
}

// Runs a call that the Progress callback interrupts
string Interrupt(Func<bool> call){
	try {
		call();
		return "finished";
	} catch (OperationCanceledException) {
		return "interrupted";
	}
}

// File times and attributes: the Kombine API has no call for them
long Time(string file){
	return File.GetLastWriteTimeUtc(file).Ticks;
}

bool ReadOnly(string file){
	return File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly);
}

// A path Windows only takes with the \\?\ prefix (a device name, a trailing dot); as it is elsewhere
string Odd(string folder, string name){
	if (Host.IsWindows())
		return @"\\?\" + Path.GetFullPath(folder).Replace('/', '\\') + "\\" + name;
	return folder + "/" + name;
}

/// <summary>
/// Makes a link to a folder: a junction on Windows, which needs no privilege, a symbolic link elsewhere.
/// </summary>
/// <returns>False when the system refused it.</returns>
bool MakeFolderLink(string link, string target){
	try {
		if (Host.IsWindows())
			return Exec("cmd.exe", new string[] { "/c", "mklink", "/J", link.Replace('/', '\\'), target.Replace('/', '\\') }) == 0;
		Directory.CreateSymbolicLink(link, target);
		return true;
	} catch (Exception) {
		return false;
	}
}

string Show(bool value){
	return value ? "true" : "false";
}

string Has(string text, string part){
	return text.Contains(part) ? "true" : "false";
}

void Banner(string title){
	Msg.Print(title);
	Msg.BeginIndent();
	TestGroup(title);
}

void EndBanner(){
	Msg.EndIndent();
	Msg.RawPrint(Environment.NewLine);
}

void Skip(string group, string reason){
	skipped++;
	Msg.PrintTask($"{group,-34} : skipped ");
	Msg.PrintTaskWarning(reason);
	Msg.RawPrint(Environment.NewLine);
	TestResult("SKIPPED", group + " : " + reason);
}

/// <summary>
/// Compares the actual value against the expected one and prints an aligned line with a colored
/// OK / FAILED tag. On failure the expected value and the error of the modder are printed below.
/// </summary>
void Check(string what, string actual, string expected, string error = ""){
	Msg.PrintTask($"{what,-34} : {actual,-40} ");
	if (actual == expected){
		Msg.PrintTaskSuccess("OK");
		passed++;
	} else {
		Msg.PrintTaskError("FAILED");
		failed++;
		Msg.PrintError($"{"expected",-34} : {expected}");
		if (error != "")
			Msg.PrintError($"{"last error",-34} : {error}");
	}
	TestResult(actual == expected ? "OK" : "FAILED", what + " : " + actual);
}
