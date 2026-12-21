[Back to the extensions index](../extensions.md)

# github.csx

Client for the GitHub releases API: create a release, upload its assets and publish it.
This repository's own [kombine.csx](../../kombine.csx) uses it in the `release` action to
publish the tool packages. A release interrupted halfway is finished by running the same calls
again: the draft created before is found and reused, and the assets already uploaded are skipped. Requires Kombine 1.5 (the file declares it with
`#pragma kombine requires 1.5`).

```csharp
#load "extensions/github.csx"
```

Set `Owner`, `Repository` and `Token` once on the instance; every call uses them.

| Member | Description |
| --- | --- |
| `string Owner`, `string Repository` | Repository coordinates (e.g. `kollective-networks` / `kltv.kombine`). |
| `string Token` | GitHub API token with permissions to manage releases. |
| `string GetReleaseID(string tag)` | Returns the release id for a tag, or empty if it does not exist. With a token, a draft is found too (through `FindRelease`), so `CreateRelease` reuses the draft of an earlier run instead of creating a second one. |
| `bool FindRelease(string tag, out GithubRelease? release)` | The release of a tag, drafts included (the releases are listed; the lookup by tag never returns a draft), or null when there is none. False when a request failed, with the reason in `LastError`. |
| `GithubRelease? GetRelease(string releaseId)` | A release by id: `Id`, `Tag`, `Draft` and its `Assets` by file name (`Id`, `Name`, `State`). Null when the request failed. |
| `string LastError` | The reason of the last request that failed in `FindRelease`, `GetRelease` or `UploadAssets`, empty otherwise. |
| `string CreateRelease(string tag, string name, string notes, bool draft = true)` | Creates a release (draft by default) and returns its id. If the release already exists, the existing id is returned. |
| `bool UploadAssets(string releaseId, string[] filePaths)` | Uploads the given files as release assets. An asset the release already has, complete, is skipped; one whose upload did not finish is deleted and uploaded again. |
| `bool PublishRelease(string releaseId)` | Publishes the (draft) release. |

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

[Back to the extensions index](../extensions.md)
