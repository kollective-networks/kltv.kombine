/*---------------------------------------------------------------------------------------------------------

	Kombine Build & Publishing Script

	(C)Kollective Networks 2022

	The release, one action in stages:

		mkb release                 the public release: checks, tests, packages, the changelog dated,
		                            the release commit tagged and pushed, the GitHub release published,
		                            the next unreleased section opened
		mkb release internal        a version for internal use: the packages with a new version, and
		                            nothing committed, tagged, pushed or published
		mkb release check           the checks of the public release only, nothing built or changed
		mkb release skiptests       the public release without the smoke tests
		mkb release restart         discards a public release in progress and starts a new one

	Every stage of the public release can be run again: a failure after the packages are built is
	finished by running "mkb release" again, with the same version and without building again.

---------------------------------------------------------------------------------------------------------*/

//
#load "extensions/github.csx"
#load "extensions/git.csx"


// Remember, this is just used for intellisense, nothing else
#r "out/bin/win-x64/debug/mkb.dll"
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// The platforms of a release: the runtime, the name printed, the tool published, and the debug
/// (unpacked) and single file packages, a .zip name making a zip and any other a tar.gz.
/// </summary>
(string Rid, string Name, string Tool, string Debug, string Single)[] Targets = new[] {
	("win-x64", "Windows", "mkb.exe", "kombine.debug.win.zip", "kombine.win.zip"),
	("linux-x64", "Linux", "mkb", "kombine.debug.lnx.tar.gz", "kombine.lnx.tar.gz"),
	("osx-x64", "MacOS", "mkb", "kombine.debug.osx.tar.gz", "kombine.osx.tar.gz"),
};

/// <summary>Where the packages, the version file and the state of a release go.</summary>
string PackageFolder = "out/pkg/";

/// <summary>The packages of a release, in the order they are uploaded: the reference assembly, then each platform.</summary>
string[] Packages() {
	List<string> list = new List<string> { PackageFolder + "kombine.ref.zip" };
	foreach (var t in Targets) {
		list.Add(PackageFolder + t.Debug);
		list.Add(PackageFolder + t.Single);
	}
	return list.ToArray();
}

/// <summary>The version of the last packages built, public or internal.</summary>
string VersionFile { get { return PackageFolder + "version.txt"; } }

/// <summary>The version of a public release whose packages are built and which is not finished yet.</summary>
string StateFile { get { return PackageFolder + "release.state"; } }

/// <summary>The heading of the changes not released yet, at the top of changelog.md.</summary>
const string Unreleased = "## [unreleased]";

/// <summary>
/// Default action. Prints the usage help with the available actions.
/// </summary>
/// <param name="args">Action arguments. Not used.</param>
/// <returns>Always zero.</returns>
int help(string[] args){
	Msg.Print("");
	Msg.Print("Kombine Build & Publishing Script");
	Msg.Print("");
	Msg.Print("Usage: mkb release            (public release: checks, tests, packages, changelog, commit, tag, push, GitHub release)");
	Msg.Print("       mkb release internal   (packages with a new version for internal use: nothing committed or published)");
	Msg.Print("       mkb release check      (the checks of the public release only)");
	Msg.Print("       mkb release skiptests  (public release without the smoke tests)");
	Msg.Print("       mkb release restart    (discard a public release in progress and start again)");
	Msg.Print("       mkb build              (just build for the current system in debug mode)");
	Msg.Print("       mkb test               (runs the full unit tests)");
	Msg.Print("       mkb smoke              (runs the light engine smoke tests)");
	Msg.Print("");
	return 0;
}

int smoke(string[] args){
	Msg.Print("Running smoke tests (engine core)");
	Kombine("examples/kombine.csx","test",args);
	return 0;
}

/// <summary>
/// Runs the unit tests by executing the example scripts in a child Kombine instance: the "all"
/// action of examples/kombine.csx (the engine examples, the extensions and the extras), which
/// closes the whole run with one summary.
/// The network example loads clang.csx from the repository URL and the extension examples load
/// the local one: two copies of the module in one run, which Kombine reports once. Expected here.
/// </summary>
/// <param name="args">Action arguments. Forwarded to the child scripts.</param>
/// <returns>Zero; the script aborts with the runner's code when a check or a script failed.</returns>
int test(string[] args){
	Msg.Print("Running tests");
	Msg.Print("Note: the network example loads clang.csx from the repository URL and the extension examples load the local one.");
	Msg.Print("      Kombine reports once that the module clang.csx is loaded from two different files in this run: that is expected here.");
	Msg.Print("");
	Kombine("examples/kombine.csx", "all", args);
	return 0;
}

/// <summary>
/// Builds the tool for the current system in debug mode.
/// Output is left in out/bin/[rid]/debug/ as configured in the project file.
/// </summary>
/// <param name="args">Action arguments. Not used.</param>
/// <returns>The dotnet build exit code (zero on success).</returns>
int build(string[] args){
	Msg.Print("Building for current system");
	Folders.SetCurrentFolder(CurrentScriptFolder+"/src/",true);
	int ExitCode = Exec("dotnet","build -c debug",true);
	Folders.CurrentFolderPop();
	return ExitCode;
}

// ------------------------------------------------------------------------------------------------
// The release
// ------------------------------------------------------------------------------------------------

/// <summary>
/// Makes a release: the public one by default, an internal one with "internal". See the header of
/// the file for the options. Every failure aborts the script with its reason, and src/version.cs is
/// always left with its placeholder.
/// </summary>
/// <param name="args">internal, check, skiptests, restart.</param>
/// <returns>Zero on success (failures abort the script).</returns>
int release(string[] args) {
	string[] known = { "internal", "check", "skiptests", "restart" };
	foreach (string a in args)
		if (!known.Contains(a.ToLowerInvariant()))
			Msg.PrintAndAbort("Unknown option of release: " + a + ". Use: mkb release [internal] [check] [skiptests] [restart]");
	bool Has(string option) => args.Any(a => a.ToLowerInvariant() == option);
	Folders.SetCurrentFolder(CurrentScriptFolder, true);
	RecoverVersionFile(Has("check"));
	if (Has("restart") && Files.Exists(StateFile)) {
		// With check nothing is deleted: the checks run as if it were discarded
		if (Has("check")) {
			Msg.PrintWarning("restart would discard the public release of " + StateLine(0) + " in progress (check only: kept).");
		} else {
			Msg.PrintWarning("The public release of " + StateLine(0) + " in progress is discarded.");
			DeleteReleaseState();
		}
		Discarded = true;
	}
	if (Has("internal"))
		ReleaseInternal(Has("check"));
	else
		ReleasePublic(Has("check"), Has("skiptests"));
	Folders.CurrentFolderPop();
	return 0;
}

/// <summary>
/// An internal version: the packages built with a new version number, and nothing else. The tree may
/// have uncommitted changes; the version then cannot be traced to a commit, and a warning says so.
/// </summary>
void ReleaseInternal(bool checkOnly) {
	string pending = PendingRelease();
	if (pending != "")
		Msg.PrintAndAbort("A public release of " + pending + " is in progress and an internal version would replace its packages: finish it with 'mkb release' or discard it with 'mkb release restart'.");
	string commit = Git.Info(".") ? Git.LastInfo.ShortCommit : "unknown";
	bool dirty = Git.Status(".") && !Git.LastStatus.Clean;
	if (dirty)
		Msg.PrintWarning("The tree has uncommitted changes: the internal version cannot be traced to a commit.");
	if (checkOnly) {
		Msg.Print("An internal version " + MajorMinor() + ".<build> would be built from commit " + commit + (dirty ? " with uncommitted changes" : "") + ".");
		return;
	}
	string version = Package();
	Msg.Print("");
	Msg.Print("Internal version " + version + " built in " + PackageFolder + " from commit " + commit + (dirty ? " with uncommitted changes" : "") + ".");
	Msg.Print("Nothing was committed, tagged, pushed or published.");
}

/// <summary>
/// The public release, stage by stage. A release whose packages are built resumes with its version.
/// </summary>
void ReleasePublic(bool checkOnly, bool skipTests) {
	string version = PendingRelease();
	bool resuming = version != "";
	Github github = new Github();
	github.Owner = "kollective-networks";
	github.Repository = "kltv.kombine";
	github.Token = KValue.Import("kltv_token", "").ToString();
	Preflight(github, resuming, version);
	if (checkOnly) {
		Msg.Print("");
		Msg.Print(resuming ? "Ready to resume the release of " + version + "." : "Ready to release " + MajorMinor() + ".<build>.");
		return;
	}
	if (resuming) {
		Msg.Print("Resuming the release of " + version + ": its packages are built from " + PendingCommit() + ".");
	} else {
		// The commit the packages are built from, recorded with the version: a resume must stand on it
		if (!Git.Info("."))
			Msg.PrintAndAbort("git cannot tell the commit to build: " + Git.LastError.Message);
		string commit = Git.LastInfo.Commit;
		version = Package();
		// The candidate is tested, not the engine running this script
		if (!skipTests)
			RunTests();
		SaveReleaseState(version, commit);
	}
	DateChangelog(version);
	CommitTagPush(version);
	PublishOnGithub(github, version);
	ReopenChangelog(version);
	DeleteReleaseState();
	Msg.Print("");
	Msg.Print("Release " + version + " published.");
}

/// <summary>
/// The checks before anything is built or changed. A release that resumes checks what its stages
/// may have left: the tree may have the dated changelog uncommitted.
/// </summary>
void Preflight(Github github, bool resuming, string version) {
	Stage("Checks");
	if (github.Token == "")
		Msg.PrintAndAbort("The GitHub token is not in the environment variable kltv_token.");
	// The repository: main, nothing uncommitted (but the changelog of a release resumed), up to date
	if (!Git.Status("."))
		Msg.PrintAndAbort("git status failed: " + Git.LastError.Message);
	StatusResult status = Git.LastStatus;
	if (status.Branch != "main")
		Msg.PrintAndAbort("Releases are made from main; the current branch is '" + status.Branch + "'.");
	List<string> changes = new List<string>();
	foreach (KList list in new[] { status.Modified, status.Added, status.Deleted, status.Renamed, status.Untracked, status.Conflicts })
		foreach (KValue f in list)
			changes.Add(f);
	if (resuming && status.Modified.Any(f => (string)f == "changelog.md") && PendingChangelogChange(version) != "")
		changes.Remove("changelog.md");
	if (changes.Count > 0)
		Msg.PrintAndAbort("The tree has uncommitted changes: " + string.Join(", ", changes.Take(10)) + (changes.Count > 10 ? "..." : "") + ". Commit or stash them first.");
	if (!Git.Fetch("."))
		Msg.PrintAndAbort("git fetch failed: " + Git.LastError.Message);
	if (!Git.Status("."))
		Msg.PrintAndAbort("git status after fetch failed: " + Git.LastError.Message);
	if (Git.LastStatus.Behind > 0)
		Msg.PrintAndAbort("main is " + Git.LastStatus.Behind + " commits behind " + Git.LastStatus.Upstream + ": pull first.");
	Msg.Print("Repository: main, nothing uncommitted, " + Git.LastStatus.Ahead + " commits to push.");
	if (resuming) {
		CheckResumedSource(version);
		VerifyPackages(version, PendingCommit());
	}
	// The version: Major.Minor and HexVersion agree, and not older than the last release
	string source = Files.ReadTextFile("src/version.cs");
	string major = ExtractBetween(source, "public static string Major = \"", "\";");
	string minor = ExtractBetween(source, "public static string Minor = \"", "\";");
	if (!int.TryParse(major, out int ma) | !int.TryParse(minor, out int mi))
		Msg.PrintAndAbort("src/version.cs has no Major and Minor numbers.");
	if (!source.Contains("[BUILD]"))
		Msg.PrintAndAbort("src/version.cs has no [BUILD] placeholder: a stamped copy was committed.");
	string hex = "0x" + ma.ToString("X2") + mi.ToString("X2");
	if (!Regex.IsMatch(source, @"HexVersion\s*=\s*" + hex + ";", RegexOptions.IgnoreCase))
		Msg.PrintAndAbort("src/version.cs: HexVersion is not " + hex + ", the hex of " + ma + "." + mi + ".");
	// The changelog: the notes of the release
	string changelog = Files.ReadTextFile("changelog.md");
	string unreleased = Section(changelog, Unreleased);
	bool dated = resuming && changelog.Contains("## [" + version + "]");
	if (!dated) {
		if (unreleased == "")
			Msg.PrintAndAbort("changelog.md has no '" + Unreleased + "' section with changes: the release would have no notes.");
		if (!Regex.IsMatch(unreleased, @"^\s*- ", RegexOptions.Multiline))
			Msg.PrintAndAbort("The '" + Unreleased + "' section of changelog.md lists no change: the release would have no notes.");
	}
	Match last = Regex.Match(changelog, @"^## \[(\d+)\.(\d+)\.(\d+)\]", RegexOptions.Multiline);
	if (last.Success && !dated) {
		int lastMa = int.Parse(last.Groups[1].Value);
		int lastMi = int.Parse(last.Groups[2].Value);
		if (ma < lastMa || (ma == lastMa && mi < lastMi))
			Msg.PrintAndAbort("src/version.cs is " + ma + "." + mi + ", older than the last release " + lastMa + "." + lastMi + ".");
		if (ma == lastMa && mi == lastMi && Regex.IsMatch(Section(unreleased, "### Features"), @"^\s*- ", RegexOptions.Multiline))
			Msg.PrintWarning("The changelog lists new features and the version stays " + ma + "." + mi + ": raise Minor and HexVersion in src/version.cs if it should change.");
	}
	Msg.Print("Version: " + ma + "." + mi + (resuming ? ", release " + version + " in progress" : "") + "; the changelog has the notes.");
	// GitHub: the token is accepted
	if (!github.FindRelease(resuming ? "Release-" + version : "", out GithubRelease? existing))
		Msg.PrintAndAbort("GitHub refused the token or cannot be reached: " + github.LastError);
	Msg.Print("GitHub: the token is accepted" + (existing != null ? ", the release exists" + (existing.Draft ? " as a draft" : " and is published") : "") + ".");
}

/// <summary>
/// A resumed release stands on the commit its packages were built from: HEAD is that commit, the
/// release commit on top of it, or the reopened changelog on top of that release commit. Anything
/// else would tag other source than the packages hold.
/// </summary>
void CheckResumedSource(string version) {
	string built = PendingCommit();
	if (built == "")
		Msg.PrintAndAbort("The release of " + version + " in progress does not record the commit its packages were built from (an earlier kombine.csx wrote it): build it again with 'mkb release restart'.");
	string subject = "Release " + version;
	// A tag of the version, whatever HEAD is, must be on the release commit of the packages: the
	// commit on top of the one they were built from. The tag stage reuses an existing tag
	string tagged = Git.RevParse(".", "refs/tags/Release-" + version + "^{commit}") ? Git.LastRevParse : "";
	if (tagged != "" && !ChangelogCommit(tagged, built, subject))
		Msg.PrintAndAbort("The tag Release-" + version + " is on " + tagged + ", and the packages were built from " + built + ": the tag would publish other source. Delete the tag (git tag -d Release-" + version + "), or build again with 'mkb release restart'.");
	Git.Info(".");
	string head = Git.LastInfo.Commit;
	bool ok = head == built && tagged == "";
	if (!ok) {
		string release = tagged != "" ? tagged : head;
		ok = ChangelogCommit(release, built, subject)
			&& (head == release || ChangelogCommit(head, release, "Open the unreleased section of the changelog"));
	}
	if (!ok)
		Msg.PrintAndAbort("The packages of " + version + " were built from " + built + ", and HEAD is " + head + " ('" + Git.LastInfo.Subject + "'): resuming would tag other source. Check out " + built + ", or build again with 'mkb release restart'.");
	Msg.Print("Source: the packages of " + version + " were built from " + built + (tagged != "" ? ", tagged on its release commit " + tagged : "") + ".");
}

/// <summary>Only a single-parent commit with the expected subject and just the changelog can follow a build.</summary>
bool ChangelogCommit(string commit, string parent, string subject) {
	if (commit == "" || parent == "")
		return false;
	var git = new Tool("release");
	var info = git.CommandSync("git", new[] { "show", "-s", "--format=%P%n%s", commit, "--" });
	if (info.ExitCode != 0 || string.Concat(info.Stdout).Replace("\r", "").TrimEnd() != parent + "\n" + subject)
		return false;
	var diff = git.CommandSync("git", new[] { "diff", "--name-only", "--no-renames", parent, commit, "--" });
	return diff.ExitCode == 0 && string.Concat(diff.Stdout).Trim() == "changelog.md";
}

/// <summary>
/// The engine smoke tests (examples/kombine.csx test), run by the engine just built for this machine,
/// before anything is committed: the candidate is tested, not the engine running this script.
/// </summary>
void RunTests() {
	Stage("Tests");
	string rid = OperatingSystem.IsWindows() ? "win-x64" : OperatingSystem.IsMacOS() ? "osx-x64" : "linux-x64";
	string candidate = Path.GetFullPath("out/bin/" + rid + "/release/mkb" + (OperatingSystem.IsWindows() ? ".exe" : ""));
	if (!Files.Exists(candidate))
		Msg.PrintAndAbort("The engine built for this machine is not at " + candidate + ": the tests cannot run on it.");
	Msg.Print("Engine tested: " + candidate);
	Folders.SetCurrentFolder("examples/", true);
	int code = Exec(candidate, "test", true);
	Folders.CurrentFolderPop();
	if (code != 0)
		Msg.PrintAndAbort("The smoke tests failed (exit code " + code + "): nothing was committed, tagged or published. 'mkb release skiptests' releases without them.");
}

/// <summary>
/// Builds the packages of every platform with a new version number, into the package folder emptied
/// first, and writes the version file. src/version.cs is stamped for the build and always restored.
/// </summary>
/// <returns>The version built.</returns>
string Package() {
	Stage("Packages");
	if (Folders.Exists(PackageFolder) && !Folders.Delete(PackageFolder, true))
		Msg.PrintAndAbort("Cannot clear package folder: " + Folders.LastError);
	if (!Folders.Create(PackageFolder))
		Msg.PrintAndAbort("Cannot create package folder: " + Folders.LastError);
	string version = StampVersion();
	Msg.Print("Version " + version);
	bool entered = false;
	try {
		entered = Folders.SetCurrentFolder("src/", true);
		if (!entered)
			Msg.PrintAndAbort("Cannot enter source folder: " + Folders.LastError);
		foreach (var t in Targets) {
			Msg.Print("Building for " + t.Name);
			Dotnet("build -c Release -r " + t.Rid);
			if (t.Rid == "win-x64") {
				Msg.Print("Compress the reference assembly");
				if (!Compress.Zip.CompressFile("../out/bin/win-x64/release/ref/mkb.dll", "../" + PackageFolder + "kombine.ref.zip"))
					Msg.PrintAndAbort("The reference assembly was not packed.");
			}
			Msg.Print("[" + t.Name + "] Compress the unpacked tool");
			string unpacked = "../out/bin/" + t.Rid + "/release/";
			if (!Files.Exists(unpacked + "mkb" + (t.Rid == "win-x64" ? ".exe" : "")) || !Files.Exists(unpacked + "mkb.dll"))
				Msg.PrintAndAbort("The build of " + t.Name + " has no mkb executable or mkb.dll in " + unpacked + ".");
			bool packed = t.Debug.EndsWith(".zip")
				? Compress.Zip.CompressFolder(unpacked, "../" + PackageFolder + t.Debug, true, false)
				: Compress.Tar.CompressFolder(unpacked, "../" + PackageFolder + t.Debug, true, true);
			if (!packed)
				Msg.PrintAndAbort("The package " + t.Debug + " was not written.");
			Msg.Print("[" + t.Name + "] Generate the single file tool");
			Dotnet("publish -c Release -r " + t.Rid + " -p:PublishSingleFile=true --self-contained true");
			Msg.Print("[" + t.Name + "] Compress the single file tool and the extensions");
			PackTool(t.Rid, t.Tool, "../" + PackageFolder + t.Single);
		}
	} finally {
		if (entered)
			Folders.CurrentFolderPop();
		RestoreVersionFile();
	}
	foreach (string p in Packages())
		if (!Files.Exists(p))
			Msg.PrintAndAbort("The package " + p + " was not built.");
	return version;
}

/// <summary>Runs dotnet in the current folder and aborts the script when it fails.</summary>
void Dotnet(string arguments) {
	int code = Exec("dotnet", arguments, true);
	if (code != 0)
		Msg.PrintAndAbort("dotnet " + arguments + " failed (exit code " + code + "): nothing was released.");
}

/// <summary>
/// One single file package: the tool and the shipped extensions beside it, in extensions/, so a script that
/// loads "extensions/[name].csx" and has no copy of its own finds them in the tool folder, and every script of
/// a run loads the same file. Staged under out/pkg/stage/ and removed once packed.
/// </summary>
/// <param name="rid">The runtime the tool was published for (win-x64, linux-x64, osx-x64).</param>
/// <param name="tool">The file name of the published tool.</param>
/// <param name="package">The package written: a .zip name makes a zip, any other a tar.gz.</param>
void PackTool(string rid, string tool, string package) {
	string stage = "../out/pkg/stage/" + rid + "/";
	Folders.Delete(stage, true);
	Folders.Create(stage + "extensions/");
	string published = "../out/pub/" + rid + "/release/" + tool;
	if (!Files.Copy(published, stage + tool, false) || !Files.Exists(stage + tool))
		Msg.PrintAndAbort("The tool " + published + " was not copied into the package " + package + ": " + Files.LastError);
	if (!Folders.Copy("../extensions/", stage + "extensions/", Folders.CopyOptions.Default, "*.csx"))
		Msg.PrintAndAbort("The extensions were not copied into the package " + package + ".");
	bool packed = package.EndsWith(".zip") ? Compress.Zip.CompressFolder(stage, package, true, false) : Compress.Tar.CompressFolder(stage, package, true, false);
	if (!packed)
		Msg.PrintAndAbort("The package " + package + " was not written.");
	Folders.Delete("../out/pkg/stage/", true);
}

const string ReopenSubject = "Open the unreleased section of the changelog";

string DatedText(string text, string version) {
	int at = text.IndexOf(Unreleased, StringComparison.OrdinalIgnoreCase);
	if (at < 0)
		Msg.PrintAndAbort("changelog.md has no " + Unreleased + " section.");
	return text.Substring(0, at) + "## [" + version + "]" + text.Substring(at + Unreleased.Length);
}

string ReopenedText(string text) {
	int first = text.IndexOf("## [");
	if (first >= 0 && text.Substring(first).StartsWith(Unreleased, StringComparison.OrdinalIgnoreCase))
		return text;
	string eol = text.Contains("\r\n") ? "\r\n" : "\n";
	string section = Unreleased + eol + eol + "### Features" + eol + eol + "### Bugfixes" + eol + eol;
	return first >= 0 ? text.Insert(first, section) : section + text;
}

// Only the exact edit made by an interrupted stage may be staged or committed on retry.
string PendingChangelogChange(string version) {
	string ReadGit(params string[] args) {
		var result = new Tool("release").CommandSync("git", args);
		if (result.ExitCode != 0)
			Msg.PrintAndAbort("Cannot verify the changelog against Git.");
		return string.Concat(result.Stdout).Replace("\r\n", "\n");
	}
	string head = ReadGit("rev-parse", "HEAD").Trim();
	string before = ReadGit("show", "HEAD:changelog.md");
	string index = ReadGit("show", ":changelog.md");
	bool dating = head == PendingCommit();
	if (!dating && (!Git.RevParse(".", "refs/tags/Release-" + version + "^{commit}") || Git.LastRevParse != head))
		Msg.PrintAndAbort("The edited changelog is not on the build or release commit.");
	string expected = dating ? DatedText(before, version) : ReopenedText(before);
	string current = Files.ReadTextFile("changelog.md").ToString().Replace("\r\n", "\n");
	if (expected == before || current != expected || (index != before && index != expected))
		Msg.PrintAndAbort("The changelog contains edits outside the pending release step. Preserve those edits before resuming.");
	return dating ? "Release " + version : ReopenSubject;
}

void CommitChangelog(string version, string subject) {
	if (!Git.Status("."))
		Msg.PrintAndAbort("Cannot check the changelog: " + Git.LastError.Message);
	if (!Git.LastStatus.Modified.Any(f => (string)f == "changelog.md"))
		return;
	if (PendingChangelogChange(version) != subject)
		return;
	if (!Git.Add(new KList { "changelog.md" }, new AddOptions { Path = "." }) || !Git.Commit(".", subject))
		Msg.PrintAndAbort("The changelog was not committed: " + Git.LastError.Message);
	Msg.Print("Committed: " + subject);
}

/// <summary>
/// Dates the notes: the unreleased heading of changelog.md becomes the heading of the version. Done
/// already when the heading of the version is there.
/// </summary>
void DateChangelog(string version) {
	Stage("Changelog");
	string heading = "## [" + version + "]";
	string text = Files.ReadTextFile("changelog.md");
	if (text.Contains(heading)) {
		Msg.Print("changelog.md is dated " + version + " already.");
		return;
	}
	text = DatedText(text, version);
	if (!Files.WriteTextFile("changelog.md", text))
		Msg.PrintAndAbort("changelog.md not written: " + Files.LastError.Message);
	Msg.Print("changelog.md: '" + Unreleased + "' is now '" + heading + "'.");
}

/// <summary>
/// The release commit (the dated changelog), its annotated tag Release-[version], and the push of
/// main and of the tag. A commit or a tag made by an earlier run is kept.
/// </summary>
void CommitTagPush(string version) {
	Stage("Git");
	string tag = "Release-" + version;
	string subject = "Release " + version;
	CommitChangelog(version, subject);
	if (Git.RevParse(".", "refs/tags/" + tag + "^{commit}")) {
		// Reused only on the release commit of the packages
		string tagged = Git.LastRevParse;
		if (!ChangelogCommit(tagged, PendingCommit(), subject))
			Msg.PrintAndAbort("Tag " + tag + " exists on " + tagged + ", which is not the release commit of the packages built from " + PendingCommit() + ": not pushed.");
		Msg.Print("Tag " + tag + " exists already, on the release commit.");
	} else {
		// The tag goes on the release commit, never on whatever HEAD is
		if (!Git.Info(".") || !ChangelogCommit(Git.LastInfo.Commit, PendingCommit(), subject))
			Msg.PrintAndAbort("HEAD is not the changelog commit for this build. Tag " + tag + " not created.");
		if (!Git.Tag(".", tag, new TagOptions { Message = subject }))
			Msg.PrintAndAbort("Tag " + tag + " not created: " + Git.LastError.Message);
		Msg.Print("Tagged: " + tag);
	}
	if (!Git.Push("."))
		Msg.PrintAndAbort("The push of main failed: " + Git.LastError.Message);
	if (!Git.Push(".", new PushOptions { Refspec = "refs/tags/" + tag }))
		Msg.PrintAndAbort("The push of tag " + tag + " failed: " + Git.LastError.Message);
	Msg.Print("Pushed main and " + tag + ".");
}

/// <summary>
/// The GitHub release of the pushed tag: created as a draft (or the one an earlier run created), the
/// notes of the version from changelog.md, the packages uploaded (those already there skipped), then
/// published.
/// </summary>
void PublishOnGithub(Github github, string version) {
	Stage("GitHub");
	string tag = "Release-" + version;
	string notes = GetReleaseNotes(version);
	if (notes == "")
		Msg.PrintAndAbort("changelog.md has no notes under '## [" + version + "]'.");
	string releaseId = github.CreateRelease(tag, "Release " + version, notes, true);
	if (releaseId == "")
		Msg.PrintAndAbort("The GitHub release " + tag + " was not created: " + github.LastError);
	Msg.Print("GitHub release " + tag + ": id " + releaseId + ".");
	VerifyPackages(version, PendingCommit());
	if (!github.UploadAssets(releaseId, Packages()))
		Msg.PrintAndAbort("The packages were not uploaded: " + github.LastError + ". Run 'mkb release' again to finish.");
	Msg.Print("Packages uploaded.");
	if (!github.PublishRelease(releaseId))
		Msg.PrintAndAbort("The GitHub release " + tag + " was not published: " + github.LastError + ". Run 'mkb release' again to finish.");
	Msg.Print("GitHub release " + tag + " published.");
}

/// <summary>
/// Opens the next changes: a new unreleased section at the top of changelog.md, committed and pushed.
/// Done already when the first section is the unreleased one.
/// </summary>
void ReopenChangelog(string version) {
	Stage("Next changes");
	string text = Files.ReadTextFile("changelog.md");
	string reopened = ReopenedText(text);
	if (text != reopened && !Files.WriteTextFile("changelog.md", reopened))
		Msg.PrintAndAbort("changelog.md not written: " + Files.LastError.Message);
	CommitChangelog(version, ReopenSubject);
	if (!Git.Status("."))
		Msg.PrintAndAbort("Cannot check main: " + Git.LastError.Message);
	if (Git.LastStatus.Ahead > 0 && !Git.Push("."))
		Msg.PrintAndAbort("The push of main failed: " + Git.LastError.Message);
}

// ------------------------------------------------------------------------------------------------
// The version
// ------------------------------------------------------------------------------------------------

/// <summary>True once 'restart' discarded the release in progress (with check: as if discarded, the state kept).</summary>
bool Discarded = false;

/// <summary>Identifies the complete set of tested packages, in upload order.</summary>
string ReleaseState(string version, string commit) {
	var lines = new List<string> { version, commit };
	foreach (string file in Packages()) {
		string hash = Files.Hash(file);
		if (hash == "")
			Msg.PrintAndAbort("Cannot verify package " + file + ": " + Files.LastError);
		lines.Add(Path.GetFileName(file) + "\t" + new FileInfo(file).Length + "\t" + hash);
	}
	return string.Join("\n", lines) + "\n";
}

void SaveReleaseState(string version, string commit) {
	string state = ReleaseState(version, commit);
	string temp = StateFile + "." + Guid.NewGuid().ToString("N");
	try {
		if (!Files.WriteTextFile(temp, state))
			Msg.PrintAndAbort("Cannot save the release checkpoint: " + Files.LastError);
		File.Move(temp, StateFile);
		Discarded = false;
	} finally {
		if (Files.Exists(temp))
			Files.Delete(temp);
	}
}

void VerifyPackages(string version, string commit) {
	string expected = Files.ReadTextFile(StateFile).ToString().Replace("\r\n", "\n");
	if (expected != ReleaseState(version, commit))
		Msg.PrintAndAbort("The packages differ from the checkpoint or it predates package verification. Restore the original packages or run 'mkb release restart'.");
}

void DeleteReleaseState() {
	if (!Files.Delete(StateFile))
		Msg.PrintAndAbort("Cannot remove the release checkpoint: " + Files.LastError);
}

/// <summary>The version of a public release in progress (its packages built), or empty.</summary>
string PendingRelease() {
	string version = StateLine(0);
	if (!Discarded && Files.Exists(StateFile) && version == "")
		Msg.PrintAndAbort("The release checkpoint is empty or unreadable. Recover it or run 'mkb release restart'.");
	return version;
}

/// <summary>The commit the packages of the release in progress were built from, or empty.</summary>
string PendingCommit() {
	return StateLine(1);
}

/// <summary>A line of the state file: the version, then the commit built.</summary>
string StateLine(int index) {
	if (Discarded || !Files.Exists(StateFile))
		return "";
	string[] lines = Files.ReadTextFile(StateFile).ToString().Split('\n').Select(l => l.Trim()).ToArray();
	return index < lines.Length ? lines[index] : "";
}

/// <summary>"Major.Minor" from src/version.cs.</summary>
string MajorMinor() {
	string content = Files.ReadTextFile("src/version.cs");
	return ExtractBetween(content, "public static string Major = \"", "\";") + "." + ExtractBetween(content, "public static string Minor = \"", "\";");
}

/// <summary>
/// Stamps the version number into the sources before building: backs up src/version.cs, replaces
/// the [BUILD] placeholder with a new build number and writes the full version (major.minor.build)
/// to the version file. RestoreVersionFile() puts the placeholder back.
/// </summary>
/// <returns>The version.</returns>
string StampVersion() {
	string file = "src/version.cs";
	string content = Files.ReadTextFile(file);
	if (!content.Contains("[BUILD]"))
		Msg.PrintAndAbort("src/version.cs has no [BUILD] placeholder: a stamped copy was committed.");
	// Keep the source recoverable even if a version write fails.
	string build = GenVersionBuildNumber(DateTime.UtcNow.Year);
	string version = MajorMinor() + "." + build;
	if (Files.Exists(file + ".bak") || !Files.Copy(file, file + ".bak", false))
		Msg.PrintAndAbort("Cannot back up " + file + ": " + Files.LastError);
	if (!Files.WriteTextFile(file, content.Replace("[BUILD]", build)) || !Files.WriteTextFile(VersionFile, version)) {
		string reason = Files.LastError.Message;
		RestoreVersionFile();
		Msg.PrintAndAbort("Cannot stamp version: " + reason);
	}
	return version;
}

/// <summary>
/// Restores src/version.cs from the backup StampVersion() made, leaving the [BUILD] placeholder in
/// place for the next build.
/// </summary>
void RestoreVersionFile() {
	string file = "src/version.cs";
		string backup = file + ".bak";
		if (!Files.Copy(backup, file, false) || !Files.Compare(backup, file, Files.CompareOptions.CompareContents))
			Msg.PrintAndAbort("Cannot restore " + file + " from " + backup + ". Backup retained. " + Files.LastError);
		if (!Files.Delete(backup))
			Msg.PrintAndAbort("Restored " + file + " but could not remove its backup: " + Files.LastError);
}

/// <summary>
/// A build killed before it restored src/version.cs left it stamped: restored first, only when the
/// file is still that stamped copy of the backup. A file edited since is never overwritten, and with
/// check nothing is restored or deleted.
/// </summary>
void RecoverVersionFile(bool checkOnly) {
	string file = "src/version.cs";
	if (!Files.Exists(file + ".bak"))
		return;
	string backup = Files.ReadTextFile(file + ".bak").ToString();
	string current = Files.Exists(file) ? Files.ReadTextFile(file).ToString() : "";
	// The stamped copy: the backup with a build number in place of the placeholder
	bool stamped = backup.Contains("[BUILD]") && (current == backup || Regex.IsMatch(current, "^" + Regex.Escape(backup).Replace(Regex.Escape("[BUILD]"), @"\d+") + "$"));
	if (checkOnly) {
		Msg.PrintWarning(file + ".bak was left by a build that did not finish" + (stamped ? ": the release restores it" : ", and " + file + " was edited since: the release stops until one of them is kept") + " (check only: nothing restored).");
		return;
	}
	if (!stamped)
		Msg.PrintAndAbort(file + ".bak was left by a build that did not finish, and " + file + " is not its stamped copy (edited since): compare them, keep the right one and delete " + file + ".bak.");
	Msg.PrintWarning(file + " was left stamped by a build that did not finish: restored.");
	RestoreVersionFile();
}

// ------------------------------------------------------------------------------------------------
// Helpers
// ------------------------------------------------------------------------------------------------

/// <summary>Prints the title of a stage.</summary>
void Stage(string title) {
	Msg.Print("");
	Msg.Print("-- " + title);
}

/// <summary>
/// Returns the text found between the first occurrence of the given start and end markers.
/// </summary>
/// <param name="text">Text to search in.</param>
/// <param name="start">Marker that precedes the wanted fragment.</param>
/// <param name="end">Marker that follows the wanted fragment.</param>
/// <returns>The fragment between both markers, or an empty string if either is not found.</returns>
string ExtractBetween(string text, string start, string end) {
	int startIndex = text.IndexOf(start);
	if (startIndex == -1) return "";
	startIndex += start.Length;
	int endIndex = text.IndexOf(end, startIndex);
	if (endIndex == -1) return "";
	return text.Substring(startIndex, endIndex - startIndex);
}

/// <summary>
/// The text of a Markdown section: from the line after its heading to the next heading of the same
/// level or above, or the end. The heading is matched at the start of a line, the case ignored.
/// </summary>
/// <returns>The text, empty when the heading is not there.</returns>
string Section(string text, string heading) {
	Match m = Regex.Match(text, "^" + Regex.Escape(heading) + "[ \\t]*\\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
	if (!m.Success)
		return "";
	int start = text.IndexOf('\n', m.Index);
	if (start < 0)
		return "";
	string level = heading.Substring(0, heading.IndexOf(' ') + 1);
	string next = "^#{1," + (level.Length - 1) + "} ";
	Match end = Regex.Match(text.Substring(start + 1), next, RegexOptions.Multiline);
	return end.Success ? text.Substring(start + 1, end.Index) : text.Substring(start + 1);
}

/// <summary>
/// The release notes of a version: the section of changelog.md under its heading "## [version]",
/// which the release dates from the unreleased section. Empty when the heading is not there.
/// </summary>
/// <param name="version">Version number to look for.</param>
/// <returns>The release notes for that version, or an empty string if not found.</returns>
string GetReleaseNotes(string version) {
	if (!Files.Exists("changelog.md")) return "";
	return Section(Files.ReadTextFile("changelog.md"), "## [" + version + "]").Trim();
}
