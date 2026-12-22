/*---------------------------------------------------------------------------------------------------------

	Kombine GitHub Extension Example

	(C)Kollective Networks 2026

	Test of the GitHub extension (extensions/github.csx), by groups:

		[1/5] Sign-in             the order of the sources: the script's Token, Auth = Explicit, GH_TOKEN
		                          (git is not asked), GH_TOKEN never taken for another host and
		                          GH_ENTERPRISE_TOKEN there, the account pinned in a repository whose helper
		                          gives a token (git credential fill, only "get" asked, nothing stored),
		                          a pinned account with no token anywhere but gh's own, no pinned account
		[2/5] Errors              no route is Network, never NotFound; a write without a credential sends
		                          nothing; the token never in LastError
		[3/5] Anonymous reads     a public repository (kltv.kombine) read with no token: access, refs, an
		                          annotated tag to its commit, history, files, releases, an asset
		                          downloaded, a CI run of a public repository with workflows
		                          (actions/checkout), a pull request that does not exist
		[4/5] Writes              with the token of kltv_token, on the private test repository
		                          (kltv.kombine.test.repo): a branch, a file created then updated, a file
		                          over 1 MB read back (raw), an annotated tag, a tag naming a tree (no
		                          commit), a pull request with its body from a file, a draft release with an
		                          asset uploaded and downloaded back (a file named like the download's
		                          temporary left alone), published; ExitOnError keeping a 404 as NotFound;
		                          WaitForRun keeping its deadline; what the run created (a name of its own)
		                          deleted at the end. Skipped without kltv_token
		[5/5] Release verbs       CreateRelease, UploadAssets and PublishRelease fail before sending
		                          anything without a credential

	The groups that need GitHub are skipped without network, or when the anonymous rate limit (60
	calls an hour) is spent. The sign-in checks of gh's account follow what gh has on this machine.

		mkb test     runs every group

---------------------------------------------------------------------------------------------------------*/
#load "extensions/github.csx"

// Remember, this is just used for intellisense, nothing else
#r "../../../out/bin/win-x64/debug/mkb.dll"
// The results of the checks, for the examples runner
#load "mkb.results.csx"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using System;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Collections.Generic;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

int passed = 0;
int failed = 0;
int skipped = 0;
string Sandbox = ".tmp.github";
string PublicOwner = "kollective-networks";
string PublicRepo = "kltv.kombine";
string TestRepo = "kltv.kombine.test.repo";
string ReleaseTag = "Release-1.8.26511000";
string ReleaseCommit = "46bb2f70d4e22dad1e3a2c224a8ffb32e31281b6";
string PinnedAccount = "kombine-test-account";
// Set by the network probe
bool online = false;
string offlineReason = "";

/// <summary>
/// Runs every group.
/// </summary>
int test(string[] args){
	Msg.Print("----------------------------------------------------------");
	Msg.BeginIndent();
	Msg.Print("-Testing the GitHub extension");
	Msg.BeginIndent();
	RemoveSandbox();
	Folders.Create(Sandbox);
	Probe();
	Dictionary<string, string> environment = Env.Snapshot();
	try {
		TestSignIn();
		TestErrors();
		TestAnonymousReads();
		TestWrites();
		TestReleaseVerbs();
	} finally {
		Env.Restore(environment);
	}
	int total = passed + failed;
	TestSummary(passed, failed, skipped);
	Msg.EndIndent();
	Msg.EndIndent();
	RemoveSandbox();
	Msg.Print("----------------------------------------------------------");
	Msg.Print("");
	if (failed != 0){
		Msg.PrintError($"GitHub extension tests failed: {failed} of {total}");
		return 1;
	}
	return 0;
}

/// <summary>
/// One anonymous call tells whether GitHub can be reached and the anonymous limit is not spent.
/// </summary>
void Probe(){
	// Any answer, a spent rate limit included, means GitHub can be reached
	Github g = new Github { Auth = GithubAuth.Explicit };
	g.CanRead(PublicOwner, PublicRepo);
	online = g.LastError.Kind != GithubErrorKind.Network;
	if (!online)
		offlineReason = "GitHub cannot be reached: " + g.LastError;
}

/// <summary>
/// Removes the sandbox, git's read only object files included.
/// </summary>
void RemoveSandbox(){
	if (!Folders.Exists(Sandbox))
		return;
	// File attributes: the API has no call for them
	foreach (string file in Directory.EnumerateFiles(Sandbox, "*", SearchOption.AllDirectories))
		File.SetAttributes(file, FileAttributes.Normal);
	Folders.Delete(Sandbox, true);
}

/// <summary>
/// The anonymous calls left this hour and when they reset, from /rate_limit, which does not count
/// against the limit. -1 when it cannot be read.
/// </summary>
int AnonymousCallsLeft(out string reset){
	reset = "";
	string text = Http.GetDocument("https://api.github.com/rate_limit", new Dictionary<string, string> { { "User-Agent", "KombineBuildEngine/" + MkbVersionShort() } });
	if (text.Length == 0)
		return -1;
	using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(text);
	System.Text.Json.JsonElement core = doc.RootElement.GetProperty("resources").GetProperty("core");
	reset = DateTimeOffset.FromUnixTimeSeconds(core.GetProperty("reset").GetInt64()).UtcDateTime.ToString("HH:mm") + " UTC";
	return core.GetProperty("remaining").GetInt32();
}

// ------------------------------------------------------------------------------------------------
// [1/5] Sign-in
// ------------------------------------------------------------------------------------------------

void TestSignIn(){
	Banner("[1/5] Sign-in");
	Env.Remove("GH_TOKEN");
	Env.Remove("GITHUB_TOKEN");

	Github byScript = new Github { Token = "kombine-test-script-token" };
	Check("Token set by the script", byScript.AuthSource + ", " + Show(byScript.GetToken() == "kombine-test-script-token"), "Token, true");

	Env.Set("GH_TOKEN", "kombine-test-env-token");
	Github explicitAuth = new Github { Auth = GithubAuth.Explicit };
	Check("Explicit ignores GH_TOKEN", explicitAuth.AuthSource + ", " + Show(explicitAuth.GetToken() == ""), "Anonymous, true");

	// A repository pinning an account, its helper logging what git asks it
	string pinned = PinnedRepository("pinned", true);
	Github fromEnv = new Github { AuthRepository = pinned };
	Check("GH_TOKEN", fromEnv.AuthSource + ", " + Show(fromEnv.GetToken() == "kombine-test-env-token"), "Environment, true");
	Check("git not asked with GH_TOKEN", Show(Files.Exists(Path.Combine(pinned, "helper.calls"))), "false");
	Env.Remove("GH_TOKEN");
	Env.Set("GITHUB_TOKEN", "kombine-test-github-token");
	Github fromGithubToken = new Github { AuthRepository = pinned };
	Check("GITHUB_TOKEN", fromGithubToken.AuthSource + ", " + Show(fromGithubToken.GetToken() == "kombine-test-github-token"), "Environment, true");
	// Another host (Enterprise): the github.com variables are never its token, GH_ENTERPRISE_TOKEN is
	Env.Set("GH_TOKEN", "kombine-test-env-token");
	Env.Remove("GH_ENTERPRISE_TOKEN");
	Env.Remove("GITHUB_ENTERPRISE_TOKEN");
	Github enterprise = new Github { Host = "ghe.kombine-test.invalid", AuthRepository = PlainRepository("enterprise") };
	Check("GH_TOKEN not taken for another host", Show(enterprise.AuthSource != GithubAuthSource.Environment) + ", " + Show(enterprise.GetToken() != "kombine-test-env-token"), "true, true");
	Env.Set("GH_ENTERPRISE_TOKEN", "kombine-test-enterprise-token");
	Github byEnterprise = new Github { Host = "ghe.kombine-test.invalid", AuthRepository = PlainRepository("enterprise2") };
	Check("GH_ENTERPRISE_TOKEN for another host", byEnterprise.AuthSource + ", " + Show(byEnterprise.GetToken() == "kombine-test-enterprise-token"), "Environment, true");
	Env.Remove("GH_TOKEN");
	Env.Remove("GH_ENTERPRISE_TOKEN");
	Env.Remove("GITHUB_TOKEN");

	string ghLogin = GhLogin();
	if (!online){
		EndBanner();
		Skip("[1/5] account checks", offlineReason);
		return;
	}

	// The pinned account: git gives its token, which GitHub refuses (it is not a real one)
	Github fromGit = new Github { AuthRepository = pinned };
	string token = fromGit.GetToken();
	Check("pinned account, git gives a token", fromGit.AuthSource.ToString(), "GitCredential");
	Check("its account check fails", fromGit.LastError.Kind + ", " + Show(fromGit.LastError.Message.Contains("GitCredential")) + ", token " + Show(token == ""), "Unauthorized, true, token true");
	Check("the token not in LastError", Show(fromGit.LastError.ToString().Contains("kombine-test-helper-token")), "false");
	Check("git asked only to get", Calls(pinned), "get");

	// The pinned account with no token from git: gh for that account, then gh's active account
	string bare = PinnedRepository("pinned.nothing", false);
	Github fromGh = new Github { AuthRepository = bare };
	string ghToken = fromGh.GetToken();
	Check("git asked only to get", Calls(bare), "get");
	if (ghLogin.Length > 0){
		Check("gh's account differs: refused", fromGh.AuthSource + ", " + fromGh.LastError.Kind + ", token " + Show(ghToken == ""), "GhActive, Unauthorized, token true");
		Check("both accounts named", Show(fromGh.LastError.Message.Contains(PinnedAccount) && fromGh.LastError.Message.Contains(ghLogin)), "true");
	} else {
		Check("no token anywhere: anonymous", fromGh.AuthSource + ", " + Show(ghToken == ""), "Anonymous, true");
	}

	// No pinned account: gh's active account when there is one
	string plain = PlainRepository("plain");
	Github fromActive = new Github { AuthRepository = plain };
	if (ghLogin.Length > 0)
		Check("no pinned account: gh's account", fromActive.AuthSource + ", " + Show(fromActive.Login == ghLogin), "GhActive, true");
	else
		Check("no pinned account, no gh: anonymous", fromActive.AuthSource.ToString(), "Anonymous");
	EndBanner();
}

/// <summary>
/// A repository pinning the test account, its helpers reset, then a helper that logs each operation
/// git asks of it into helper.calls and, when giving, answers a token for "get".
/// </summary>
string PinnedRepository(string name, bool giving){
	string repo = Path.GetFullPath(Path.Combine(Sandbox, name));
	Folders.Create(repo);
	RawGit(repo, "init", "-q");
	RawGit(repo, "config", "credential.https://github.com.username", PinnedAccount);
	RawGit(repo, "config", "--add", "credential.helper", "");
	string helper = giving
		? "!f() { echo \"$1\" >> helper.calls; test \"$1\" = get && echo password=kombine-test-helper-token; }; f"
		: "!f() { echo \"$1\" >> helper.calls; }; f";
	RawGit(repo, "config", "--add", "credential.helper", helper);
	return repo;
}

/// <summary>A repository with nothing pinned.</summary>
string PlainRepository(string name){
	string repo = Path.GetFullPath(Path.Combine(Sandbox, name));
	Folders.Create(repo);
	RawGit(repo, "init", "-q");
	return repo;
}

/// <summary>The operations the helper of a fixture repository was asked, in order.</summary>
string Calls(string repo){
	string file = Path.Combine(repo, "helper.calls");
	if (!Files.Exists(file))
		return "(none)";
	return string.Join(",", Files.ReadTextFile(file).ToString().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
}

/// <summary>The login of gh's active account on this machine, empty when gh is missing or signed out.</summary>
string GhLogin(){
	Github probe = new Github { AuthRepository = PlainRepository("gh.probe") };
	if (probe.AuthSource != GithubAuthSource.GhActive)
		return "";
	return online ? probe.Login : "";
}

// ------------------------------------------------------------------------------------------------
// [2/5] Errors
// ------------------------------------------------------------------------------------------------

void TestErrors(){
	Banner("[2/5] Errors");
	Github nowhere = new Github { Auth = GithubAuth.Explicit, Host = "kombine-test.invalid", Timeout = 15000 };
	bool readable = nowhere.CanRead("foo", "bar");
	Check("no route: Network, not NotFound", Show(readable) + ", " + nowhere.LastError.Kind, "false, Network");
	Check("the address of the Enterprise API", Show(nowhere.LastError.Url.StartsWith("https://kombine-test.invalid/api/v3/repos/foo/bar")), "true");
	nowhere.Token = "fixture";
	string firstLogin = nowhere.Login;
	nowhere.CanRead("foo", "bar");
	string secondLogin = nowhere.Login;
	Check("failed login retried", Show(firstLogin == "" && secondLogin == "" && nowhere.LastError.Url.EndsWith("/user")), "true");
	Github anonymous = new Github { Auth = GithubAuth.Explicit, Owner = "foo", Repository = "bar" };
	string sha = anonymous.PutFile("a.txt", "main", "text", "message");
	Check("a write without a credential", Show(sha == null) + ", " + anonymous.LastError.Kind + ", status " + anonymous.LastError.Status, "true, Unauthorized, status 0");
	if (!online){
		EndBanner();
		Skip("[2/5] answers of GitHub", offlineReason);
		return;
	}
	Github secret = new Github { Token = "kombine-secret-0123456789" };
	GithubUser? user = secret.GetUser();
	Check("a refused token", Show(user == null) + ", " + secret.LastError.Kind, "true, Unauthorized");
	Check("the token not in LastError", Show(secret.LastError.ToString().Contains("kombine-secret-0123456789")), "false");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [3/5] Anonymous reads
// ------------------------------------------------------------------------------------------------

void TestAnonymousReads(){
	Banner("[3/5] Anonymous reads (" + PublicOwner + "/" + PublicRepo + ")");
	if (!online){
		EndBanner();
		Skip("[3/5]", offlineReason);
		return;
	}
	// The group makes about 25 anonymous calls, of the 60 GitHub allows an hour
	int left = AnonymousCallsLeft(out string reset);
	if (left >= 0 && left < 30){
		EndBanner();
		Skip("[3/5]", left + " anonymous calls left this hour, the group needs about 25: again after " + reset);
		return;
	}
	Github g = new Github { Auth = GithubAuth.Explicit, Owner = PublicOwner, Repository = PublicRepo };
	Check("AuthSource", g.AuthSource.ToString(), "Anonymous");
	Check("CanRead", Show(g.CanRead(PublicOwner, PublicRepo)), "true");
	bool missingRepo = g.CanRead(PublicOwner, "kombine-no-such-repository");
	Check("CanRead, missing: false, no error", Show(missingRepo) + ", " + g.LastError.Kind, "false, None");

	string? main = g.GetBranchCommit("main");
	Check("GetBranchCommit main", Show(main != null && main.Length == 40), "true");
	string? noBranch = g.GetBranchCommit("kombine-no-such-branch");
	Check("GetBranchCommit, missing: null", Show(noBranch == null) + ", " + g.LastError.Kind, "true, None");

	List<string>? tags = g.ListTags("Release-1.8");
	Check("ListTags with a prefix", Show(tags != null && tags.Contains(ReleaseTag) && tags.All(t => t.StartsWith("Release-1.8"))), "true");
	Check("GetTagCommit, annotated", g.GetTagCommit(ReleaseTag) ?? g.LastError, ReleaseCommit);
	g.GetTagCommit("kombine-no-such-tag");
	Check("GetTagCommit, missing", g.LastError.Kind.ToString(), "NotFound");

	GithubCommit? commit = g.GetCommit(ReleaseCommit.Substring(0, 7));
	Check("GetCommit by short SHA", commit == null ? g.LastError : commit.Sha + ", " + commit.Message.Trim(), ReleaseCommit + ", Release 1.8.26511000");
	List<GithubFileChange>? files = g.GetCommitFiles(ReleaseCommit);
	Check("GetCommitFiles", files == null ? g.LastError : string.Join(",", files.Select(f => f.Path + ":" + f.Status)), "changelog.md:modified");
	GithubComparison? cmp = g.Compare("Release-1.7.26474706", ReleaseTag);
	Check("Compare", cmp == null ? g.LastError : cmp.Status + ", " + Show(cmp.AheadBy > 0 && cmp.Commits.Count == cmp.AheadBy) + ", " + Show(cmp.Commits.Count > 0 && cmp.Commits.Last().Sha == ReleaseCommit), "ahead, true, true");
	if (commit != null){
		List<GithubCommit>? history = g.ListCommits(null, "changelog.md", commit.Date);
		Check("ListCommits by path, since a date", Show(history != null && history.Any(c => c.Sha == ReleaseCommit) && history.All(c => c.Date >= commit.Date)), "true");
	}
	List<GithubCommit>? two = g.ListCommits("main", null, null, 2);
	Check("ListCommits, a limit", two == null ? g.LastError : two.Count.ToString(), "2");

	GithubFile? file = g.GetFile("changelog.md", ReleaseTag);
	Check("GetFile at a tag", file == null ? g.LastError : Show(file.Content.StartsWith("## [1.8.26511000]") && file.Sha.Length == 40), "true");
	GithubFile? noFile = g.GetFile("kombine-no-such-file.md", ReleaseTag);
	Check("GetFile, missing: NotFound", Show(noFile == null) + ", " + g.LastError.Kind, "true, NotFound");

	List<GithubRelease>? releases = g.ListReleases(false, false);
	GithubRelease? release = releases?.FirstOrDefault(r => r.Tag == ReleaseTag);
	Check("ListReleases, the release page", release == null ? g.LastError : release.Url, "https://github.com/" + PublicOwner + "/" + PublicRepo + "/releases/tag/" + ReleaseTag);
	Check("GetReleaseID", Show(release != null && g.GetReleaseID(ReleaseTag) == release.Id), "true");
	string folder = Path.Combine(Sandbox, "download");
	string? asset = g.DownloadAsset(ReleaseTag, "kombine.ref.zip", folder);
	Check("DownloadAsset", asset == null ? g.LastError : Show(Files.Exists(asset)) + ", " + new FileInfo(asset).Length, "true, " + (release != null && release.Assets.ContainsKey("kombine.ref.zip") ? release.Assets["kombine.ref.zip"].Size : -1));
	string? wrong = g.DownloadAsset(ReleaseTag, "kombine.no.such.asset.zip", folder);
	Check("DownloadAsset, wrong name", Show(wrong == null) + ", " + g.LastError.Kind + ", " + Show(g.LastError.Message.Contains("kombine.no.such.asset.zip")) + ", file " + Show(Files.Exists(Path.Combine(folder, "kombine.no.such.asset.zip"))), "true, NotFound, true, file false");
	Check("no partial file left", string.Join(",", Directory.GetFiles(folder).Select(Path.GetFileName)), "kombine.ref.zip");

	GithubRun? run = g.GetLatestRun("test.yml", "main", "push", "actions", "checkout");
	Check("GetLatestRun (actions/checkout)", run == null ? (g.LastError.IsError ? g.LastError : "(none)") : Show(run.Id > 0 && run.Status.Length > 0 && run.HeadSha.Length == 40), "true");
	GithubRun? noRun = g.GetLatestRun("test.yml", "kombine-no-such-branch", "push", "actions", "checkout");
	Check("GetLatestRun, none: null", Show(noRun == null) + ", " + g.LastError.Kind, "true, None");
	GithubPullRequest? noPull = g.FindPullRequest("kombine-no-such-branch");
	Check("FindPullRequest, none: null", Show(noPull == null) + ", " + g.LastError.Kind, "true, None");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [4/5] Writes
// ------------------------------------------------------------------------------------------------

void TestWrites(){
	Banner("[4/5] Writes (" + PublicOwner + "/" + TestRepo + ")");
	string token = Env.Get("kltv_token").ToString();
	if (token.Length == 0){
		EndBanner();
		Skip("[4/5]", "not configured: set kltv_token, a GitHub token for " + PublicOwner + "/" + TestRepo);
		return;
	}
	if (!online){
		EndBanner();
		Skip("[4/5]", offlineReason);
		return;
	}
	// The fixtures the extension has no verb for (a tag naming a tree) and the cleanup go through Http
	Dictionary<string, string> headers = new Dictionary<string, string> {
		{ "Accept", "application/vnd.github+json" },
		{ "Authorization", "Bearer " + token },
		{ "X-GitHub-Api-Version", "2022-11-28" },
		{ "User-Agent", "KombineBuildEngine/" + MkbVersionShort() }
	};
	string api = "https://api.github.com/repos/" + PublicOwner + "/" + TestRepo;
	Github g = new Github { Owner = PublicOwner, Repository = TestRepo, Token = token };
	// A name of this run alone: two runs at the same second never share a branch or a tag
	string name = "kombine-test-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
	string path = name + "/note.txt";
	string releaseId = "";
	// What this run created: only that is deleted at the end
	bool branchMade = false;
	bool tagMade = false;
	bool treeTagMade = false;
	Check("AuthSource, Login", g.AuthSource + ", " + Show(g.Login.Length > 0), "Token, true");
	try {
		string? main = g.GetBranchCommit("main");
		Check("GetBranchCommit main", Show(main != null), "true");
		if (main == null)
			return;
		branchMade = g.CreateBranch(name, main);
		Check("CreateBranch", Show(branchMade), "true");
		if (!branchMade)
			return;
		g.CreateBranch(name, main);
		Check("CreateBranch again: Conflict", g.LastError.Kind.ToString(), "Conflict");

		string? first = g.PutFile(path, name, "one\n", "Create a note");
		Check("PutFile creates", Show(first != null && first.Length == 40), "true");
		string? second = g.PutFile(path, name, "two\n", "Update the note");
		Check("PutFile updates", Show(second != null && second != first), "true");
		Check("GetFile on the branch", g.GetFile(path, name)?.Content ?? g.LastError, "two\n");
		if (first == null || second == null)
			return;
		Check("GetCommitFiles: added", string.Join(",", (g.GetCommitFiles(first) ?? new List<GithubFileChange>()).Select(f => f.Path + ":" + f.Status)), path + ":added");
		Check("GetCommitFiles: modified", string.Join(",", (g.GetCommitFiles(second) ?? new List<GithubFileChange>()).Select(f => f.Path + ":" + f.Status)), path + ":modified");
		GithubComparison? cmp = g.Compare("main", name);
		Check("Compare main...branch", cmp == null ? g.LastError : cmp.Status + " " + cmp.AheadBy + ", " + string.Join(",", cmp.Commits.Select(c => c.Sha == first ? "first" : c.Sha == second ? "second" : "?")), "ahead 2, first,second");
		Check("ListCommits of a path", string.Join(",", (g.ListCommits(name, path) ?? new List<GithubCommit>()).Select(c => c.Message)), "Update the note,Create a note");

		// A file over 1 MB: the contents API gives no content (encoding none), the extension reads it raw
		string large = string.Concat(Enumerable.Repeat("0123456789abcdef\n", 70000));
		string? largeCommit = g.PutFile(name + "/large.txt", name, large, "Add a file over 1 MB");
		Check("PutFile over 1 MB", Show(largeCommit != null), "true");
		GithubFile? largeFile = g.GetFile(name + "/large.txt", name);
		Check("GetFile over 1 MB", largeFile == null ? g.LastError : Show(largeFile.Content == large) + ", " + largeFile.Content.Length, "true, " + large.Length);

		// ExitOnError: the abort carries the error of the answer, a 404 stays NotFound
		g.ExitOnError = true;
		string aborted = "no abort";
		try {
			g.GetFile(name + "/kombine-no-such-file.txt", name);
		} catch (Exception e) {
			aborted = e.GetType().Name;
		}
		g.ExitOnError = false;
		Check("ExitOnError keeps the error", aborted + ", " + g.LastError.Kind + ", " + g.LastError.Status, "ScriptAbortException, NotFound, 404");

		string? tagObject = g.CreateTag(name, second, "Annotated tag of the example");
		tagMade = tagObject != null;
		Check("CreateTag, annotated", Show(tagObject != null && tagObject != second), "true");
		Check("GetTagCommit follows it", g.GetTagCommit(name) ?? g.LastError, second);
		Check("ListTags", string.Join(",", g.ListTags(name) ?? new List<string>()), name);
		g.CreateTag(name, second, "again");
		Check("CreateTag again: Conflict", g.LastError.Kind.ToString(), "Conflict");
		// A tag may name a tree: that is no commit
		string commitJson = Http.GetDocument(api + "/git/commits/" + second, headers);
		string treeSha = commitJson.Length == 0 ? "" : System.Text.Json.JsonDocument.Parse(commitJson).RootElement.GetProperty("tree").GetProperty("sha").GetString() ?? "";
		treeTagMade = treeSha.Length > 0 && Http.PostDocument(api + "/git/refs", "{\"ref\":\"refs/tags/" + name + "-tree\",\"sha\":\"" + treeSha + "\"}", headers);
		Check("a tag naming a tree", Show(treeTagMade), "true");
		string? treeCommit = g.GetTagCommit(name + "-tree");
		Check("GetTagCommit, a tree: Invalid", Show(treeCommit == null) + ", " + g.LastError.Kind, "true, Invalid");

		GithubPullRequest? pull = g.CreatePullRequest("main", name, "Kombine example " + name, "", "pr.body.md");
		Check("CreatePullRequest, body from a file", pull == null ? g.LastError : Show(pull.Number > 0) + ", " + pull.State, "true, open");
		GithubPullRequest? found = g.FindPullRequest(name);
		Check("FindPullRequest", found == null ? g.LastError : Show(pull != null && found.Number == pull.Number) + ", " + found.State + ", merged " + Show(found.Merged), "true, open, merged false");
		g.CreatePullRequest("main", name, "Kombine example " + name, "again");
		Check("CreatePullRequest again: Invalid", g.LastError.Kind.ToString(), "Invalid");

		releaseId = g.CreateRelease(name, "Kombine example " + name, "Created by the example, deleted at its end.", true);
		Check("CreateRelease, draft", Show(releaseId.Length > 0), "true");
		// GitHub's list of releases shows a new draft a few seconds after its creation: asked again
		string foundId = "";
		DateTime listed = DateTime.UtcNow;
		for (int i = 0; i < 15 && foundId != releaseId && !g.LastError.IsError; i++){
			if (i > 0)
				System.Threading.Thread.Sleep(1000);
			foundId = g.GetReleaseID(name);
		}
		Msg.Print("the draft listed after " + (int)(DateTime.UtcNow - listed).TotalSeconds + " s", Msg.LogLevels.Verbose);
		Check("GetReleaseID finds the draft", foundId == releaseId ? "true" : "got '" + foundId + "' " + g.LastError, "true");
		Check("UploadAssets", Show(g.UploadAssets(releaseId, new string[] { "asset.txt" })), "true");
		Check("UploadAssets again: skipped", Show(g.UploadAssets(releaseId, new string[] { "asset.txt" })), "true");
		GithubRelease? draft = g.GetRelease(releaseId);
		Check("the asset, uploaded", draft != null && draft.Assets.TryGetValue("asset.txt", out GithubAsset? a) ? a.State : g.LastError, "uploaded");
		string folder = Path.Combine(Sandbox, "private");
		// A file of the folder named like the download's temporary file of earlier versions: never touched
		Folders.Create(folder);
		Files.WriteTextFile(Path.Combine(folder, ".asset.txt.download"), "a file of the folder");
		string? downloaded = g.DownloadAsset(name, "asset.txt", folder);
		Check("DownloadAsset, private draft", downloaded == null ? g.LastError : Show(Files.ReadTextFile(downloaded).ToString() == Files.ReadTextFile("asset.txt").ToString()), "true");
		g.DownloadAsset(name, "missing.txt", folder);
		Check("DownloadAsset, wrong name", g.LastError.Kind + ", " + string.Join(",", Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)), "NotFound, .asset.txt.download,asset.txt");
		Check("a file of the same name stays", Files.ReadTextFile(Path.Combine(folder, ".asset.txt.download")).ToString(), "a file of the folder");
		Check("PublishRelease", Show(g.PublishRelease(releaseId)) + ", draft " + Show(g.GetRelease(releaseId)?.Draft ?? true), "true, draft false");
		Check("RequireScopes", Show(g.RequireScopes("repo")) + ", " + g.LastError.Kind, "true, None");

		// WaitForRun on a branch with no run: it gives up at its deadline, not a whole interval later
		System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
		GithubRun? waited = g.WaitForRun("test.yml", "kombine-no-such-branch", 1000, 10000, "push", "actions", "checkout");
		long elapsed = watch.ElapsedMilliseconds;
		Check("WaitForRun keeps its deadline", Show(waited == null) + ", " + g.LastError.Kind + ", " + (elapsed < 4000 ? "within" : elapsed + " ms"), "true, Network, within");
		Check("Timeout given back", g.Timeout.ToString(), "30000");
	} finally {
		// What this run created: the release, the tags and the branch (which closes the pull request)
		if (releaseId.Length > 0)
			Http.DeleteDocument(api + "/releases/" + releaseId, headers);
		if (tagMade)
			Http.DeleteDocument(api + "/git/refs/tags/" + name, headers);
		if (treeTagMade)
			Http.DeleteDocument(api + "/git/refs/tags/" + name + "-tree", headers);
		if (branchMade) {
			Http.DeleteDocument(api + "/git/refs/heads/" + name, headers);
			Check("cleaned up", Show(g.GetBranchCommit(name) == null && !g.LastError.IsError), "true");
		}
		EndBanner();
	}
}

// ------------------------------------------------------------------------------------------------
// [5/5] Release verbs without a credential
// ------------------------------------------------------------------------------------------------

void TestReleaseVerbs(){
	Banner("[5/5] Release verbs without a credential");
	Github g = new Github { Auth = GithubAuth.Explicit, Owner = "foo", Repository = "bar" };
	string id = g.CreateRelease("v0", "v0", "notes");
	Check("CreateRelease", Show(id == "") + ", " + g.LastError.Kind + ", status " + g.LastError.Status, "true, Unauthorized, status 0");
	bool uploaded = g.UploadAssets("1", new string[] { "asset.txt" });
	Check("UploadAssets", Show(uploaded) + ", " + g.LastError.Kind + ", status " + g.LastError.Status, "false, Unauthorized, status 0");
	bool published = g.PublishRelease("1");
	Check("PublishRelease", Show(published) + ", " + g.LastError.Kind + ", status " + g.LastError.Status, "false, Unauthorized, status 0");

	var offline = new OfflineGithub { Owner = "local", Repository = "sample", Token = "fixture" };
	string[] paths = { "asset.txt" };
	offline.Size = new FileInfo(paths[0]).Length + 1;
	Check("wrong asset size", Show(offline.UploadAssets("1", paths)) + ", " + offline.LastError.Kind, "false, Conflict");
	offline.Size--;
	offline.Digest = "sha256:" + new string('0', 64);
	Check("wrong asset bytes", Show(offline.UploadAssets("1", paths)) + ", " + offline.LastError.Kind, "false, Conflict");
	offline.Digest = "sha256:" + Files.Hash(paths[0]);
	Check("matching asset", Show(offline.UploadAssets("1", paths)), "true");
	offline.Digest = "";
	Check("asset without digest checked by download", Show(offline.UploadAssets("1", paths)), "true");
	var blob = offline.GetFile("large", "moving");
	Check("content pinned to metadata", blob?.Sha + " " + blob?.Content, "original first");
	Check("no writes while verifying assets", offline.Writes.ToString(), "0");
	EndBanner();
}
// Return a different revision if the contents URL is requested twice.
class OfflineGithub : Github {
	public long Size;
	public string Digest = "";
	public int Writes;
	private bool moved;

	protected override HttpResponseMessage Send(HttpRequestMessage request, System.Threading.CancellationToken cancel) {
		string path = request.RequestUri!.AbsolutePath;
		if (request.Method != HttpMethod.Get)
			Writes++;
		HttpContent body;
		if (path.EndsWith("/releases/1"))
			body = new StringContent(System.Text.Json.JsonSerializer.Serialize(new {
				id = 1, assets = new[] { new { id = 2, name = "asset.txt", state = "uploaded", size = Size, digest = Digest } }
			}));
		else if (path.EndsWith("/assets/2"))
			body = new ByteArrayContent(File.ReadAllBytes("asset.txt"));
		else if (path.EndsWith("/git/blobs/original"))
			body = new StringContent("first");
		else if (path.EndsWith("/contents/large") && !moved) {
			moved = true;
			body = new StringContent("""{"path":"large","type":"file","encoding":"none","size":5,"sha":"original"}""");
		} else
			body = new StringContent("second");
		return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = body };
	}
}
// ------------------------------------------------------------------------------------------------
// ------------------------------------------------------------------------------------------------
// Helpers
// ------------------------------------------------------------------------------------------------

/// <summary>
/// Runs a raw git command for the fixtures (init, config): the extension has no verb for them.
/// Nothing printed; false when git fails.
/// </summary>
bool RawGit(string cwd, params string[] args){
	Tool tool = new Tool("git");
	List<string> full = new List<string> { "-C", cwd };
	full.AddRange(args);
	ToolResult r = tool.CommandSync("git", full.ToArray());
	if (r.ExitCode != 0)
		Msg.PrintError("fixture command failed: git " + string.Join(" ", args) + ": " + string.Join(" ", r.Stderr).Trim());
	return r.ExitCode == 0;
}

string Show(bool value){
	return value ? "true" : "false";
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
	Msg.PrintTask($"{group,-36} : skipped ");
	Msg.PrintTaskWarning(reason);
	Msg.RawPrint(Environment.NewLine);
	TestResult("SKIPPED", group + " : " + reason);
}

/// <summary>
/// Compares the actual value against the expected one and prints an aligned line with a colored
/// OK / FAILED tag. On failure the expected value is printed below.
/// </summary>
void Check(string what, string actual, string expected){
	Msg.PrintTask($"{what,-36} : {actual,-48} ");
	if (actual == expected){
		Msg.PrintTaskSuccess("OK");
		passed++;
	} else {
		Msg.PrintTaskError("FAILED");
		failed++;
		Msg.PrintError($"{"expected",-36} : {expected}");
	}
	TestResult(actual == expected ? "OK" : "FAILED", what + " : " + actual);
}
