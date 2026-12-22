[Back to the extensions index](../extensions.md)

# github.csx

Client for the GitHub releases API: create a release, upload its assets and publish it.
This repository's own [kombine.csx](../../kombine.csx) uses it in the `release` action to
publish the tool packages. A release interrupted halfway is finished by running the same calls
again: the draft created before is found and reused, and the assets already uploaded are skipped. Requires Kombine 1.5 (the file declares it with
`#pragma kombine requires 1.5`). Since 1.8 it requires Kombine 1.8 (`#pragma kombine requires 1.8`).

Since 1.8 it also signs in without a token from the developer's existing login (see
[Sign-in](#sign-in)), and offers typed verbs for the rest of the GitHub work scripts did through
the gh CLI: account and access checks, refs and tags, history, files, CI runs, pull requests,
the release list and asset downloads. Scripts then need neither gh nor a stored token.

```csharp
#load "extensions/github.csx"
```

Set `Owner`, `Repository` and `Token` once on the instance; every call uses them.

| Member | Description |
| --- | --- |
| `string Owner`, `string Repository` | Repository coordinates (e.g. `kollective-networks` / `kltv.kombine`). |
| `string Token` | GitHub API token with permissions to manage releases. When set it always wins; when empty, `Auth = Auto` looks for one (see [Sign-in](#sign-in)). |
| `GithubAuth Auth` | `Auto` (default): the script's `Token`, else a token found by the sign-in, else anonymous. `Explicit`: `Token` only, else anonymous, as before 1.8. |
| `string Host` | `github.com` by default. A GitHub Enterprise host uses `https://<host>/api/v3`, and is the host asked to `git credential fill` and `gh --hostname`. |
| `string AuthRepository` | The repository whose local configuration pins the account; empty (default): the working folder. |
| `int Timeout` | Milliseconds a request may take, and each git or gh step of the sign-in; for an asset upload or download, the time without progress. 30000 by default. A request that runs out is `Network`. |
| `bool ExitOnError` | False by default; when true, a failure aborts the script with `LastError`. |
| `GithubAuthSource AuthSource` | Where the token came from: `Token`, `Environment`, `GitCredential`, `GhUser`, `GhActive` or `Anonymous`. |
| `string Login` | The account the calls run as, after the account check; empty when anonymous or when the sign-in failed. |
| `string GetToken()` | The token, to hand to another tool (`docker login ghcr.io --password-stdin`); empty when anonymous or when the sign-in failed. |
| `string GetReleaseID(string tag)` | Returns the release id for a tag, or empty if it does not exist. With a token, a draft is found too (through `FindRelease`), so `CreateRelease` reuses the draft of an earlier run instead of creating a second one. |
| `bool FindRelease(string tag, out GithubRelease? release)` | The release of a tag, drafts included (the releases are listed; the lookup by tag never returns a draft), or null when there is none. False when a request failed, with the reason in `LastError`. |
| `GithubRelease? GetRelease(string releaseId)` | A release by id: `Id`, `Tag`, `Draft` and its `Assets` by file name (`Id`, `Name`, `State`). Null when the request failed. |
| `string LastError` | The reason of the last request that failed in `FindRelease`, `GetRelease` or `UploadAssets`, empty otherwise. Since 1.8 a `GithubError`, set by every verb (see [Errors](#errors)); it converts to its text, empty without a failure. |
| `string CreateRelease(string tag, string name, string notes, bool draft = true)` | Creates a release (draft by default) and returns its id. If the release already exists, the existing id is returned. |
| `bool UploadAssets(string releaseId, string[] filePaths)` | Uploads the given files as release assets. An asset the release already has, complete, is skipped; one whose upload did not finish is deleted and uploaded again. A redirected upload (307, 308) sends the whole file again to the new address. Skipping requires matching size and SHA-256. If the server omits its digest the client streams the asset to verify it. A mismatch returns `Conflict` and preserves the asset. |
| `bool PublishRelease(string releaseId)` | Publishes the (draft) release. |

Since 1.8 every one of these verbs takes `string? owner = null, string? repo = null` last, falling
back to `Owner` and `Repository`; they print only at verbose level (the reason of a failure is in
`LastError`); `GithubRelease` adds `Name`, `Prerelease` and `Url` (the release page) and
`GithubAsset` adds `Size`; `CreateRelease`, `UploadAssets` and `PublishRelease` fail before sending
anything when there is no credential, and `UploadAssets` uploads to the address the release gives.

```csharp
#load "extensions/github.csx"

Github github = new Github();
github.Owner = "myorg";
github.Repository = "myrepo";
github.Token = KValue.Import("github_token").ToString();
string id = github.CreateRelease("v1.0", "Release 1.0", "Notes here", true);
github.UploadAssets(id, new string[] { "out/pkg/app.zip" });
github.PublishRelease(id);
```

## Sign-in

With no `Token` set by the script (and `Auth = Auto`, the default), the first source that gives a
token is used. The sign-in runs once per instance, at the first call; changing `Token`, `Auth`,
`Host` or `AuthRepository` makes it run again.

| # | Source | `AuthSource` | Rule |
| --- | --- | --- | --- |
| 1 | `Token` set by the script | `Token` | Always wins. |
| 2 | `GH_TOKEN`, then `GITHUB_TOKEN` (github.com); `GH_ENTERPRISE_TOKEN`, then `GITHUB_ENTERPRISE_TOKEN` (another `Host`) | `Environment` | For CI and automation. No account check. The variables of the host only, as gh reads them: a github.com token is never sent to an Enterprise host. |
| 3 | The account pinned in the repository | `GitCredential`, `GhUser` | `credential.https://<host>.username` in the local configuration of `AuthRepository`. Its token is asked to git (`git credential fill` in that repository, so the repository's own helpers answer, the setup the git extension's inheritance keeps in clones), then to gh for that account (`gh auth token --user`; skipped by a gh too old to have `--user`). |
| 4 | gh's active account | `GhActive` | `gh auth token --hostname <host>`. When the repository pins an account, only after git and gh had no token for it, and the account check then refuses gh's account if it differs. |
| 5 | None | `Anonymous` | Reads of public data only. |

**The account check.** A token from source 3 or 4 is checked once (`GET /user`). When the
repository pins an account and the token is for another, the sign-in fails: `LastError` names both
accounts and the source, every call fails with it, and nothing falls back to another account.

**No side effects.** Every git and gh step runs with `GIT_TERMINAL_PROMPT=0`,
`GCM_INTERACTIVE=never` and no askpass program, for that step only, and with `Timeout`: a source
that would prompt or runs out gives nothing, and the next one is asked. The extension never runs
`git credential approve` or `reject`, so no stored credential is written, changed or erased.

**The token** is never printed, logged, exported to the environment of child scripts or tools, nor
written to disk; any message that could hold it is masked. `GetToken()` hands it to a script that
needs it for another tool.

**Anonymous.** A write verb fails before sending anything (`Unauthorized`, no credential); a read
sends no `Authorization` header. GitHub allows 60 anonymous calls an hour; past them a call fails
with `RateLimited` and the time the limit resets. `AuthSource == Anonymous` lets a script refuse
to go on.

**Scopes.** Tokens from different sources have different scopes: a credential manager's token can
lack `read:packages` or `read:org`, which a gh token may have. A 403 for a scope the token lacks is
`MissingScope`, with the scopes the call accepts (`X-Accepted-OAuth-Scopes`) and those the token has
(`X-OAuth-Scopes`). `RequireScopes("read:packages")` checks them once, up front; a token that
reports no scopes (fine-grained) cannot be checked, and passes.

**Compatibility.** `Auth = Explicit` keeps the behaviour before 1.8: `Token` or nothing. Under
`Auto`, a script that leaves `Token` empty and gets one from the sign-in sees the drafts:
`GetReleaseID` (and so `CreateRelease`) finds a draft left by an earlier run and reuses it instead
of creating a second one.

```csharp
#load "extensions/github.csx"

Github github = new Github { Owner = "myorg", Repository = "myrepo" };
if (github.AuthSource == GithubAuthSource.Anonymous)
	Msg.PrintAndAbort("Sign in to GitHub first (gh auth login, or a credential for this repository).");
Msg.Print("GitHub as " + github.Login + ", from " + github.AuthSource);
if (!github.RequireScopes("read:packages"))
	Msg.PrintAndAbort(github.LastError);
Exec("docker", "login ghcr.io -u " + github.Login + " --password-stdin", false, github.GetToken());
```

## Errors

Every verb resets `LastError` and, on a failure, returns null or false and sets it: the category
(`Kind`), the HTTP status (`Status`, zero when no response came or nothing was sent), the method
(`Method`), the address (`Url`) and GitHub's message (`Message`), any token masked. With
`ExitOnError` the failure aborts the script instead. Detail lines go to the verbose level only.
The abort carries the error of the failure as it is (a 404 stays `NotFound` with its status), and
`LastError` holds it after the abort is caught.

| `Kind` | When |
| --- | --- |
| `NotFound` | 404. |
| `Unauthorized` | 401, a write with no credential, or a sign-in refused by the account check. |
| `Forbidden` | A 403 that is neither a missing scope nor a rate limit. |
| `MissingScope` | A 403 for a scope the token lacks: `NeededScopes`, `TokenScopes`. |
| `RateLimited` | 403 or 429 with `X-RateLimit-Remaining: 0` or `Retry-After`: `Reset` says when it resets. |
| `Conflict` | 409, or a ref (tag, branch) that already exists. |
| `Invalid` | 422, with GitHub's message (a pull request that already exists, for instance). |
| `Network` | No response: a DNS or TLS failure, no route, a `Timeout` run out. Never reported as `NotFound`. |
| `Failed` | Another status, an answer that could not be read, a local file missing. |

A verb whose answer is "there is none" (`CanRead`, `IsOrgMember`, `GetBranchCommit`,
`GetLatestRun`, `FindPullRequest`, `FindRelease`) returns false or null **without** a failure, so
`LastError.IsError` tells a missing thing from a call that failed.

## Verbs

Every verb takes `string? owner = null, string? repo = null` last (except those that name the
repository themselves), so one instance works on several repositories. Lists follow the paging
(`Link: rel="next"`, 100 a page) to the end, or to the `limit` given. Refs and paths with `/` stay
paths.

| Verb | Returns |
| --- | --- |
| `GithubUser? GetUser()` | The account of the token: `Login`, `Name`. |
| `bool IsOrgMember(string org)` | True only for an active membership; false when not (a 404 is an answer). A missing `read:org` is `MissingScope`. |
| `bool CanRead(string owner, string repo)` | True when the repository is visible to the account; false when not. |
| `bool RequireScopes(params string[] scopes)` | True when the token has them (a wider scope counts for a narrower one). |
| `string? GetBranchCommit(string branch)` | The commit SHA; null when the branch does not exist. |
| `string? GetTagCommit(string tag)` | The commit SHA; an annotated tag is followed to its commit. `NotFound` for a missing tag; `Invalid` for a tag that names a tree or a blob, never its SHA as a commit. |
| `List<string>? ListTags(string prefix = "", int limit = 0)` | The tag names starting with the prefix, without `refs/tags/`. |
| `string? CreateTag(string tag, string commit, string message)` | Creates an annotated tag (the tag object, then its ref); returns the tag object's SHA. `Conflict` when it exists. |
| `bool CreateBranch(string name, string commit)` | Creates a branch on a commit. `Conflict` when it exists. |
| `GithubComparison? Compare(string base, string head)` | `Status` (ahead, behind, identical, diverged), `AheadBy`, `BehindBy`, `Commits` (every page). |
| `GithubCommit? GetCommit(string sha)` | A commit by SHA, short SHA, branch or tag: `Sha` (full), `Message`, `Author`, `Date` (committer date), the `since` of `ListCommits`. |
| `List<GithubFileChange>? GetCommitFiles(string sha)` | The files of a commit, `Path` and `Status`, every page. |
| `List<GithubCommit>? ListCommits(string? branch = null, string? path = null, DateTime? since = null, int limit = 0)` | The commits, newest first; every filter optional. |
| `GithubFile? GetFile(string path, string? reference = null)` | `Content` (decoded), `Sha` (the blob), `Path`. A missing file is `NotFound`, never an empty text. A file the contents API does not inline (over 1 MB, encoding `none`) is read raw (`application/vnd.github.raw`); raw content that comes empty for a file with a size is `Failed`. The raw request uses the blob SHA so the content stays consistent if a branch moves. |
| `string? PutFile(string path, string branch, string content, string message)` | Creates or updates the file in one call (its blob SHA is read first when it exists); returns the commit SHA. |
| `GithubRun? GetLatestRun(string workflow, string reference, string event = "push")` | The latest run of a workflow (file name or id) for a branch, or a tag for push events: `Id`, `Status`, `Conclusion`, `Url`, `HeadSha`, `Created`. Null when there is none. |
| `GithubRun? WaitForRun(string workflow, string reference, int timeout, int interval, string event = "push")` | Asks every `interval` ms until the run is completed; `Network` when `timeout` ms run out. The pause and each request are bounded by the time left, so it never runs a whole interval past `timeout`. Prints nothing. |
| `GithubPullRequest? FindPullRequest(string head, string state = "all")` | The pull request of a branch of the owner: `Number`, `Url`, `State`, `Merged`. Null when there is none. |
| `GithubPullRequest? CreatePullRequest(string base, string head, string title, string body = "", string? bodyFile = null)` | Opens it, the body from the text or from `bodyFile`. `Invalid` with GitHub's message when one exists. |
| `List<GithubRelease>? ListReleases(bool drafts = true, bool prereleases = true, int limit = 0)` | The releases, every page; drafts need a token. |
| `string? DownloadAsset(string tag, string assetName, string folder)` | Downloads an asset of the release of a tag (drafts with a token) into the folder and returns its path. The token goes to GitHub's hosts only, never to the storage host it redirects to; the file is written aside and moved into place, so a failure leaves none. The file aside has a name no file has (`.<asset>.<12 hex digits>.download`), and only the one the call wrote is removed: a file of the folder is never deleted for its name. `NotFound` names the release or the asset. |

```csharp
#load "extensions/github.csx"

Github hub = new Github { Owner = "myorg", Repository = "hub", ExitOnError = true };
List<string> tags = hub.ListTags("v");
string main = hub.GetBranchCommit("main");
GithubComparison changes = hub.Compare(tags.Last(), main);
GithubFile manifest = hub.GetFile("manifest.json", "main");
hub.PutFile("manifest.json", "main", manifest.Content.Replace("old", "new"), "Update the manifest");
GithubRun run = hub.WaitForRun("build.yml", "main", 30 * 60 * 1000, 30000);
hub.DownloadAsset("v1.2.0", "engine.zip", "deps", "myorg", "engine");
```

The example [examples/06.extensions/03.github](../../examples/06.extensions/03.github) checks the
sign-in sources, the error categories, the read verbs anonymously against a public repository,
and, with a token for the private test repository in `kltv_token`, the write verbs.

[Back to the extensions index](../extensions.md)
