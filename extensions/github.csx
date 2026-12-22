#pragma kombine requires 1.8
#pragma kombine module
/*---------------------------------------------------------------------------------------------------------

	Kombine Github Extension

	Implements some helper functions to interact with github repositories, such as publish releases

	Sign-in: with no Token set by the script (Auth = Auto, the default), the token is taken from the
	first source that gives one: GH_TOKEN or GITHUB_TOKEN for github.com, GH_ENTERPRISE_TOKEN or
	GITHUB_ENTERPRISE_TOKEN for another host (as gh does); the account pinned in the local git
	configuration of the repository (credential.https://<host>.username), its token asked to git
	(git credential fill) and then to gh for that account; gh's active account. With none, the calls
	are anonymous. A token from the repository or gh is checked once (GET /user) against the pinned
	account. Nothing prompts, nothing is stored, and the token is never printed nor exported.

	Every verb takes its headers from one place, takes the owner and the repository as optional
	arguments, follows the paging of the lists, and reports a failure in LastError by category.

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Collections.Generic;
using Kltv.Kombine.Api;

/// <summary>
/// A release of a repository, drafts included, as FindRelease and GetRelease return it.
/// </summary>
public class GithubRelease {
	/// <summary>The release id.</summary>
	public string Id { get; set; } = "";
	/// <summary>The tag it names.</summary>
	public string Tag { get; set; } = "";
	/// <summary>The release name.</summary>
	public string Name { get; set; } = "";
	/// <summary>True while it is a draft, not published.</summary>
	public bool Draft { get; set; } = false;
	/// <summary>True when it is marked as a prerelease.</summary>
	public bool Prerelease { get; set; } = false;
	/// <summary>The release page (html_url).</summary>
	public string Url { get; set; } = "";
	/// <summary>Its assets, by file name.</summary>
	public Dictionary<string, GithubAsset> Assets { get; set; } = new Dictionary<string, GithubAsset>();
	/// <summary>The upload address of the release, without its template part.</summary>
	internal string UploadUrl { get; set; } = "";
}

/// <summary>
/// An asset of a release.
/// </summary>
public class GithubAsset {
	/// <summary>The asset id.</summary>
	public string Id { get; set; } = "";
	/// <summary>The file name.</summary>
	public string Name { get; set; } = "";
	/// <summary>"uploaded" once complete; another state is an upload that did not finish.</summary>
	public string State { get; set; } = "";
	/// <summary>The size in bytes.</summary>
	public long Size { get; set; } = 0;
	/// <summary>Content digest reported by the host, when available.</summary>
	public string Digest { get; set; } = "";
}

/// <summary>The account a token belongs to.</summary>
public class GithubUser {
	/// <summary>The login.</summary>
	public string Login { get; set; } = "";
	/// <summary>The display name, empty when the account has none.</summary>
	public string Name { get; set; } = "";
}

/// <summary>A commit.</summary>
public class GithubCommit {
	/// <summary>The full SHA.</summary>
	public string Sha { get; set; } = "";
	/// <summary>The whole message.</summary>
	public string Message { get; set; } = "";
	/// <summary>The author's name.</summary>
	public string Author { get; set; } = "";
	/// <summary>The committer date.</summary>
	public DateTime Date { get; set; } = DateTime.MinValue;
}

/// <summary>The comparison of two commits.</summary>
public class GithubComparison {
	/// <summary>ahead, behind, identical or diverged: head seen from base.</summary>
	public string Status { get; set; } = "";
	/// <summary>Commits of head that base does not have.</summary>
	public int AheadBy { get; set; } = 0;
	/// <summary>Commits of base that head does not have.</summary>
	public int BehindBy { get; set; } = 0;
	/// <summary>The commits of head that base does not have, oldest first.</summary>
	public List<GithubCommit> Commits { get; set; } = new List<GithubCommit>();
}

/// <summary>A file a commit changed.</summary>
public class GithubFileChange {
	/// <summary>The path.</summary>
	public string Path { get; set; } = "";
	/// <summary>added, removed, modified, renamed, copied, changed or unchanged.</summary>
	public string Status { get; set; } = "";
}

/// <summary>A file of a repository, read at a ref.</summary>
public class GithubFile {
	/// <summary>The path.</summary>
	public string Path { get; set; } = "";
	/// <summary>The content, decoded as UTF-8.</summary>
	public string Content { get; set; } = "";
	/// <summary>The blob SHA.</summary>
	public string Sha { get; set; } = "";
}

/// <summary>A workflow run.</summary>
public class GithubRun {
	/// <summary>The run id.</summary>
	public long Id { get; set; } = 0;
	/// <summary>queued, in_progress, completed, and so on.</summary>
	public string Status { get; set; } = "";
	/// <summary>success, failure, cancelled, and so on, once completed; empty before.</summary>
	public string Conclusion { get; set; } = "";
	/// <summary>The run page.</summary>
	public string Url { get; set; } = "";
	/// <summary>The commit it ran on.</summary>
	public string HeadSha { get; set; } = "";
	/// <summary>When it was created.</summary>
	public DateTime Created { get; set; } = DateTime.MinValue;
}

/// <summary>A pull request.</summary>
public class GithubPullRequest {
	/// <summary>The number.</summary>
	public int Number { get; set; } = 0;
	/// <summary>The pull request page.</summary>
	public string Url { get; set; } = "";
	/// <summary>open or closed.</summary>
	public string State { get; set; } = "";
	/// <summary>True when merged.</summary>
	public bool Merged { get; set; } = false;
}

/// <summary>How the extension signs in.</summary>
public enum GithubAuth {
	/// <summary>The script's Token, else a token from the environment, the repository's pinned account or gh, else anonymous.</summary>
	Auto,
	/// <summary>The script's Token only, else anonymous: the behaviour before 1.8.</summary>
	Explicit
}

/// <summary>Where the token the calls use came from.</summary>
public enum GithubAuthSource {
	/// <summary>The Token set by the script.</summary>
	Token,
	/// <summary>GH_TOKEN or GITHUB_TOKEN.</summary>
	Environment,
	/// <summary>git credential fill, for the account pinned in the repository.</summary>
	GitCredential,
	/// <summary>gh auth token --user, for the account pinned in the repository.</summary>
	GhUser,
	/// <summary>gh auth token, gh's active account.</summary>
	GhActive,
	/// <summary>No token: anonymous calls.</summary>
	Anonymous
}

/// <summary>The category of a failure.</summary>
public enum GithubErrorKind {
	/// <summary>No failure.</summary>
	None,
	/// <summary>404.</summary>
	NotFound,
	/// <summary>401, or no credential for a write, or a sign-in that failed its account check.</summary>
	Unauthorized,
	/// <summary>A 403 that is neither a missing scope nor a rate limit.</summary>
	Forbidden,
	/// <summary>A 403 for a scope the token lacks.</summary>
	MissingScope,
	/// <summary>403 or 429 with the rate limit spent; Reset says until when.</summary>
	RateLimited,
	/// <summary>409, or a ref that already exists.</summary>
	Conflict,
	/// <summary>422, with GitHub's message.</summary>
	Invalid,
	/// <summary>No response: a DNS or TLS failure, no route, or a timeout.</summary>
	Network,
	/// <summary>Any other failure: another status, an answer that could not be read, a local file.</summary>
	Failed
}

/// <summary>
/// The failure of the last call of a Github instance: its category, the HTTP status, the method, the
/// address and GitHub's message, with any token masked. Converts to its text, empty without a failure.
/// </summary>
public class GithubError {
	/// <summary>The category.</summary>
	public GithubErrorKind Kind { get; set; } = GithubErrorKind.None;
	/// <summary>The HTTP status, zero when no response came or no request was sent.</summary>
	public int Status { get; set; } = 0;
	/// <summary>The method of the request.</summary>
	public string Method { get; set; } = "";
	/// <summary>The address of the request.</summary>
	public string Url { get; set; } = "";
	/// <summary>What went wrong: GitHub's message, or the reason found here.</summary>
	public string Message { get; set; } = "";
	/// <summary>For RateLimited: when the limit resets (UTC).</summary>
	public DateTime? Reset { get; set; } = null;
	/// <summary>For MissingScope: the scopes the call accepts (X-Accepted-OAuth-Scopes).</summary>
	public string NeededScopes { get; set; } = "";
	/// <summary>For MissingScope: the scopes the token has (X-OAuth-Scopes).</summary>
	public string TokenScopes { get; set; } = "";
	/// <summary>True when there is a failure.</summary>
	public bool IsError { get { return Kind != GithubErrorKind.None; } }

	/// <summary>The failure as one line, empty without a failure.</summary>
	public override string ToString() {
		if (Kind == GithubErrorKind.None)
			return "";
		StringBuilder sb = new StringBuilder();
		sb.Append(Kind);
		if (Method.Length > 0)
			sb.Append(": " + Method + " " + Url);
		if (Status > 0)
			sb.Append(" (status " + Status + ")");
		if (Message.Length > 0)
			sb.Append(": " + Message);
		if (Kind == GithubErrorKind.MissingScope)
			sb.Append(" [needs one of: " + NeededScopes + "; the token has: " + (TokenScopes.Length > 0 ? TokenScopes : "none") + "]");
		if (Reset != null)
			sb.Append(" [resets at " + Reset.Value.ToString("yyyy-MM-dd HH:mm:ss") + " UTC]");
		return sb.ToString();
	}

	/// <summary>The text of the failure, so it can be used where a string was.</summary>
	public static implicit operator string(GithubError e) {
		return e.ToString();
	}
}

/// <summary>
/// Helper class to interact with GitHub repositories. It provides functions to create releases, upload assets, and check if a release already exists.
/// </summary>
public class Github {

	/// <summary>
	/// Constructor to initialize the repository, owner, and token. These values can be set at the beginning of the script and then used in all functions.
	/// </summary>
	public Github() {
		this.Repository = "";
		this.Owner = "";
	}

	/// <summary>
	/// Holds the repository name, for example "kltv.kombine". This is used to avoid passing the repository name in every function call. It can 
	/// be set at the beginning of the script, and then all the functions will use this repository by default. 
	/// </summary>
	public string Repository { get; set; }

	/// <summary>
	/// Holds the owner name, for example "kollective-networks". This is used to avoid passing the owner name in every function call. 
	/// </summary>
	public string Owner { get; set; }

	/// <summary>
	/// Holds the GitHub token, which is required to authenticate with the GitHub API. 
	/// This token should have the necessary permissions to create releases and upload assets. 
	/// It can be set at the beginning of the script, and then all the functions will use this token by default.
	/// When set, it always wins over the other sources of the sign-in.
	/// </summary>
	public string Token { get { return token; } set { token = value ?? ""; Forget(); } }
	private string token = "";

	/// <summary>
	/// How the extension signs in: Auto (default) looks for a token when the script sets none;
	/// Explicit uses only Token, as before 1.8.
	/// </summary>
	public GithubAuth Auth { get { return auth; } set { auth = value; Forget(); } }
	private GithubAuth auth = GithubAuth.Auto;

	/// <summary>
	/// The GitHub host, github.com by default. Another host is a GitHub Enterprise server: its API is
	/// https://host/api/v3, and the host is the one asked to git credential fill and gh.
	/// </summary>
	public string Host { get { return host; } set { host = string.IsNullOrWhiteSpace(value) ? "github.com" : value.Trim(); Forget(); } }
	private string host = "github.com";

	/// <summary>
	/// The repository whose local git configuration pins the account (credential.https://host.username).
	/// Empty (default): the working folder of the script.
	/// </summary>
	public string AuthRepository { get { return authRepository; } set { authRepository = value ?? ""; Forget(); } }
	private string authRepository = "";

	/// <summary>
	/// Milliseconds a request may take, and each git or gh step of the sign-in. For an asset upload or
	/// download, the time the transfer may stay without progress. 30000 by default.
	/// </summary>
	public int Timeout { get; set; } = 30000;

	/// <summary>When true, a failure aborts the script with LastError. False by default.</summary>
	public bool ExitOnError { get; set; } = false;

	/// <summary>
	/// The reason of the last request that failed (the status code and the address), empty when the
	/// last call succeeded. Set by FindRelease, GetRelease and UploadAssets.
	/// Every verb resets it and sets it on failure: its category (Kind), the HTTP status, the method,
	/// the address and GitHub's message, the token masked. It converts to its text.
	/// </summary>
	public GithubError LastError { get; private set; } = new GithubError();

	// ---------------------------------------------------------------------------------------------
	// Sign-in
	// ---------------------------------------------------------------------------------------------

	private bool resolved = false;
	private string resolvedToken = "";
	private GithubAuthSource source = GithubAuthSource.Anonymous;
	private string login = "";
	private bool loginKnown = false;
	private GithubError? signInFailure = null;

	/// <summary>Forgets the sign-in, so the next call resolves it again with the settings changed.</summary>
	private void Forget() {
		resolved = false;
		resolvedToken = "";
		source = GithubAuthSource.Anonymous;
		login = "";
		loginKnown = false;
		signInFailure = null;
	}

	/// <summary>Where the token of the calls came from. Resolves the sign-in if not done yet.</summary>
	public GithubAuthSource AuthSource {
		get {
			Resolve();
			return source;
		}
	}

	/// <summary>
	/// The account the calls run as, after the account check; empty for anonymous calls or a sign-in
	/// that failed (see LastError). For a token given by the script or the environment, read once
	/// from GitHub (GET /user) the first time it is asked.
	/// </summary>
	public string Login {
		get {
			Resolve();
			if (!loginKnown && resolvedToken.Length > 0 && signInFailure == null) {
				Begin();
				GithubUser? user = FetchUser();
				if (user != null) {
					login = user.Login;
					loginKnown = true;
				}
			}
			return login;
		}
	}

	/// <summary>
	/// The token the calls use, to give to another tool (docker login --password-stdin, for example);
	/// empty when anonymous or when the sign-in failed (see LastError). Never print it.
	/// </summary>
	public string GetToken() {
		Resolve();
		if (signInFailure != null) {
			Fail(signInFailure);
			return "";
		}
		return resolvedToken;
	}

	/// <summary>
	/// Resolves the token once: the script's Token; with Auto, GH_TOKEN, GITHUB_TOKEN, the pinned
	/// account (git credential fill, then gh auth token --user), gh's active account; else anonymous.
	/// A token from the repository or gh is checked against the pinned account.
	/// </summary>
	private void Resolve() {
		if (resolved)
			return;
		Forget();
		resolved = true;
		if (token.Length > 0) {
			Use(token, GithubAuthSource.Token);
			return;
		}
		if (auth == GithubAuth.Explicit) {
			source = GithubAuthSource.Anonymous;
			Verbose("sign-in: no token, anonymous (Auth = Explicit)");
			return;
		}
		// The variables of the host, as gh reads them: a github.com token never goes to another host
		bool dotcom = host == "github.com";
		string first = dotcom ? "GH_TOKEN" : "GH_ENTERPRISE_TOKEN";
		string second = dotcom ? "GITHUB_TOKEN" : "GITHUB_ENTERPRISE_TOKEN";
		string env = Env.Get(first).ToString().Trim();
		if (env.Length == 0)
			env = Env.Get(second).ToString().Trim();
		if (env.Length > 0) {
			Use(env, GithubAuthSource.Environment);
			return;
		}
		string pinned = PinnedAccount();
		string found = "";
		GithubAuthSource from = GithubAuthSource.Anonymous;
		if (pinned.Length > 0) {
			Verbose("sign-in: the repository pins the account " + pinned);
			found = CredentialFill(pinned);
			from = GithubAuthSource.GitCredential;
			if (found.Length == 0) {
				found = GhToken(pinned);
				from = GithubAuthSource.GhUser;
			}
		}
		if (found.Length == 0) {
			found = GhToken(null);
			from = GithubAuthSource.GhActive;
		}
		if (found.Length == 0) {
			source = GithubAuthSource.Anonymous;
			Verbose("sign-in: no source gave a token, anonymous");
			return;
		}
		Use(found, from);
		// FetchUser calls Ready recursively. Only the in-flight check may use this token.
		GithubUser? user;
		try {
			user = FetchUser();
		} catch {
			Forget();
			throw;
		}
		if (user == null) {
			GithubError e = LastError;
			signInFailure = new GithubError { Kind = e.Kind == GithubErrorKind.None ? GithubErrorKind.Failed : e.Kind, Status = e.Status, Method = e.Method, Url = e.Url, Reset = e.Reset,
				Message = "the account check of the token from " + from + " failed" + (e.Message.Length > 0 ? ": " + e.Message : "") };
			resolvedToken = "";
			if (e.Kind == GithubErrorKind.Network || e.Kind == GithubErrorKind.RateLimited || e.Status >= 500 || e.Status == 408)
				resolved = false;
			return;
		}
		login = user.Login;
		loginKnown = true;
		if (pinned.Length > 0 && !string.Equals(login, pinned, StringComparison.OrdinalIgnoreCase)) {
			signInFailure = new GithubError { Kind = GithubErrorKind.Unauthorized,
				Message = "the repository pins the account " + pinned + ", but the token from " + from + " is for the account " + login };
			resolvedToken = "";
			login = "";
			return;
		}
		Verbose("sign-in: " + from + ", account " + login);
	}

	private void Use(string value, GithubAuthSource from) {
		resolvedToken = value;
		source = from;
		Verbose("sign-in: token from " + from);
	}

	/// <summary>The account pinned in the local configuration of the repository, empty when none.</summary>
	private string PinnedAccount() {
		string output = Step("git", new string[] { "-C", RepositoryFolder(), "config", "--local", "--get", "credential.https://" + host + ".username" }, null, out int exit);
		if (exit != 0)
			return "";
		return FirstLine(output);
	}

	/// <summary>The token git gives for the account, through the helpers of the repository; empty when none.</summary>
	private string CredentialFill(string account) {
		string input = "protocol=https\nhost=" + host + "\nusername=" + account + "\n\n";
		string output = Step("git", new string[] { "-C", RepositoryFolder(), "credential", "fill" }, input, out int exit);
		if (exit != 0) {
			Verbose("sign-in: git credential fill gave nothing for " + account);
			return "";
		}
		foreach (string line in output.Split('\n')) {
			string l = line.TrimEnd('\r');
			if (l.StartsWith("password="))
				return l.Substring(9).Trim();
		}
		return "";
	}

	/// <summary>The token of gh, for an account or its active one; empty when gh is missing, too old, or has none.</summary>
	private string GhToken(string? account) {
		List<string> args = new List<string> { "auth", "token", "--hostname", host };
		if (account != null) {
			args.Add("--user");
			args.Add(account);
		}
		string output = Step("gh", args.ToArray(), null, out int exit);
		if (exit != 0) {
			Verbose("sign-in: gh gave no token" + (account != null ? " for " + account : ""));
			return "";
		}
		return FirstLine(output);
	}

	/// <summary>
	/// Runs one step of the sign-in with a timeout and without any prompt: git's terminal prompt and
	/// askpass programs and the credential manager's windows are off for the step only.
	/// </summary>
	private string Step(string program, string[] args, string? input, out int exit) {
		Dictionary<string, string> saved = Env.Snapshot();
		try {
			Env.Set("GIT_TERMINAL_PROMPT", "0");
			Env.Set("GCM_INTERACTIVE", "never");
			// An empty askpass program is none: git would run it before looking at GIT_TERMINAL_PROMPT
			Env.Set("GIT_ASKPASS", "");
			Env.Set("SSH_ASKPASS", "");
			Tool tool = new Tool(program);
			tool.Timeout = Timeout;
			tool.Input = input;
			Tool.ToolResult result = tool.CommandSync(program, args);
			exit = result.ExitCode;
			return string.Join("\n", result.Stdout);
		} catch (Exception) {
			exit = -1;
			return "";
		} finally {
			Env.Restore(saved);
		}
	}

	private string RepositoryFolder() {
		return authRepository.Length > 0 ? authRepository : ".";
	}

	private static string FirstLine(string text) {
		foreach (string line in text.Split('\n')) {
			string l = line.Trim();
			if (l.Length > 0)
				return l;
		}
		return "";
	}

	// ---------------------------------------------------------------------------------------------
	// Requests
	// ---------------------------------------------------------------------------------------------

	private static readonly HttpClient Client = new HttpClient(new SocketsHttpHandler {
		AllowAutoRedirect = false,
		AutomaticDecompression = System.Net.DecompressionMethods.All
	}) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

	private const string JsonType = "application/vnd.github+json";

	/// <summary>The API base of the host.</summary>
	private string Api {
		get { return host == "github.com" ? "https://api.github.com" : "https://" + host + "/api/v3"; }
	}

	/// <summary>The API address of a repository: the arguments, or the instance's Owner and Repository.</summary>
	private string Repo(string? owner, string? repo) {
		return Api + "/repos/" + Uri.EscapeDataString(owner ?? Owner) + "/" + Uri.EscapeDataString(repo ?? Repository);
	}

	/// <summary>A path for an address: every segment encoded, the slashes kept.</summary>
	private static string PathOf(string path) {
		return string.Join("/", path.Trim('/').Split('/').Select(Uri.EscapeDataString));
	}

	private static string Q(string value) {
		return Uri.EscapeDataString(value);
	}

	/// <summary>True for the hosts the token may go to: the API host, the host itself, the uploads host.</summary>
	private bool OwnHost(string url) {
		string h = new Uri(url).Host;
		string api = new Uri(Api).Host;
		return string.Equals(h, api, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(h, host, StringComparison.OrdinalIgnoreCase)
			|| (host == "github.com" && string.Equals(h, "uploads.github.com", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>An answer of GitHub.</summary>
	private sealed class Reply {
		public int Status = 0;
		public string Body = "";
		public string? Next = null;
		public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Starts a verb: the failure of the previous call forgotten.</summary>
	private void Begin() {
		LastError = new GithubError();
	}

	/// <summary>
	/// Whether a request may be sent: the sign-in resolved and not failed, and a credential for a write.
	/// Records the failure otherwise.
	/// </summary>
	private bool Ready(string method, string url, bool write) {
		Resolve();
		if (signInFailure != null) {
			Fail(signInFailure);
			return false;
		}
		if (write && resolvedToken.Length == 0) {
			Fail(new GithubError { Kind = GithubErrorKind.Unauthorized, Method = method, Url = url, Message = "no credential: a write needs a token, and the sign-in found none" });
			return false;
		}
		return true;
	}

	/// <summary>Records a failure, and aborts the script with it under ExitOnError.</summary>
	private void Fail(GithubError error) {
		error.Message = Mask(error.Message);
		error.Url = Mask(error.Url);
		LastError = error;
		Verbose("failed: " + error);
		if (ExitOnError)
			Msg.PrintAndAbort("GitHub: " + error);
	}

	private void Verbose(string text) {
		Msg.Print("github: " + Mask(text), Msg.LogLevels.Verbose);
	}

	/// <summary>The text with the token masked.</summary>
	private string Mask(string text) {
		if (string.IsNullOrEmpty(text))
			return text ?? "";
		foreach (string secret in new string[] { resolvedToken, token }) {
			if (secret.Length >= 4)
				text = text.Replace(secret, "***");
		}
		return text;
	}

	/// <summary>Send one request without following redirects. Overridden by offline API tests.</summary>
	protected virtual HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancel) =>
		Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).GetAwaiter().GetResult();

	/// <summary>
	/// Sends a request and follows its redirects, the token sent only to GitHub's own hosts. Returns
	/// the response, its headers read; the caller disposes it.
	/// </summary>
	private HttpResponseMessage Exchange(string method, string url, Func<HttpContent?>? content, string accept, CancellationToken cancel) {
		string current = url;
		for (int hop = 0; hop < 6; hop++) {
			HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), current);
			bool own = OwnHost(current);
			request.Headers.TryAddWithoutValidation("User-Agent", "KombineBuildEngine/" + MkbVersionShort());
			request.Headers.TryAddWithoutValidation("Accept", accept);
			if (own) {
				request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
				if (resolvedToken.Length > 0)
					request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + resolvedToken);
			}
			if (content != null)
				request.Content = content();
			HttpResponseMessage response = Send(request, cancel);
			int code = (int)response.StatusCode;
			bool redirect = code == 301 || code == 302 || code == 303 || code == 307 || code == 308;
			if (!redirect || response.Headers.Location == null)
				return response;
			Uri next = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(new Uri(current), response.Headers.Location);
			response.Dispose();
			Verbose(method + " " + current + " redirected to " + next.Host);
			current = next.AbsoluteUri;
			if (code == 303) {
				method = "GET";
				content = null;
			}
		}
		throw new HttpRequestException("too many redirects");
	}

	/// <summary>
	/// One request with a JSON body or none. Returns the answer; null on a failure, recorded in
	/// LastError. With missingIsAnswer, a 404 is returned as an answer, not a failure.
	/// </summary>
	private Reply? Call(string method, string url, object? json = null, bool write = false, bool missingIsAnswer = false, string accept = JsonType) {
		if (!Ready(method, url, write))
			return null;
		string? text = json == null ? null : JsonSerializer.Serialize(json);
		Func<HttpContent?>? content = text == null ? null : () => new StringContent(text, Encoding.UTF8, "application/json");
		using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
		try {
			using HttpResponseMessage response = Exchange(method, url, content, accept, cts.Token);
			string body = response.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
			Reply reply = Read(response, body);
			Verbose(method + " " + url + " -> " + reply.Status);
			if (reply.Status >= 200 && reply.Status < 300)
				return reply;
			if (reply.Status == 404 && missingIsAnswer)
				return reply;
			Fail(Classify(method, url, reply));
			return null;
		} catch (Exception e) when (e is not Kltv.Kombine.ScriptAbortException) {
			// The abort of Fail (ExitOnError) goes through untouched, with the error it carries
			Fail(NetworkError(method, url, e, cts.IsCancellationRequested));
			return null;
		}
	}

	private static Reply Read(HttpResponseMessage response, string body) {
		Reply reply = new Reply { Status = (int)response.StatusCode, Body = body };
		foreach (KeyValuePair<string, IEnumerable<string>> h in response.Headers)
			reply.Headers[h.Key] = string.Join(", ", h.Value);
		foreach (KeyValuePair<string, IEnumerable<string>> h in response.Content.Headers)
			reply.Headers[h.Key] = string.Join(", ", h.Value);
		if (reply.Headers.TryGetValue("Link", out string? link))
			reply.Next = NextLink(link);
		return reply;
	}

	/// <summary>The rel="next" address of a Link header, null when there is none.</summary>
	private static string? NextLink(string link) {
		foreach (string part in link.Split(',')) {
			string[] pieces = part.Split(';');
			if (pieces.Length < 2)
				continue;
			if (pieces.Skip(1).Any(p => p.Trim() == "rel=\"next\"")) {
				string url = pieces[0].Trim();
				if (url.StartsWith("<") && url.EndsWith(">"))
					return url.Substring(1, url.Length - 2);
			}
		}
		return null;
	}

	private GithubError NetworkError(string method, string url, Exception e, bool timedOut) {
		Exception inner = e is AggregateException a && a.InnerException != null ? a.InnerException : e;
		string message = timedOut ? "no response within " + Timeout + " ms" : "no response: " + inner.Message;
		if (inner.InnerException != null && !timedOut)
			message += " (" + inner.InnerException.Message + ")";
		return new GithubError { Kind = GithubErrorKind.Network, Method = method, Url = url, Message = message };
	}

	/// <summary>The category of a failed answer, with GitHub's message.</summary>
	private static GithubError Classify(string method, string url, Reply reply) {
		GithubError e = new GithubError { Status = reply.Status, Method = method, Url = url, Message = GithubMessage(reply.Body) };
		reply.Headers.TryGetValue("X-RateLimit-Remaining", out string? remaining);
		reply.Headers.TryGetValue("Retry-After", out string? retryAfter);
		reply.Headers.TryGetValue("X-Accepted-OAuth-Scopes", out string? accepted);
		reply.Headers.TryGetValue("X-OAuth-Scopes", out string? scopes);
		if (reply.Status == 404) {
			e.Kind = GithubErrorKind.NotFound;
		} else if (reply.Status == 401) {
			e.Kind = GithubErrorKind.Unauthorized;
		} else if ((reply.Status == 403 || reply.Status == 429) && (remaining?.Trim() == "0" || !string.IsNullOrWhiteSpace(retryAfter))) {
			e.Kind = GithubErrorKind.RateLimited;
			if (!string.IsNullOrWhiteSpace(retryAfter) && int.TryParse(retryAfter.Trim(), out int seconds))
				e.Reset = DateTime.UtcNow.AddSeconds(seconds);
			else if (reply.Headers.TryGetValue("X-RateLimit-Reset", out string? reset) && long.TryParse(reset.Trim(), out long epoch))
				e.Reset = DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
		} else if (reply.Status == 403 && MissingScope(accepted, scopes)) {
			e.Kind = GithubErrorKind.MissingScope;
			e.NeededScopes = (accepted ?? "").Trim();
			e.TokenScopes = (scopes ?? "").Trim();
		} else if (reply.Status == 403) {
			e.Kind = GithubErrorKind.Forbidden;
		} else if (reply.Status == 409) {
			e.Kind = GithubErrorKind.Conflict;
		} else if (reply.Status == 422) {
			// A ref that already exists is a conflict; any other refusal of the content is invalid
			e.Kind = e.Message.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0 && url.Contains("/git/refs") ? GithubErrorKind.Conflict : GithubErrorKind.Invalid;
		} else {
			e.Kind = GithubErrorKind.Failed;
		}
		return e;
	}

	/// <summary>GitHub's message of a failed answer, with the messages of its errors.</summary>
	private static string GithubMessage(string body) {
		if (string.IsNullOrWhiteSpace(body))
			return "";
		try {
			using JsonDocument doc = JsonDocument.Parse(body);
			JsonElement root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
				return "";
			string message = S(root, "message");
			if (root.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Array) {
				List<string> parts = new List<string>();
				foreach (JsonElement err in errors.EnumerateArray()) {
					if (err.ValueKind == JsonValueKind.String)
						parts.Add(err.GetString() ?? "");
					else if (S(err, "message").Length > 0)
						parts.Add(S(err, "message"));
					else if (S(err, "code").Length > 0)
						parts.Add(S(err, "field") + " " + S(err, "code"));
				}
				if (parts.Count > 0)
					message += " (" + string.Join("; ", parts) + ")";
			}
			return message;
		} catch (Exception) {
			return body.Length > 200 ? body.Substring(0, 200) : body;
		}
	}

	/// <summary>
	/// True when the call accepts scopes and the token has none of them, a scope implied by a wider
	/// one counted as had (write:x and admin:x give read:x, repo gives the repo scopes, user the user ones).
	/// </summary>
	private static bool MissingScope(string? accepted, string? has) {
		List<string> need = Scopes(accepted);
		if (need.Count == 0 || has == null)
			return false;
		List<string> own = Scopes(has);
		return !need.Any(n => Covered(own, n));
	}

	private static List<string> Scopes(string? text) {
		return (text ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
	}

	private static bool Covered(List<string> own, string scope) {
		if (own.Contains(scope))
			return true;
		int colon = scope.IndexOf(':');
		if (colon > 0) {
			string level = scope.Substring(0, colon);
			string what = scope.Substring(colon + 1);
			if (level == "read" && (own.Contains("write:" + what) || own.Contains("admin:" + what)))
				return true;
			if (level == "write" && own.Contains("admin:" + what))
				return true;
		}
		if ((scope.StartsWith("repo:") || scope == "public_repo" || scope == "repo_deployment" || scope == "security_events") && own.Contains("repo"))
			return true;
		if ((scope == "read:user" || scope == "user:email" || scope == "user:follow") && own.Contains("user"))
			return true;
		return false;
	}

	/// <summary>The address with per_page=100 added.</summary>
	private static string Paged(string url) {
		return url + (url.Contains('?') ? "&" : "?") + "per_page=100";
	}

	/// <summary>
	/// Reads a list page by page, following Link rel="next" to the end or the limit (zero: none). The
	/// items are the answer itself, or its arrayProperty; first sees the first answer whole.
	/// </summary>
	private bool Pages(string url, Func<JsonElement, bool> each, int limit = 0, string? arrayProperty = null, Action<JsonElement>? first = null) {
		string? next = Paged(url);
		int count = 0;
		bool isFirst = true;
		while (next != null) {
			Reply? reply = Call("GET", next);
			if (reply == null)
				return false;
			try {
				using JsonDocument doc = JsonDocument.Parse(reply.Body);
				JsonElement root = doc.RootElement;
				if (isFirst)
					first?.Invoke(root);
				isFirst = false;
				JsonElement items = arrayProperty == null ? root : (root.TryGetProperty(arrayProperty, out JsonElement a) ? a : default);
				if (items.ValueKind != JsonValueKind.Array)
					return true;
				foreach (JsonElement item in items.EnumerateArray()) {
					if (!each(item))
						return true;
					count++;
					if (limit > 0 && count >= limit)
						return true;
				}
			} catch (Exception e) when (e is not Kltv.Kombine.ScriptAbortException) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "GET", Url = next, Status = reply.Status, Message = "the answer could not be read: " + e.Message });
				return false;
			}
			next = reply.Next;
		}
		return true;
	}

	/// <summary>Parses an answer for a verb; null with LastError on an answer that cannot be read.</summary>
	private JsonDocument? Parse(Reply reply, string method, string url) {
		try {
			return JsonDocument.Parse(reply.Body);
		} catch (Exception e) {
			Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = method, Url = url, Status = reply.Status, Message = "the answer could not be read: " + e.Message });
			return null;
		}
	}

	private static string S(JsonElement e, string name) {
		return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
	}

	private static long L(JsonElement e, string name) {
		return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
	}

	private static bool B(JsonElement e, string name) {
		return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;
	}

	private static JsonElement O(JsonElement e, string name) {
		return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) ? v : default;
	}

	private static DateTime D(JsonElement e, string name) {
		string s = S(e, name);
		return s.Length > 0 && DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime d) ? d : DateTime.MinValue;
	}

	private static GithubCommit ReadCommit(JsonElement item) {
		JsonElement commit = O(item, "commit");
		return new GithubCommit {
			Sha = S(item, "sha"),
			Message = S(commit, "message"),
			Author = S(O(commit, "author"), "name"),
			Date = D(O(commit, "committer"), "date")
		};
	}

	private static GithubRun ReadRun(JsonElement item) {
		return new GithubRun {
			Id = L(item, "id"),
			Status = S(item, "status"),
			Conclusion = S(item, "conclusion"),
			Url = S(item, "html_url"),
			HeadSha = S(item, "head_sha"),
			Created = D(item, "created_at")
		};
	}

	private static GithubPullRequest ReadPull(JsonElement item) {
		return new GithubPullRequest {
			Number = (int)L(item, "number"),
			Url = S(item, "html_url"),
			State = S(item, "state"),
			Merged = B(item, "merged") || S(item, "merged_at").Length > 0
		};
	}

	// ---------------------------------------------------------------------------------------------
	// Account and access
	// ---------------------------------------------------------------------------------------------

	/// <summary>The account of the token (GET /user): Login and Name. Null on failure.</summary>
	public GithubUser? GetUser() {
		Begin();
		GithubUser? user = FetchUser();
		if (user != null) {
			login = user.Login;
			loginKnown = true;
		}
		return user;
	}

	private GithubUser? FetchUser() {
		string url = Api + "/user";
		Reply? reply = Call("GET", url);
		if (reply == null)
			return null;
		using JsonDocument? doc = Parse(reply, "GET", url);
		if (doc == null)
			return null;
		return new GithubUser { Login = S(doc.RootElement, "login"), Name = S(doc.RootElement, "name") };
	}

	/// <summary>
	/// True when the account is an active member of the organization. False when not (a 404 is an
	/// answer, not a failure), or on a failure, in LastError (a missing read:org is MissingScope).
	/// </summary>
	public bool IsOrgMember(string org) {
		Begin();
		string url = Api + "/user/memberships/orgs/" + Q(org);
		Reply? reply = Call("GET", url, missingIsAnswer: true);
		if (reply == null || reply.Status == 404)
			return false;
		using JsonDocument? doc = Parse(reply, "GET", url);
		return doc != null && S(doc.RootElement, "state") == "active";
	}

	/// <summary>True when the repository is visible to the account. False when not (404), or on a failure, in LastError.</summary>
	public bool CanRead(string owner, string repo) {
		Begin();
		Reply? reply = Call("GET", Repo(owner, repo), missingIsAnswer: true);
		return reply != null && reply.Status != 404;
	}

	/// <summary>
	/// Checks once that the token has every scope given (X-OAuth-Scopes of GET /user), a wider scope
	/// counting for the narrower ones. False with MissingScope, or Unauthorized without a token. A
	/// token that reports no scopes (a fine-grained or app token) cannot be checked: true.
	/// </summary>
	public bool RequireScopes(params string[] scopes) {
		Begin();
		string url = Api + "/user";
		if (!Ready("GET", url, true))
			return false;
		Reply? reply = Call("GET", url);
		if (reply == null)
			return false;
		if (!reply.Headers.TryGetValue("X-OAuth-Scopes", out string? has)) {
			Verbose("the token reports no scopes: they cannot be checked");
			return true;
		}
		List<string> own = Scopes(has);
		List<string> missing = scopes.Where(s => !Covered(own, s.Trim())).ToList();
		if (missing.Count == 0)
			return true;
		Fail(new GithubError { Kind = GithubErrorKind.MissingScope, Method = "GET", Url = url, Status = reply.Status,
			Message = "the token lacks " + string.Join(", ", missing), NeededScopes = string.Join(", ", scopes), TokenScopes = has.Trim() });
		return false;
	}

	// ---------------------------------------------------------------------------------------------
	// Refs and tags
	// ---------------------------------------------------------------------------------------------

	/// <summary>The commit SHA of a branch; null when the branch does not exist (no failure), or on a failure, in LastError.</summary>
	public string? GetBranchCommit(string branch, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/git/ref/heads/" + PathOf(branch);
		Reply? reply = Call("GET", url, missingIsAnswer: true);
		if (reply == null || reply.Status == 404)
			return null;
		using JsonDocument? doc = Parse(reply, "GET", url);
		if (doc == null)
			return null;
		return S(O(doc.RootElement, "object"), "sha");
	}

	/// <summary>
	/// The commit SHA a tag names; an annotated tag is followed to its commit. Null on a failure, in
	/// LastError (NotFound for a missing tag).
	/// </summary>
	public string? GetTagCommit(string tag, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/git/ref/tags/" + PathOf(tag);
		for (int hop = 0; hop < 10; hop++) {
			Reply? reply = Call("GET", url);
			if (reply == null)
				return null;
			using JsonDocument? doc = Parse(reply, "GET", url);
			if (doc == null)
				return null;
			JsonElement obj = O(doc.RootElement, "object");
			string type = S(obj, "type");
			string sha = S(obj, "sha");
			if (type == "commit")
				return sha;
			if (type != "tag") {
				// A tag may name a tree or a blob: that is no commit
				Fail(new GithubError { Kind = GithubErrorKind.Invalid, Method = "GET", Url = url, Status = reply.Status, Message = "the tag " + tag + " names a " + (type.Length > 0 ? type : "object of no type") + " (" + sha + "), not a commit" });
				return null;
			}
			url = Repo(owner, repo) + "/git/tags/" + Q(sha);
		}
		Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "GET", Url = url, Message = "the tag " + tag + " names tags too deep to reach a commit" });
		return null;
	}

	/// <summary>The tag names starting with the prefix (all with an empty one), without refs/tags/. Null on a failure.</summary>
	public List<string>? ListTags(string prefix = "", int limit = 0, string? owner = null, string? repo = null) {
		Begin();
		List<string> tags = new List<string>();
		string url = Repo(owner, repo) + "/git/matching-refs/tags/" + PathOf(prefix);
		bool ok = Pages(url, item => {
			string r = S(item, "ref");
			tags.Add(r.StartsWith("refs/tags/") ? r.Substring(10) : r);
			return true;
		}, limit);
		return ok ? tags : null;
	}

	/// <summary>
	/// Creates an annotated tag on a commit: the tag object, then refs/tags/tag. Returns the SHA of the
	/// tag object; null on a failure (Conflict when the tag exists).
	/// </summary>
	public string? CreateTag(string tag, string commit, string message, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/git/tags";
		Reply? reply = Call("POST", url, new { tag = tag, message = message, @object = commit, type = "commit" }, write: true);
		if (reply == null)
			return null;
		string sha;
		using (JsonDocument? doc = Parse(reply, "POST", url)) {
			if (doc == null)
				return null;
			sha = S(doc.RootElement, "sha");
		}
		Reply? refReply = Call("POST", Repo(owner, repo) + "/git/refs", new { @ref = "refs/tags/" + tag, sha = sha }, write: true);
		return refReply == null ? null : sha;
	}

	/// <summary>Creates a branch on a commit. False on a failure (Conflict when the branch exists).</summary>
	public bool CreateBranch(string name, string commit, string? owner = null, string? repo = null) {
		Begin();
		return Call("POST", Repo(owner, repo) + "/git/refs", new { @ref = "refs/heads/" + name, sha = commit }, write: true) != null;
	}

	// ---------------------------------------------------------------------------------------------
	// History
	// ---------------------------------------------------------------------------------------------

	/// <summary>
	/// Compares two refs or commits (base...head): the status of head, AheadBy, BehindBy and the commits
	/// of head base does not have, every page read. Null on a failure.
	/// </summary>
	public GithubComparison? Compare(string @base, string head, string? owner = null, string? repo = null) {
		Begin();
		GithubComparison result = new GithubComparison();
		string url = Repo(owner, repo) + "/compare/" + PathOf(@base) + "..." + PathOf(head);
		bool ok = Pages(url, item => {
			result.Commits.Add(ReadCommit(item));
			return true;
		}, 0, "commits", root => {
			result.Status = S(root, "status");
			result.AheadBy = (int)L(root, "ahead_by");
			result.BehindBy = (int)L(root, "behind_by");
		});
		return ok ? result : null;
	}

	/// <summary>A commit by SHA, short SHA, branch or tag: its full SHA, message, author and committer date. Null on a failure.</summary>
	public GithubCommit? GetCommit(string sha, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/commits/" + PathOf(sha);
		Reply? reply = Call("GET", url);
		if (reply == null)
			return null;
		using JsonDocument? doc = Parse(reply, "GET", url);
		return doc == null ? null : ReadCommit(doc.RootElement);
	}

	/// <summary>The files a commit changed, each with its status, every page read. Null on a failure.</summary>
	public List<GithubFileChange>? GetCommitFiles(string sha, string? owner = null, string? repo = null) {
		Begin();
		List<GithubFileChange> files = new List<GithubFileChange>();
		bool ok = Pages(Repo(owner, repo) + "/commits/" + PathOf(sha), item => {
			files.Add(new GithubFileChange { Path = S(item, "filename"), Status = S(item, "status") });
			return true;
		}, 0, "files");
		return ok ? files : null;
	}

	/// <summary>
	/// The commits of a branch (default: the default branch), touching a path, since a date; every
	/// filter optional, newest first, paged to the end or the limit. Null on a failure.
	/// </summary>
	public List<GithubCommit>? ListCommits(string? branch = null, string? path = null, DateTime? since = null, int limit = 0, string? owner = null, string? repo = null) {
		Begin();
		List<string> query = new List<string>();
		if (!string.IsNullOrEmpty(branch))
			query.Add("sha=" + Q(branch));
		if (!string.IsNullOrEmpty(path))
			query.Add("path=" + Q(path));
		if (since != null)
			query.Add("since=" + Q(since.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")));
		string url = Repo(owner, repo) + "/commits" + (query.Count > 0 ? "?" + string.Join("&", query) : "");
		List<GithubCommit> commits = new List<GithubCommit>();
		bool ok = Pages(url, item => {
			commits.Add(ReadCommit(item));
			return true;
		}, limit);
		return ok ? commits : null;
	}

	// ---------------------------------------------------------------------------------------------
	// Files
	// ---------------------------------------------------------------------------------------------

	/// <summary>
	/// A file at a ref (default: the default branch): its content, decoded, and its blob SHA. Null on a
	/// failure: NotFound for a missing file, never an empty text.
	/// </summary>
	public GithubFile? GetFile(string path, string? reference = null, string? owner = null, string? repo = null) {
		Begin();
		return ReadFile(path, reference, owner, repo, false);
	}

	private GithubFile? ReadFile(string path, string? reference, string? owner, string? repo, bool missingIsAnswer) {
		string url = Repo(owner, repo) + "/contents/" + PathOf(path) + (string.IsNullOrEmpty(reference) ? "" : "?ref=" + Q(reference));
		Reply? reply = Call("GET", url, missingIsAnswer: missingIsAnswer);
		if (reply == null || reply.Status == 404)
			return null;
		using JsonDocument? doc = Parse(reply, "GET", url);
		if (doc == null)
			return null;
		JsonElement root = doc.RootElement;
		if (root.ValueKind != JsonValueKind.Object || S(root, "type") != "file") {
			Fail(new GithubError { Kind = GithubErrorKind.Invalid, Method = "GET", Url = url, Status = reply.Status, Message = path + " is not a file" });
			return null;
		}
		string content = "";
		string encoding = S(root, "encoding");
		if (encoding != "base64" || (S(root, "content").Length == 0 && L(root, "size") > 0)) {
			// A branch can advance between requests. Read the immutable blob named by the metadata.
			string blob = S(root, "sha");
			if (blob.Length == 0) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "GET", Url = url, Message = "missing blob SHA for " + path });
				return null;
			}
			Reply? raw = Call("GET", Repo(owner, repo) + "/git/blobs/" + Q(blob), accept: "application/vnd.github.raw+json");
			if (raw == null)
				return null;
			content = raw.Body;
			long size = L(root, "size");
			if (size > 0 && content.Length == 0) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "GET", Url = url, Status = raw.Status, Message = path + " has " + size + " bytes and its raw content came empty" });
				return null;
			}
		} else {
			try {
				// The content is base64 with line breaks
				string encoded = S(root, "content").Replace("\n", "").Replace("\r", "");
				content = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
			} catch (Exception e) when (e is not Kltv.Kombine.ScriptAbortException) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "GET", Url = url, Status = reply.Status, Message = "the content could not be decoded: " + e.Message });
				return null;
			}
		}
		return new GithubFile { Path = S(root, "path"), Sha = S(root, "sha"), Content = content };
	}

	/// <summary>
	/// Writes a file on a branch with a commit: created when missing, updated when it exists (its blob
	/// SHA is read first). Returns the commit SHA; null on a failure.
	/// </summary>
	public string? PutFile(string path, string branch, string content, string message, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/contents/" + PathOf(path);
		if (!Ready("PUT", url, true))
			return null;
		GithubFile? existing = ReadFile(path, branch, owner, repo, true);
		if (LastError.IsError)
			return null;
		Dictionary<string, string> body = new Dictionary<string, string> {
			{ "message", message },
			{ "content", Convert.ToBase64String(Encoding.UTF8.GetBytes(content)) },
			{ "branch", branch }
		};
		if (existing != null)
			body["sha"] = existing.Sha;
		Reply? reply = Call("PUT", url, body, write: true);
		if (reply == null)
			return null;
		using JsonDocument? doc = Parse(reply, "PUT", url);
		return doc == null ? null : S(O(doc.RootElement, "commit"), "sha");
	}

	// ---------------------------------------------------------------------------------------------
	// CI runs
	// ---------------------------------------------------------------------------------------------

	/// <summary>
	/// The latest run of a workflow (file name or id) for a ref (a branch, or a tag for push events)
	/// and an event. Null when there is none (no failure), or on a failure, in LastError.
	/// </summary>
	public GithubRun? GetLatestRun(string workflow, string reference, string @event = "push", string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/actions/workflows/" + Q(workflow) + "/runs?event=" + Q(@event) + "&branch=" + Q(reference) + "&per_page=1";
		Reply? reply = Call("GET", url);
		if (reply == null)
			return null;
		using JsonDocument? doc = Parse(reply, "GET", url);
		if (doc == null)
			return null;
		JsonElement runs = O(doc.RootElement, "workflow_runs");
		if (runs.ValueKind != JsonValueKind.Array || runs.GetArrayLength() == 0)
			return null;
		return ReadRun(runs[0]);
	}

	/// <summary>
	/// Waits for the latest run of a workflow for a ref to complete, asking every interval
	/// milliseconds. Returns the completed run; null on a failure, or with Network when the timeout
	/// (milliseconds) runs out. Prints nothing.
	/// </summary>
	public GithubRun? WaitForRun(string workflow, string reference, int timeout, int interval, string @event = "push", string? owner = null, string? repo = null) {
		DateTime end = DateTime.UtcNow.AddMilliseconds(timeout);
		int saved = Timeout;
		GithubRun? run = null;
		try {
			while (true) {
				// Each request and each pause are bounded by the time left
				int left = Left(end);
				if (left <= 0)
					break;
				Timeout = Math.Min(saved, left);
				run = GetLatestRun(workflow, reference, @event, owner, repo);
				if (LastError.IsError) {
					if (LastError.Kind == GithubErrorKind.Network && Left(end) <= 0)
						break;
					return null;
				}
				if (run != null && run.Status == "completed")
					return run;
				left = Left(end);
				if (left <= 0)
					break;
				Thread.Sleep(Math.Min(Math.Max(100, interval), left));
			}
		} finally {
			Timeout = saved;
		}
		Fail(new GithubError { Kind = GithubErrorKind.Network, Method = "GET", Url = Repo(owner, repo) + "/actions/workflows/" + Q(workflow) + "/runs",
			Message = "timeout after " + timeout + " ms waiting for the run of " + workflow + " on " + reference + (run != null ? " (" + run.Status + ")" : " (no run yet)") });
		return null;
	}

	/// <summary>The milliseconds left until a deadline, zero or less once it passed.</summary>
	private static int Left(DateTime end) {
		return (int)Math.Ceiling((end - DateTime.UtcNow).TotalMilliseconds);
	}

	// ---------------------------------------------------------------------------------------------
	// Pull requests
	// ---------------------------------------------------------------------------------------------

	/// <summary>
	/// The pull request of a head branch of the repository's owner, in a state (all, open, closed).
	/// Null when there is none (no failure), or on a failure, in LastError.
	/// </summary>
	public GithubPullRequest? FindPullRequest(string head, string state = "all", string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/pulls?head=" + Q((owner ?? Owner) + ":" + head) + "&state=" + Q(state);
		GithubPullRequest? found = null;
		bool ok = Pages(url, item => {
			found = ReadPull(item);
			return false;
		}, 1);
		return ok ? found : null;
	}

	/// <summary>
	/// Opens a pull request of head into base. The body is the text given, or the content of bodyFile
	/// when given. Returns it; null on a failure (Invalid with GitHub's message when one exists).
	/// </summary>
	public GithubPullRequest? CreatePullRequest(string @base, string head, string title, string body = "", string? bodyFile = null, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/pulls";
		if (bodyFile != null) {
			if (!Files.Exists(bodyFile)) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "POST", Url = url, Message = "the body file does not exist: " + bodyFile });
				return null;
			}
			body = Files.ReadTextFile(bodyFile).ToString();
		}
		Reply? reply = Call("POST", url, new { title = title, head = head, @base = @base, body = body }, write: true);
		if (reply == null)
			return null;
		using JsonDocument? doc = Parse(reply, "POST", url);
		return doc == null ? null : ReadPull(doc.RootElement);
	}

	// ---------------------------------------------------------------------------------------------
	// Releases
	// ---------------------------------------------------------------------------------------------

	/// <summary>
	/// Finds the release of a tag, drafts included: the releases of the repository are listed, so a
	/// draft (which the lookup by tag never returns) is found too. Needs the token to see the drafts.
	/// </summary>
	/// <param name="tag">The tag the release names.</param>
	/// <param name="release">The release, or null when the repository has none for the tag.</param>
	/// <param name="owner">The owner, the instance's when null.</param>
	/// <param name="repo">The repository, the instance's when null.</param>
	/// <returns>True when the listing was read (found or not); false when a request failed, with the reason in LastError.</returns>
	public bool FindRelease(string tag, out GithubRelease? release, string? owner = null, string? repo = null) {
		Begin();
		GithubRelease? found = null;
		bool ok = Pages(Repo(owner, repo) + "/releases", item => {
			if (S(item, "tag_name") == tag) {
				found = ReadRelease(item);
				return false;
			}
			return true;
		});
		release = found;
		return ok;
	}

	/// <summary>
	/// Reads a release by its id, drafts included, with its assets.
	/// </summary>
	/// <param name="releaseId">The release id.</param>
	/// <param name="owner">The owner, the instance's when null.</param>
	/// <param name="repo">The repository, the instance's when null.</param>
	/// <returns>The release, or null when the request failed, with the reason in LastError.</returns>
	public GithubRelease? GetRelease(string releaseId, string? owner = null, string? repo = null) {
		Begin();
		return ReadReleaseById(releaseId, owner, repo);
	}

	private GithubRelease? ReadReleaseById(string releaseId, string? owner, string? repo) {
		string url = Repo(owner, repo) + "/releases/" + Q(releaseId);
		Reply? reply = Call("GET", url);
		if (reply == null)
			return null;
		using JsonDocument? doc = Parse(reply, "GET", url);
		return doc == null ? null : ReadRelease(doc.RootElement);
	}

	/// <summary>
	/// The releases of the repository, every page read, drafts (they need a token) and prereleases
	/// kept or left out by the flags. Null on a failure.
	/// </summary>
	public List<GithubRelease>? ListReleases(bool drafts = true, bool prereleases = true, int limit = 0, string? owner = null, string? repo = null) {
		Begin();
		List<GithubRelease> releases = new List<GithubRelease>();
		bool ok = Pages(Repo(owner, repo) + "/releases", item => {
			GithubRelease r = ReadRelease(item);
			if ((r.Draft && !drafts) || (r.Prerelease && !prereleases))
				return true;
			releases.Add(r);
			return limit <= 0 || releases.Count < limit;
		});
		return ok ? releases : null;
	}

	private static GithubRelease ReadRelease(JsonElement item) {
		string upload = S(item, "upload_url");
		int brace = upload.IndexOf('{');
		GithubRelease release = new GithubRelease {
			Id = L(item, "id").ToString(),
			Tag = S(item, "tag_name"),
			Name = S(item, "name"),
			Draft = B(item, "draft"),
			Prerelease = B(item, "prerelease"),
			Url = S(item, "html_url"),
			UploadUrl = brace >= 0 ? upload.Substring(0, brace) : upload
		};
		JsonElement assets = O(item, "assets");
		if (assets.ValueKind == JsonValueKind.Array) {
			foreach (JsonElement a in assets.EnumerateArray()) {
				GithubAsset asset = new GithubAsset {
					Id = L(a, "id").ToString(),
					Name = S(a, "name"),
					State = S(a, "state"),
					Size = L(a, "size"),
					Digest = S(a, "digest")
				};
				release.Assets[asset.Name] = asset;
			}
		}
		return release;
	}

	/// <summary>
	/// Returns the release ID for a given tag if the release already exists on GitHub. 
	/// If the release does not exist, it returns an empty string.
	/// </summary>
	/// <param name="tag">Tag to query for</param>
	/// <param name="owner">The owner, the instance's when null.</param>
	/// <param name="repo">The repository, the instance's when null.</param>
	/// <returns>The release id or empty if failed or does not exists</returns>
	public string GetReleaseID(string tag, string? owner = null, string? repo = null) {
		Begin();
		Resolve();
		// With a token the drafts are found too, so a draft created by an earlier run is reused
		// instead of a second one being created; without a token only published releases are
		if (resolvedToken.Length > 0) {
			if (!FindRelease(tag, out GithubRelease? found, owner, repo))
				return "";
			if (found == null) {
				Verbose("release " + tag + " does not exist yet");
				return "";
			}
			Verbose("release " + tag + " exists with id " + found.Id + (found.Draft ? " (draft)" : ""));
			return found.Id;
		}
		//
		// Check if the release already exists on github, if it does, abort
		string url = Repo(owner, repo) + "/releases/tags/" + PathOf(tag);
		Reply? reply = Call("GET", url, missingIsAnswer: true);
		if (reply == null || reply.Status == 404) {
			Verbose("release " + tag + " does not exist yet");
			return "";
		}
		using JsonDocument? doc = Parse(reply, "GET", url);
		if (doc == null)
			return "";
		string id = L(doc.RootElement, "id").ToString();
		Verbose("release " + tag + " exists with id " + id);
		return id;
	}

	/// <summary>
	/// Creates a new release on GitHub for the specified tag. If the release already exists, it returns the existing release ID.
	/// The release is created as a draft by default, and the notes are used as the release body.
	/// </summary>
	/// <param name="tag">The tag name for the release (e.g., "v1.0.0").</param>
	/// <param name="name">The name of the release.</param>
	/// <param name="notes">The body or description of the release, which can include markdown.</param>
	/// <param name="draft">Whether to create the release as a draft (default is true).</param>
	/// <param name="owner">The owner, the instance's when null.</param>
	/// <param name="repo">The repository, the instance's when null.</param>
	/// <returns>The release ID if successful, or an empty string if failed.</returns>
	public string CreateRelease(string tag, string name, string notes, bool draft = true, string? owner = null, string? repo = null) {
		Begin();
		string url = Repo(owner, repo) + "/releases";
		// Without a credential nothing is sent
		if (!Ready("POST", url, true))
			return "";
		//
		// Check if the release already exists
		string existingId = GetReleaseID(tag, owner, repo);
		if (LastError.IsError)
			return "";
		if (existingId != "")
			return existingId;
		//
		// Create the release on GitHub
		Begin();
		Reply? reply = Call("POST", url, new { tag_name = tag, name = name, body = notes, draft = draft }, write: true);
		if (reply == null)
			return "";
		using JsonDocument? doc = Parse(reply, "POST", url);
		if (doc == null)
			return "";
		string id = L(doc.RootElement, "id").ToString();
		Verbose("release " + tag + " created with id " + id);
		return id;
	}

	/// <summary>
	/// Uploads an array of files as assets to the specified GitHub release.
	/// An asset the release already has, complete and byte-identical, is skipped; one whose upload did not finish is
	/// deleted and uploaded again. So a run that failed halfway can be run again as it is.
	/// </summary>
	/// <param name="releaseId">The ID of the release to upload assets to.</param>
	/// <param name="filePaths">Array of file paths to upload as assets.</param>
	/// <param name="owner">The owner, the instance's when null.</param>
	/// <param name="repo">The repository, the instance's when null.</param>
	/// <returns>True if all files were uploaded successfully, false otherwise.</returns>
	public bool UploadAssets(string releaseId, string[] filePaths, string? owner = null, string? repo = null) {
		Begin();
		if (!Ready("POST", Repo(owner, repo) + "/releases/" + releaseId + "/assets", true))
			return false;
		// An asset the release already has, complete, is skipped, so a run that failed halfway is run
		// again as it is; one whose upload did not finish is deleted and uploaded again
		GithubRelease? release = ReadReleaseById(releaseId, owner, repo);
		if (release == null)
			return false;
		string uploadBase = release.UploadUrl.Length > 0 ? release.UploadUrl : (host == "github.com" ? "https://uploads.github.com" : "https://" + host + "/api/uploads") + "/repos/" + Q(owner ?? Owner) + "/" + Q(repo ?? Repository) + "/releases/" + Q(releaseId) + "/assets";
		foreach (string filePath in filePaths) {
			string fileName = System.IO.Path.GetFileName(filePath);
			if (!Files.Exists(filePath)) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "POST", Url = uploadBase, Message = "the file does not exist: " + filePath });
				return false;
			}
			if (release.Assets.TryGetValue(fileName, out GithubAsset? existing)) {
				if (existing.State == "uploaded") {
					if (!VerifyAsset(existing, filePath, Repo(owner, repo) + "/releases/assets/" + Q(existing.Id)))
						return false;
					Verbose("verified asset already on the release: " + fileName);
					continue;
				}
				if (Call("DELETE", Repo(owner, repo) + "/releases/assets/" + Q(existing.Id), write: true) == null)
					return false;
				Verbose("unfinished asset deleted: " + fileName);
			}
			if (!Upload(uploadBase + "?name=" + Q(fileName), filePath))
				return false;
			Verbose("asset uploaded: " + fileName);
		}
		return true;
	}

	// Never replace a completed asset on retry. Older hosts may omit the digest, so verify
	// those by reading the asset itself without keeping a second copy on disk.
	private bool VerifyAsset(GithubAsset asset, string path, string url) {
		using var cts = new CancellationTokenSource(Timeout);
		try {
			string local = Files.Hash(path);
			if (local.Length == 0) {
				Fail(new GithubError { Kind = GithubErrorKind.Failed, Method = "GET", Url = url, Message = "cannot hash " + path });
				return false;
			}
			if (new FileInfo(path).Length == asset.Size) {
				string digest = asset.Digest;
				if (!digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) {
					using var response = Exchange("GET", url, null, "application/octet-stream", cts.Token);
					if (!response.IsSuccessStatusCode) {
						Fail(Classify("GET", url, Read(response, response.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult())));
						return false;
					}
					using Stream stream = response.Content.ReadAsStreamAsync(cts.Token).GetAwaiter().GetResult();
					using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
					byte[] buffer = new byte[81920];
					int count;
					while ((count = stream.ReadAsync(buffer, 0, buffer.Length, cts.Token).GetAwaiter().GetResult()) > 0) {
						hash.AppendData(buffer, 0, count);
						cts.CancelAfter(Timeout);
					}
					digest = "sha256:" + Convert.ToHexString(hash.GetHashAndReset());
				}
				if (string.Equals(digest, "sha256:" + local, StringComparison.OrdinalIgnoreCase))
					return true;
			}
			Fail(new GithubError { Kind = GithubErrorKind.Conflict, Method = "GET", Url = url, Message = "uploaded asset differs from " + path });
			return false;
		} catch (Exception e) when (e is not Kltv.Kombine.ScriptAbortException) {
			Fail(NetworkError("GET", url, e, cts.IsCancellationRequested));
			return false;
		}
	}

	/// <summary>Uploads a file as an asset; the timeout counts the time without progress.</summary>
	private bool Upload(string url, string filePath) {
		using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
		try {
			using FileStream file = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using HttpResponseMessage response = Exchange("POST", url, () => {
				// Each request of the exchange (a redirect replays it) sends the file from its start
				file.Position = 0;
				StreamContent content = new StreamContent(new IdleStream(file, cts, Timeout));
				content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
				content.Headers.ContentLength = file.Length;
				return content;
			}, JsonType, cts.Token);
			string body = response.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
			Reply reply = Read(response, body);
			Verbose("POST " + url + " -> " + reply.Status);
			if (reply.Status == 201)
				return true;
			Fail(Classify("POST", url, reply));
			return false;
		} catch (Exception e) when (e is not Kltv.Kombine.ScriptAbortException) {
			Fail(NetworkError("POST", url, e, cts.IsCancellationRequested));
			return false;
		}
	}

	/// <summary>
	/// Downloads an asset of the release of a tag (drafts included with a token) into a folder, through
	/// a temporary file moved into place, so a failure leaves no file. The token goes only to GitHub's
	/// hosts, not to the storage host of the redirect. Returns the path; null on a failure (NotFound
	/// names the release or the asset).
	/// </summary>
	public string? DownloadAsset(string tag, string assetName, string folder, string? owner = null, string? repo = null) {
		Begin();
		if (!FindRelease(tag, out GithubRelease? release, owner, repo))
			return null;
		string releases = Repo(owner, repo) + "/releases";
		if (release == null) {
			Fail(new GithubError { Kind = GithubErrorKind.NotFound, Method = "GET", Url = releases, Message = "no release for the tag " + tag });
			return null;
		}
		if (!release.Assets.TryGetValue(assetName, out GithubAsset? asset)) {
			Fail(new GithubError { Kind = GithubErrorKind.NotFound, Method = "GET", Url = releases + "/" + release.Id, Message = "the release " + tag + " has no asset " + assetName });
			return null;
		}
		if (!Folders.Exists(folder))
			Folders.Create(folder);
		string target = System.IO.Path.Combine(folder, assetName);
		// A name no file has: only the file this call creates is ever removed
		string partial;
		do {
			partial = System.IO.Path.Combine(folder, "." + assetName + "." + Guid.NewGuid().ToString("N").Substring(0, 12) + ".download");
		} while (Files.Exists(partial));
		bool created = false;
		string url = releases + "/assets/" + Q(asset.Id);
		using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
		try {
			using (HttpResponseMessage response = Exchange("GET", url, null, "application/octet-stream", cts.Token)) {
				int code = (int)response.StatusCode;
				Verbose("GET " + url + " -> " + code);
				if (code < 200 || code >= 300) {
					string body = response.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
					Fail(Classify("GET", url, Read(response, body)));
					return null;
				}
				using Stream input = response.Content.ReadAsStreamAsync(cts.Token).GetAwaiter().GetResult();
				using FileStream output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None);
				created = true;
				byte[] buffer = new byte[81920];
				while (true) {
					cts.CancelAfter(Timeout);
					int read = input.ReadAsync(buffer, 0, buffer.Length, cts.Token).GetAwaiter().GetResult();
					if (read == 0)
						break;
					output.Write(buffer, 0, read);
				}
			}
			// Moved into place once whole (the API has no move of a file)
			File.Move(partial, target, true);
			created = false;
			return target;
		} catch (Exception e) when (e is not Kltv.Kombine.ScriptAbortException) {
			Fail(NetworkError("GET", url, e, cts.IsCancellationRequested));
			return null;
		} finally {
			if (created && Files.Exists(partial))
				Files.Delete(partial);
		}
	}

	/// <summary>
	/// Publishes a draft release by setting it to non-draft and making it the latest release.
	/// </summary>
	/// <param name="releaseId">The ID of the release to publish.</param>
	/// <param name="owner">The owner, the instance's when null.</param>
	/// <param name="repo">The repository, the instance's when null.</param>
	/// <returns>True if the release was published successfully, false otherwise.</returns>
	public bool PublishRelease(string releaseId, string? owner = null, string? repo = null) {
		Begin();
		//
		// Update the release to publish it
		Reply? reply = Call("PATCH", Repo(owner, repo) + "/releases/" + Q(releaseId), new { draft = false, make_latest = "true" }, write: true);
		if (reply == null)
			return false;
		Verbose("release " + releaseId + " published");
		return true;
	}

	/// <summary>
	/// A stream read for an upload: every read gives the transfer the timeout again, so it counts the
	/// time without progress, not the whole upload.
	/// </summary>
	private sealed class IdleStream : Stream {
		private readonly Stream inner;
		private readonly CancellationTokenSource cts;
		private readonly int idle;
		public IdleStream(Stream inner, CancellationTokenSource cts, int idle) {
			this.inner = inner;
			this.cts = cts;
			this.idle = idle;
		}
		public override bool CanRead { get { return true; } }
		public override bool CanSeek { get { return inner.CanSeek; } }
		public override bool CanWrite { get { return false; } }
		public override long Length { get { return inner.Length; } }
		public override long Position { get { return inner.Position; } set { inner.Position = value; } }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) {
			cts.CancelAfter(idle);
			return inner.Read(buffer, offset, count);
		}
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) {
			cts.CancelAfter(idle);
			return inner.ReadAsync(buffer, cancellationToken);
		}
		public override long Seek(long offset, SeekOrigin origin) { return inner.Seek(offset, origin); }
		public override void SetLength(long value) { throw new NotSupportedException(); }
		public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
	}
}
