// Exercise release recovery in a local repository, with no remote or publication.
#load "../../kombine.csx"
#load "../mkb.results.csx"
#load "../../extensions/dotnet.doc.csx"
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Kltv.Kombine.Api;
using static Kltv.Kombine.Api.Statics;

int verify(string[] args) {
	int failures = 0;
	void Check(bool ok, string description) {
		TestResult(ok ? "OK" : "FAILED", description);
		Msg.Print(description + (ok ? " OK" : " FAILED"));
		if (!ok)
			failures++;
	}
	bool Refused(Action action) {
		try {
			action();
			return false;
		} catch (Kltv.Kombine.ScriptAbortException) {
			return true;
		}
	}
	string LocalGit(params string[] command) {
		var options = new[] { "-c", "user.name=Kombine Test", "-c", "user.email=test@kombine.local", "-c", "commit.gpgSign=false" };
		var result = new Tool().CommandSync("git", options.Concat(command).ToArray());
		if (result.ExitCode != 0)
			Msg.PrintAndAbort("Local Git fixture failed: " + string.Concat(result.Stderr));
		return string.Concat(result.Stdout).Trim();
	}

	TestGroup("Parsers");
	var yaml = Yaml.LoadFile("implicit.yml");
	Check(yaml?.Value is List<Yaml.YamlObject> objects && objects.Count == 1, "Implicit YAML document");
	string xml = Path.GetFullPath("inline.xml");
	string sandbox = Path.GetFullPath(".tmp.release-" + Guid.NewGuid().ToString("N"));
	if (!Folders.Create(sandbox) || !Folders.SetCurrentFolder(sandbox))
		Msg.PrintAndAbort("Cannot enter the release test folder");
	try {
		XmlToMarkdown.Convert(xml, "doc.md");
		Check(Files.ReadTextFile("doc.md").ToString().Contains("Use VALUE."), "Inline code in documentation");
		TestGroup("Release recovery");
		LocalGit("init", "-q");
		Files.WriteTextFile("changelog.md", "## [unreleased]\n");
		LocalGit("add", "changelog.md");
		LocalGit("commit", "-qm", "build");
		string built = LocalGit("rev-parse", "HEAD");
		const string version = "1.2.3";
		const string subject = "Release 1.2.3";
		Files.WriteTextFile("changelog.md", "## [1.2.3]\n");
		LocalGit("commit", "-qam", subject);
		string release = LocalGit("rev-parse", "HEAD");
		Check(ChangelogCommit(release, built, subject), "Accept the release changelog commit");
		Files.WriteTextFile("changed.c", "int changed;");
		LocalGit("add", "changed.c");
		LocalGit("commit", "--amend", "-qm", subject);
		LocalGit("tag", "Release-" + version);
		Check(!ChangelogCommit(LocalGit("rev-parse", "HEAD"), built, subject), "Reject a release commit with code changes");

		Folders.Create(PackageFolder);
		foreach (string file in Packages())
			Files.WriteTextFile(file, "original");
		Discarded = true;
		SaveReleaseState(version, built);
		Check(PendingCommit() == built, "Checkpoint visible after restart");
		VerifyPackages(version, built);
		Check(Refused(() => CheckResumedSource(version)), "Reject an unrelated tag on resume");
		Files.WriteTextFile(Packages()[0], "modified");
		Check(Refused(() => VerifyPackages(version, built)), "Reject a same-size package replacement");
		Files.Delete(Packages()[0]);
		Check(Refused(() => VerifyPackages(version, built)), "Reject missing packages");
		DeleteReleaseState();
		Check(PendingRelease() == "", "Checkpoint removed on completion");

		Folders.Create("src");
		Files.WriteTextFile("src/version.cs", "stamped");
		Files.WriteTextFile("src/version.cs.bak", "original");
		if (Host.IsWindows()) {
			using (var held = new FileStream("src/version.cs", FileMode.Open, FileAccess.Read, FileShare.None))
				Check(Refused(RestoreVersionFile) && Files.Exists("src/version.cs.bak"), "Keep backup after failed restore");
		}
		RestoreVersionFile();
		Check(Files.ReadTextFile("src/version.cs").ToString() == "original" && !Files.Exists("src/version.cs.bak"), "Restore original before deleting backup");
	} finally {
		Folders.CurrentFolderPop();
		Folders.Delete(sandbox, true);
	}
	return failures;
}
