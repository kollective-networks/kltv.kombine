## [unreleased]

### Features

### Bugfixes

## [1.8.26511201]

### Features

- GitHub extension: signs in without a token in the script (`Auth = Auto`, the default): `GH_TOKEN` or `GITHUB_TOKEN`; the account pinned in the repository (`credential.https://<host>.username`), its token from `git credential fill` there and then from `gh auth token --user`; gh's active account; else anonymous. A token from the repository or gh is checked against the pinned account, and a different account is refused, never used silently. Nothing prompts, no credential is stored or erased, each git or gh step has a timeout, and the token is never printed, logged or exported. `Login`, `AuthSource`, `GetToken()`, `RequireScopes()`, `Host` (GitHub Enterprise), `AuthRepository`, `Timeout`, `ExitOnError`; `Auth = Explicit` keeps the behaviour before 1.8. Under `Auto`, a script without a token that gets one finds the drafts, so an earlier draft is reused. See doc/extensions/github.md, Sign-in
- GitHub extension: typed verbs for the work scripts did through gh: `GetUser`, `IsOrgMember`, `CanRead`; `GetBranchCommit`, `GetTagCommit` (an annotated tag followed to its commit), `ListTags`, `CreateTag`, `CreateBranch`; `Compare`, `GetCommit`, `GetCommitFiles`, `ListCommits`; `GetFile`, `PutFile` (creates or updates in one call); `GetLatestRun`, `WaitForRun`; `FindPullRequest`, `CreatePullRequest`; `ListReleases`, `GithubRelease.Url`, `DownloadAsset` (the token never sent to the storage host, no partial file left). Every verb takes the owner and the repository as optional arguments, follows the paging of the lists, and reports a failure in `LastError`, now a `GithubError` by category (NotFound, Unauthorized, Forbidden, MissingScope, RateLimited, Conflict, Invalid, Network, Failed) with the status, method and address, the token masked; a network failure is never NotFound. The verbs print only at verbose level. The extension requires Kombine 1.8. See doc/extensions/github.md, Errors and Verbs

### Bugfixes

- Git protects untracked work on guarded resets and honors tag options during pull. Modder validates originals and leaves a project alone after journal retirement.
- ZIP and TAR preserve prior archives on failure. Binary generators reject overlapping files and recover from invalid dependency records. Clang relinks when a new library takes precedence.
- Child tools honor environment removals. Cancellation drains callbacks before queue reuse. Scoped copy failures stop child scripts. Inactive directives and mixed JSON properties are handled correctly.
- Release retries verify changelog edits and existing GitHub assets. Large GitHub file reads follow the original blob SHA.
- The engine restores a caller's folder stack, rejects missing script folders, skips inactive module loads and preserves argument boundaries. A tool completion callback can wait for another command.
- Failed downloads preserve prior files. Folder copies reject recursive destinations. ZIP and TAR retain empty directories. Modder retires only recorded backups and checks ownership of additions.
- Release recovery verifies the tagged changelog commit and package manifest. Failed version restoration retains its backup. Git updates inherited settings together and GitHub retries transient account failures.
- Clang and NASM use the script path. Clang tracks nested resource headers and changes to duplicate-symbol policy. Binary generators use unique temporary files and valid identifiers.
- Fixed list hashing, negative argument indexes, implicit YAML documents and inline XML documentation. The build examples report prerequisite failures.

- Git extension, authentication inheritance: the pin of a `Helper` profile keeps every value of a repeated `credential.*` key (`credential.helper`, `credential.<url>.helper`), in the order of the source, the empty value that resets the global helpers included; it kept only the last one, so the global credential manager still ran in the cloned target. A key is replaced whole, never added on top; `Pull` and `Fetch` refresh it the same way and remove the keys the source dropped, leaving the keys set by hand alone. Assigning `Git.Inherit` reads the sources again. A clone by commit keeps a `CloneOptions.Config` key given twice. See doc/extensions/git.md, Authentication inheritance
- Git extension, authentication inheritance: a source that dropped its last credential setting (its profile `None`) left its pin in the targets cloned before, as `Pull` and `Fetch` refreshed only when the inheritance applied; they now remove the pinned keys and the marker of a target whose marker names that source, keys set by hand left alone
- NASM and clang extensions: the duplicate check compared the paths as written, so `same.obj` and `./same.obj` passed and one unit overwrote the object of another; sources and objects are compared by full path (case aside on Windows and macOS) and the error names the repeated file. Bin2cpp and bin2obj, one output per binary: two binaries writing the same output were not checked at all; they fail with InvalidArgument
- `KombineCapture()`: `Output` and `Print()` indented the child's messages with the caller's `Msg.IndentWidth`, so a child printing 2 spaces a level showed 4 under a caller with 4; each captured message keeps the width it was printed with (`CapturedMessage.IndentWidth`, `Spaces`)
- GitHub extension: `GH_TOKEN` and `GITHUB_TOKEN` were taken for any `Host`, so an Enterprise host received the github.com token; another host takes `GH_ENTERPRISE_TOKEN` or `GITHUB_ENTERPRISE_TOKEN`, as gh does. `DownloadAsset` deleted `.<asset>.download` in the folder after a failure even when it had not written it; the file aside has a name of its own and only it is removed. `GetFile` returned an empty text without an error for a file over 1 MB (encoding `none`): it is read raw. With `ExitOnError`, a failed request was classified twice and aborted as `Network` with status 0: the abort carries the error of the answer. A redirected upload sent an empty body: the file is sent again from its start. `WaitForRun` could run a whole interval past its timeout: the pause and the requests are bounded by the time left. `GetTagCommit` returned the SHA of a tree or a blob as a commit: it is `Invalid`. The writes of the example use a name of their own per run and delete only what the run created
- `Tool.CommandSync` with an argument array: an empty argument reaches the program as an empty argument; it was lost, and the program read the next one in its place
- `mkb release` (this repository's kombine.csx): a package missing its tool passed, because the copy into the package and the compression were not checked; they are, and the release stops. A resumed release could tag other source than its packages, as the state kept only the version: it records the commit built, and the resume refuses any other HEAD than that commit, its release commit or the reopened changelog on top. The smoke tests ran on the `mkb` running the release, before the build: they run on the engine just built, before anything is committed. `release check restart` deleted the release in progress: with `check` nothing is deleted. A resume accepted a tag `Release-<version>` on another commit when HEAD was the commit built, and the Git stage reused it: an existing tag must be on the release commit of the packages, or the release stops. The backup of `src/version.cs` left by a killed build was restored before anything else, over an edit made since and even with `check`: it is restored only while the file is its stamped copy, and with `check` only reported
- GitHub extension: `CreateRelease`, `UploadAssets` and `PublishRelease` built their own headers and sent an empty `Bearer` without a token, getting a 401; `GetReleaseID` used another header style. Every call now takes its headers from one place, with the token of the sign-in, and a write without a credential fails before sending anything. `UploadAssets` uploads to the address the release gives instead of a fixed host
- Modder extension: an apply or a remove deleted any `<file>.modder.tmp` in the project, a file of the project that only had that name included. Each write now uses a temporary name no file has (`<file>.modder-<12 hex digits>.tmp`), written in the journal before the copy, and a later run removes only the one the journal names. A journaled remove wrote the bytes of `Org`, losing a local format the comparison had accepted (spaces, CRLF line ends): the apply keeps a copy of a project file that is not its original byte for byte, next to the journal (`<journal>.kept`, its SHA-256 in the journal), and the remove gives back that copy. See doc/extensions/modder.md, Journal

## [1.8.26511000]

### Features

- `KombineCapture()`: runs a child script with its output kept instead of shown, and returns a `KombineRun` with the exit code, the error and what the child printed (as text, and message by message); `Print()` shows it all as `Kombine()` would have, the whole failure reason included. It never aborts the caller. The progress reporters do not draw while it runs. It replaces the `Console.Out` redirections scripts wrote to keep a build quiet, which lost the reason of a child's failure and could leave the console redirected. `Kombine()` is unchanged. See doc/api.md, Quiet child runs
- `Share.SetScoped`: shares an object (`ICloneable`) scoped to the script and its children, replacing the one the script had; every child script receives its own copy when it starts. See doc/api.md, Share
- `Tool.Input`, `KeepInputOpen`, `OnStart`, `OnOutput` and `Tool.ToolInput`, and an `input` parameter on `Exec`: a script feeds the standard input of any program it launches, or drives it from what the program prints, sync or async. See doc/api.md, Tool
- `GenVersionBuildNumber(int year = 24)`: the year of the prefix can be given (its last two digits); without it the prefix stays 24. See doc/api.md, Global functions
- `Msg.IndentChildren` and `Msg.IndentWidth`: a script stops a child script from starting one indentation level deeper, so the caller decides where the child's output starts, however many scripts are in between, and sets the spaces per level (4 by default). A child that changes either does so for itself and its own children. It replaces printing with `RawPrint` and spaces of one's own to keep a quiet output aligned. Default output is unchanged. See doc/api.md, Msg
- `Files.Hash` and `Files.Verify`: the hash of a file (SHA-256 by default; SHA-512, and SHA-1 and MD5 for old checksums), and its check against the hash expected of it, a pinned download for instance. `Verify` refuses an empty or malformed expected value, reports a mismatch with both hashes, can delete the file that failed and abort the script. It replaces the hash checks scripts kept of their own. See doc/api.md, Files
- Modder extension: a journal (`Journal`) so an apply or a remove interrupted by Ctrl+C or a crash is finished by running it again, and a remove restores only what the apply changed; the dates kept (`KeepDates`: a restored file gets back its date; `History`: applying the same mod again gives each file its date of last time), so a build that compares dates rebuilds nothing; `CompleteMod` and `RetireOnRemove`, to retire the journal once the caller has checked the project; `Compare` (`Whitespace`, the default as before, `Eol` for line ends only, `Exact`); `Progress`; `ExitOnError` and `LastError`. Every run plans every file before writing one and stops with nothing changed on a name that is not safe, a path that leaves the project, a link inside the project (`AllowLinks`) or a file the mod adds that the project already has. Files are written in one step through a temporary file, keep their attributes, and a file already in the state wanted is not written. It replaces the modders that projects kept of their own for this. See doc/extensions/modder.md
- `Folders.IsLink`: true for a junction or a symbolic link, dangling or not, never followed. `Files.Move` and `Files.Rename` take `overwrite`, which replaces the destination in one step: write a temporary file and rename it over a file to write it safely. See doc/api.md, Files and Folders
- NASM extension (`extensions/nasm.csx`): assembles x86 and x86-64 sources with NASM 2.16.03 or newer, one object per source, in the style of the clang extension: the output modes, the results per unit (`LastAssemble`), the diagnostics grouped per unit, the abort, defaults shared with child scripts (`SetAsDefault`), and up to date checks by content through the dependency files nasm writes, so an include changed assembles the units that include it and nothing else. The format of the host by default (`win64`, `elf64`, `macho64`) or any other, reproducible objects, debug information in the format of the platform. It depends on no other extension, so a script loads it beside clang or any other compiler and links the objects with that. See doc/extensions/nasm.md
- GitHub extension: `FindRelease` and `GetRelease` read a release with its assets, drafts included, and `LastError` keeps the reason of a request that failed. `UploadAssets` skips an asset the release already has and uploads again one whose upload did not finish, and `GetReleaseID` (so `CreateRelease`) finds a draft with a token: a release interrupted halfway is finished by running it again, where it failed on the first asset already uploaded or created a second draft. See doc/extensions/github.md
- The release of Kombine is one action, `mkb release`, which replaces `publish` and `release` of the root script: it checks first (main, nothing uncommitted, up to date, the token, the notes in the changelog, the version), runs the smoke tests, builds the packages, dates the changelog, commits, tags and pushes the release, publishes it on GitHub and opens the next unreleased section; a run that failed is finished by running it again. `mkb release internal` builds a version for internal use, with nothing committed or published. See doc/building.md, Releasing
- Clang extension: `ClangOptions.WholeLibraries`, static archives linked whole, so the objects nothing references (the ones that only register themselves) are kept. Each is found in `LibraryDirs` or by its path, and is an input of the link: an archive made again links again, where switches such as `-Wl,--whole-archive` in `SwitchesLD` were never inputs. The switch follows the target of the driver (`--whole-archive` for ELF and MinGW, `/WHOLEARCHIVE` for MSVC, `-force_load` for Apple). An empty list changes nothing in the command of a link. See doc/extensions/clang.md

### Bugfixes

- `GenVersionBuildNumber`: the minutes are counted from the start of the year in UTC, as the time they are counted to. The start was local, so the number moved by the offset of the time zone, and around New Year a build got the minutes of the new local year with the UTC year of the old one: a number far below the one built an hour before. The release script had its own copy with the prefix fixed to 26, which would have numbered a build of January 2027 below one of December 2026; it uses `GenVersionBuildNumber` with the year now
- Modder extension: files without an extension (`DEPS`, `OWNERS`, `BUILD`) are part of the mod; they were never verified, applied or removed. `VerifyMod` fails on a file the mod adds that the project already has: the apply overwrote it and the remove deleted it. A file written gets the current date: it got the date of its copy in `Org` or `Mod`, older than the last build, so a build that compares dates missed the change. A file was deleted before its copy was written, and a crash in between lost it. The folders the mod created are removed when empty, all of them (with a journal), not only the folder of the file. A placeholder alone in a subfolder is skipped, not only the one at the top. See doc/extensions/modder.md
- `Folders.Delete` never follows a junction or a symbolic link: it removes the link and leaves what it points to. Before, with `recurse` it deleted the content of the folder a link pointed to, outside the folder being deleted, and a link to an ancestor sent it there. It also clears read-only on the folder given (not only on what is inside), retries for about two seconds a file still in use or a folder not empty yet, deletes the rest when one entry cannot be deleted and names that entry in `LastError`, and without `recurse` fails before deleting anything when there are subfolders (`InvalidArgument`; before, it deleted the files and then failed with `IoError`). `Files.Delete` clears read-only and retries a file in use the same way. Scripts that kept a forced delete of their own for this can use `Folders.Delete(path, true)`. See doc/api.md, Folders
- Git extension: `GetModifiedFiles` leaves out deleted files, staged or not. It listed them, so a pre-commit hook that formats the modified files failed on a file that no longer exists and blocked the commit. See doc/extensions/git.md
- Child scripts give their caller's indentation back when they return: a child that aborted or failed inside an indented block, or opened a level and did not close it, left the rest of the caller's output shifted right, and a child that threw out of its run took one of its caller's own levels away
- `Kombine()`: when a child fails and the caller aborts (`exitonerror`, the default), the child's whole reason is printed under the abort line. Only its first line was, so a child that did not compile showed "Errors found compiling the script: X" without the compiler errors, and unresolved references or versions required lost their details; they were only in `Engine.LastError` and at verbose level. With `exitonerror` false nothing changes: the caller reads `Engine.LastError`. See doc/api.md
- A launched program never waits on a standard input nobody writes: the input is closed at once when the script gives none, and an exception in an output callback no longer stops the reading of the output. See doc/execution.md, Launched programs
- Linux and macOS: the cache no longer lands in `kombine/cache` of the working folder when the user has no `.config` folder: the folder is created, and with no home at all mkb stops with an error instead of using the working folder
- Windows: a shell whose working folder has a lower case drive letter (`c:\`, as VS Code starts its terminals) no longer compiles the scripts and builds the clang outputs again after one with `C:\`, and back. See doc/execution.md, The cache, and doc/extensions/clang.md, Up to date checks
- Clang extension: a resource is compiled with the `IncludeDirs`, the `Defines` and the `ProcessFile` arguments, as a C or C++ unit; a `.rc` including a header from an include folder or using a define of the build failed
- Clang extension: the defaults of `SetAsDefault()` are a stack, one level per script. A child script receives its own copy of its parent's defaults; what it sets or changes reaches the child scripts it starts and never its parent, and is gone when it returns, whether it succeeded, failed or aborted. Before, a child's `SetAsDefault()` was ignored once a parent had set the defaults, so a project built inside another one had to lend its own to the parent's object and give them back by hand, and a failure in between left them in the parent. Those workarounds still work and can be removed. The compile database and `Clang.Status` stay one for the run. See doc/extensions/clang.md

## [1.7.24438319]

### Breaking changes

- **Bin2cpp: the size is a `std::uint32_t`.** The generated sources define `<symbol>_size` as `std::uint32_t` (and include `<cstdint>`) instead of `unsigned long`, which is 4 bytes on Windows and 8 on Linux and macOS; the size now has the same width on every platform and the same as bin2obj's. A declaration of `unsigned long` in a script's header becomes `uint32_t`. Outputs are generated again once

### Features

- The extensions ship with the tool, in `extensions/` beside `mkb`, in every package and in the build output: a script that keeps no copy of its own loads `#load "extensions/clang.csx"` from there, so a project built inside another one loads the same file, shares its types, and no notice of two copies of one module is printed. See doc/extensions.md
- Clang extension: a new instance takes the defaults another copy of the extension shared (a parent script that loaded its own file), property by property, where it took none before and fell back to the built in ones. `ClangOptions.SharedDefaults()`, `CopyFrom(object)` and `CopyInto(object)` read and write the defaults across copies, so a project built inside another one can add its own to the parent's and give the parent's back. See doc/extensions/clang.md

### Bugfixes

- Clang extension: an output without a record is built. The check by dates kept for outputs of the earlier extension did not look at the command, so a unit that failed (its record removed, the object of its last good build kept) was taken as up to date once its sources were older than that object, and linked as it was; and an archive or a link whose first object changed lost its record and was taken as up to date from the dates of its inputs alone. An output built by an extension older than 1.6 is built once more
- Clang extension: an input written while the tools ran (a header saved during a long build) is recorded as changed, so the next call builds the output again; it was recorded with the content it had after the batch, and the edit was taken for one the output already had
- Clang extension: the `-v` of `ClangVerbose` (and the `v` of the archiver) is not part of the recorded command, so turning it on to look at a build compiles nothing again
- Bin2obj and bin2cpp: the record of an output holds the date and size an input had before it was read and the hash of the bytes read, so an input written while the output was made is generated again on the next call; it was hashed again after the write
- Tools that exit within a millisecond no longer fail at random on Linux and macOS: the launch read the process start time after starting it, which throws once the child has exited and been reaped, and the exception was taken for a failed launch (exit code -1, `ToolStatus.Failed`) although the tool had run. The start time is now taken from our own clock before the launch

## [1.7.24363778]

### Features

- `Env`: the environment the tools and the child scripts receive, from a script: get, set, remove, clean by list or wildcard, snapshot and restore, the path entries, where a tool resolves, require and forbid, and a batch file or shell script loaded into it. Generic: no toolchain list lives in the engine. See doc/api.md, Environment
- `kenv`: a reserved action that shows the environment the tools receive, and where the tools given resolve on the path. See doc/api.md, Script Basics
- `env.win.msvc.csx`: the environment of MSVC on Windows, the first of the `env.<platform>.<toolchain>` extensions. Finds the Visual Studio installations, toolsets and Windows SDKs through several sources (vswhere, the installer records, the registry, the folders, the environment), selects what the script requires (an option set is a requirement, strict at the precision given, that or newer with a trailing plus, or a range; an option unset takes the newest installed without an error), composes the variables Visual Studio provides without vcvarsall, clears the ones of a previous toolchain and restores them on request. See doc/extensions/env.win.msvc.md
- Clang extension: the include and library paths and the file each command's tool resolves to on the path are part of the records of the units, archives and links, so a toolchain switch builds everything again instead of mixing objects of two SDKs. See doc/extensions/clang.md

### Bugfixes

- The script environment ignores the case of the names on Windows, as the system does: `Import("PATH")` and `Import("Path")` read one variable, and an exported `PATH` replaces `Path` instead of adding a second one

## [1.6.24363661]

### Breaking changes

What no longer compiles or no longer runs, why, and what to change.

- **Clang extension: `Format` is an instance method.** `Clang.Format(files, args)` no longer compiles: the verb runs through the tool runner with the options of an instance and leaves its result in `LastFormat`. Call it on the instance the script already has, or on `new Clang()`.
- **Clang extension: `ClangOptions.LD` names the linker, not the driver.** The link is always driven by the C++ compiler of the options (`CXX`), and `LD` is passed to it as `-fuse-ld=<LD>` (`lld` by default, what the previous version forced on every link). A script that set `LD` to a compiler driver ("clang++", "clang++-16", "g++") now fails the link with "invalid linker name". Put the driver in `CXX` and in `LD` the linker name (`lld`, `gold`, `bfd`, `mold`, or a path), or an empty string to let the driver choose.
- **Bin2obj and bin2cpp: no `WasProcessed`.** Copies of the extensions that carried a `WasProcessed` member find nothing under that name: `LastGenerate.Generated` says how many outputs the call wrote and `LastGenerate.Entries` what happened to each input.
- **Git extension: the fourth parameter of `Clone` is the options object.** `Clone(uri, path, branch, showdettach)` took a bool; it takes a `CloneOptions` now, so a call passing the bool positionally no longer compiles. Use `Git.Clone(uri, path, branch, new CloneOptions { DetachedHeadAdvice = true })`; calls with three arguments compile unchanged.

### Features

- Modules: a loaded file that declares `#pragma kombine module` is compiled once per run as its own assembly, cached by its content and shared by every script that loads it, one copy of its types and statics for the run; the shipped extensions are modules. Two different copies of one module in a run are warned about, `-kmodules:strict` makes it a failure. See doc/api.md, Loaded files and modules
- The cache goes by content: a script or a module is compiled again when its content or the content of a file it loads changed, a touched or moved file compiles nothing, an edited file compiles only what loads it. See doc/execution.md, The cache
- `Msg.OnMessage`: a delegate that receives every message of the engine and of every script of the run, with its level, kind, module and indentation, before it is written to the console, so a script filters the log and forwards it to another facility or log system. See doc/api.md, Logging
- The clang, git, bin2cpp and bin2obj extensions emit their detailed lines whatever their output mode, at verbose level in `Progress` and `Silent`, so a `Msg.OnMessage` handler receives the whole detail while the console shows the progress line
- `Tool.OnStdout` and `Tool.OnStderr` deliver the output fragments while a command runs; `Tool.Timeout` kills a command that runs longer, synchronous or queued; `Tool.CancelCommands()` cancels a running batch. See doc/api.md, Tool
- Clang extension rewritten: output modes (`Silent`, `Progress`, `Detailed`) with the diagnostics printed after the build naming the offending files, results in `LastCompile`, `LastLibrarian`, `LastLinker`, `LastFormat` and `LastError`, run wide counters in `Clang.Status`, tool presence and version checks, timeout per invocation, up to date checks by content hash and recorded command line for the units, the archives and the links, the libraries of the link and system headers tracked, duplicate symbols of an archive reported per `ClangOptions.DuplicateSymbols`. See doc/extensions/clang.md
- Bin2cpp and bin2obj extensions: outputs generated again by the content hash of their inputs and what generates them (names, list, layout version, machine) instead of the dates, a failure leaves the previous output intact, `LastError`, `LastGenerate`, output modes and `AbortOnFailure`; bin2obj objects carry no timestamp. See doc/extensions/bin2cpp.md and bin2obj.md
- Bin2obj: ELF objects, so a Linux host links with any linker; `Format` selects COFF, ELF or Mach-O whatever the host and `Machine` defaults to the architecture of the host instead of x64. See doc/extensions/bin2obj.md
- `#pragma kombine requires <major.minor>`: a script or extension declares the minimum Kombine version, reported instead of compiler errors by an older engine. See doc/api.md, Script Basics
- Git extension rewritten: one verb per git command (clone, pull, fetch, checkout, submodule, push, ls-remote, status, info, diff, ls-files, check-ignore, rev-parse, merge-base, patch, add, commit, tag, archive, clean, sparse-checkout, worktree, lfs, bundle, hooks), options per verb with the previous defaults, results in `Git.Last<Verb>`, `Git.LastError`, output modes, abort on failure, authentication inheritance. See doc/extensions/git.md
- Progress reporting: `ITaskProgress` contract with bar, dots and plain renderers, selectable per facility (`Http.Progress`, `Progress.Default`). See doc/api.md, Progress
- `Folders.Copy` honors `CopyOptions.ShowProgress` through `Folders.Progress`
- `Compress.Zip` and `Compress.Tar` show a progress line through `Compress.Progress`; `Compress.ShowProgress` or the `showprogress` argument silence it. See doc/api.md, Compress
- `Files.SetExecutable` sets or clears the executable bits of a file (nothing to do on Windows) and `Http.DownloadFile` / `DownloadFiles` take an `executable` flag, so a script bootstraps a toolchain on Linux or macOS without an external chmod; the git extension uses it for its hook. See doc/api.md, Files
- Error reporting: every facility exposes `LastError` (`ErrorCode` and message) so scripts explain failures themselves. See doc/api.md, Error reporting
- `Engine.ForwardSearch`, `Engine.RebuildScripts` and `Engine.LastError`: the script side of `-kforward` and `-ksrb`, and the reason of a failed child script. See doc/api.md, Engine settings

### Bugfixes

- Tool: `ConcurrentCommands` let one command more than asked run at the same time (a limit of 1 ran two); the limit is exact now
- Tool: the captured output of a very short command could miss its last fragments; the exit is signaled once the output readers end
- Clang extension: a long archive is written in one `ar` command through a response file instead of several incremental ones, which could overlap and lose objects
- Clang extension: the library change detection never fired, a header whose path contains a space was skipped, a deleted header was ignored, system headers were not tracked, a missing source aborted whatever `abortwhenfailed` said, and an unknown extension left a hole the link tripped on later; every case is handled by the up to date checks and the failures of the verbs
- sdl2 extra: on Windows the generic thread folder contributes only the sources the Windows folder does not provide, as upstream does; the rest duplicated the symbols of the Windows folder inside the archive
- Git example: a step run against a failed clone could add and commit into the Kombine repository itself; the sandbox is now walled off with `GIT_CEILING_DIRECTORIES`, the group stops when the clone failed, and the test sandboxes are ignored by git
- `Compress.Tar.Decompress` creates the destination folder and returns false when entries are refused or not extracted
- `Compress.Tar.Decompress` restores the file permissions outside Windows and creates the symbolic links (as copies of their target on Windows without the privilege), hard links as copies; a link leaving the destination folder is refused. See doc/api.md, Compress
- Failed compressions leave no partial archive; xz compression returns false instead of aborting

### Misc

- A rebuilt script no longer rebuilds the child scripts it runs: a child is compiled again only when its own content or a file it loads changed, or with `-ksrb` / `Engine.RebuildScripts`; `Args.WasRebuilded` is true only for a script compiled in this run
- A state built with `-ksdbg` is not used by a run without it and the other way around: the script is compiled again with the information the run needs
- A remote file (`#load` of an URL) is fetched the first time it is loaded and again with `-ksrb`, once per run; the cached copy is used otherwise, so a normal run makes no request and an edit of the loading script no longer refetches it. A remote file with the module pragma is a module like a local one
- Clang extension: `Clang.Status` is one static set of counters for the run and the options set as default are copied as the same type, since the extension is a module; the registry container and the copy by property name go
- Clang extension: the default output mode is `Progress`, one line per verb; the per unit lines of the previous version are the `Detailed` mode and the listings print only with `Verbose`; `Verbose` no longer passes `-v` to the tools, `ClangVerbose` does
- Clang extension: `Librarian` deletes the archive and writes it again with every object of the call, so an object removed from the list leaves it; a script that built one archive from several calls passes the whole list in one call
- Bin2cpp and bin2obj: a failure aborts the script by default (`AbortOnFailure`); false is returned instead with `AbortOnFailure = false`; the per file lines are the `Detailed` output mode, `Progress` is the default
- Git extension: `Pull` only fast forwards by default, a diverged branch returns false with `Different` (`PullMode.Merge`, `Rebase` or `Reset` ask for the rest); `GIT_TERMINAL_PROMPT=0` is exported when the extension loads, so a missing credential fails at once with `AccessDenied` instead of prompting
- Tool: `ConcurrentCommands` is exact: 1 runs the queued commands one at a time, N runs N, 0 runs every one at once (0 used to mean one at a time)
- Every extension declares its minimum Kombine version with `#pragma kombine requires`: 1.6 for clang, git, bin2cpp and bin2obj, 1.5 for clang.doc, dotnet.doc, github and modder
- Clang extension: the up to date checks look at every file once per call and read only the files whose date or size moved; the records are compact text files and the compile database is indexed, so a check of hundreds of units with the system headers tracked takes a fraction of a second; the record of an archive or an executable lives in the folder of its first object, not next to the output. The records of the earlier 1.6 development builds are made again once
- Clang extension: a rebuilt script no longer forces a rebuild of every unit, the recorded command lines decide; the dependency files are generated with `-MD`
- Tool: a batch continues at once when a command completes instead of at the next 10 ms poll
- Bin2cpp and bin2obj: an input whose date and size match the record is not read again; bin2cpp writes large assets many times faster
- Git extension: `Patch` is implemented, the version is read once per run, the git example tests every verb by groups
- `Engine.LastError` of a child script aborted with `Msg.PrintAndAbort` carries the abort message; the line `Kombine()` prints for such a child says "(aborted)" instead of repeating the reason the child printed
- Zip extraction goes entry by entry like tar: refused (path traversal) and failed entries are reported, existing files with overwrite disabled are skipped and reported as `AlreadyExists` (tar too); archive entries always use `/`
- `Folders.SetCurrentFolder`, `Folders.CurrentFolderPop` and `KValue.Export` return bool
- Engine messages a script can handle through its return value or `LastError` are logged at verbose level only
- Child script failures (not found, unresolved references, compile errors, missing action) print nothing: `Kombine()` returns 1 and `Engine.LastError` carries the reason
- Forward search hits (`-kforward`) are logged at verbose level instead of printing a warning
- Documentation: extensions split into one page each (doc/extensions/), building guide with the root script actions, progress and error reporting guides, readme index with direct links, usage output and exit code contract, how Kombine runs a script (doc/execution.md) with the cache moved there from the building guide, the LLVM toolchain assumption of the clang extension (lld as linker on every platform)
- Examples: progress example, `LastError` checks in the folders, types and network examples, `#load` resolution example running both forward search modes, the examples runner runs every script whatever the previous ones returned and closes the run with one summary (the checks passed and failed per category, and the category, group and check of every failure); the per script summaries are silent under it and the root `test` action runs the whole suite through its `all` action. See doc/building.md, The examples runner

## [1.5.24359387]

- [Feature] Added -ksdbgw flag: waits for a debugger to attach before executing the action, enabling script debugging with the single-file executable
- [Feature] Added a debugging guide (doc/debug.md) covering Visual Studio and VSCode
- [Bugfix] Http downloads now report failures: DownloadFile/DownloadFiles return false on HTTP errors, store the status code in LastReturnCode and leave no partial files behind
- [Bugfix] Files.Copy now overwrites existing destination files so incremental copies work
- [Bugfix] Tar compression with includeFolder no longer stores absolute paths inside the archive
- [Bugfix] Tool: fixed a race with fast-exiting processes being reported as failed
- [Bugfix] Tool: CommandSync now honors the ExpectedExitCode property
- [Bugfix] Tool: queued commands that fail to launch now downgrade the global result to failed
- [Bugfix] KValue: path slash conversion to unix style was not being applied
- [Bugfix] Clang extension: verbose and shared switches are applied per invocation and no longer pollute the shared options (linking a binary after a shared library produced a shared binary)
- [Bugfix] Git extension: Clone and Pull now return false when git reports an error; Patch is marked as not implemented yet
- [Bugfix] Script aborts now always print the reason regardless of the log level (Share/Registry with ExitIfError, child script errors)
- [Bugfix] Folders.Delete now returns false when the folder itself could not be deleted
- [Bugfix] KList + and - operators return a new list and no longer modify the left operand
- [Bugfix] KValue.Equals no longer throws when compared against non KValue types; ToArgs now handles single token quoted arguments
- [Bugfix] Cast now copies the properties present in both source and target (it compared the target against itself) and skips incompatible properties instead of crashing
- [Bugfix] Remote scripts (#load by http) are cached by origin URL; the cache key no longer depends on the working directory
- [Bugfix] Tool output is captured as UTF8 so non ascii output is not mangled
- [Bugfix] Tool: queued command results are bound to the exact command, no longer matched by id (null or duplicated ids cross assigned results)
- [Bugfix] Http.GetDocument now stores the real HTTP status code in LastReturnCode on failures
- [Bugfix] Clang extension: with abortwhenfailed false a failed compile no longer cancels the remaining files, so all errors are reported at once
- [Bugfix] Git extension: Add now launches git directly instead of through cmd, so it works on any OS, captures the git output and reports errors (shell launches cannot redirect output and the exit code was being discarded)
- [Bugfix] Exec/CommandSync with argument arrays quote arguments containing spaces automatically
- [Bugfix] Files.GetModifiedTime returns 0 (with a diagnostic warning) for missing files instead of a bogus timestamp
- [Misc] Documentation overhaul: rewritten API reference (doc/api.md), new extensions documentation (doc/extensions.md), reformatted readme, feature list and third-party licenses
- [Misc] Publish no longer regenerates doc/api.md from the XML documentation (it is hand-curated now)
- [Misc] Removed outdated example leftovers (clang, msys2, sdl2) and fixed intellisense references in the relocated examples
- [Feature] `#load` and child script resolution is now deterministic: including file directory, script directory, current directory, backward trace and tool directory, in that order. The recursive forward search (walk of every subfolder, first match wins) no longer runs by default. With repos that embed other repos sharing the same relative layout it could silently bind a foreign copy of a helper, and the state cache then persisted the wrong bind
- [Feature] New `-kforward` switch enables the forward search of the subfolders when resolving `#load` and child scripts, disabled by default since it can bind a foreign copy of a helper when repositories are nested. Without it, a reference that only the forward search could satisfy fails naming the file it would have picked and how to fix it
- [Feature] Every `#load` reports its resolved absolute path at verbose level, so a wrong binding is visible instead of silent
- [Feature] `mkb -h` and `mkb --help` now act as aliases for the `khelp` action
- [Feature] Help output shows the engine banner and version; local and debug builds report the version as "development"
- [Feature] Process exit codes follow a documented contract: 0 on success, 1 for any failure (script errors, unhandled script exceptions, unknown actions, missing scripts, unimplemented `kconfig`), 130 when canceled with Ctrl+C
- [Bugfix] Build scripts that only produce warnings (for example nullable annotations) no longer abort compilation; only real errors stop the build
- [Bugfix] Async command queue: an immediate process-spawn failure is now retried up to three times with a short backoff before giving up, and the final failed result is recorded so it counts against the batch instead of vanishing silently
- [Bugfix] A queued command that produced no result now fails the whole batch (error + exit code -1) instead of being logged only at verbose level and treated as success
- [Bugfix] Fixed Roslyn 5.0.0 crashes on .NET 10.0 (concurrent build, nullable options)
- [Bugfix] Fixed `Directory.Build.props` file-name casing so the build works on case-sensitive file systems (Linux)
- [Security] Updated SharpCompress 0.42.0 → 0.49.1, clearing a medium-severity zip-slip / directory-traversal advisory (GHSA-6c8g-7p36-r338) that affected archive extraction in versions up to 0.47.4
- [Security] Tar extraction now refuses any entry whose path escapes the destination folder, closing the manual long-name and directory branches that bypassed the library guard; covered by a new round-trip + zip-slip rejection example test
- [Updated] .NET target framework from 8.0 to 10.0
- [Misc] Launch-failure diagnostics now name the command, and the "could not launch" message prints at normal level
- [Misc] Warning-clean build: dropped the framework-provided System.Text.Json package reference and fixed an inexact stream read (CA2022) in the file-content comparison
- [Misc] Examples: added `00.base/mkb.exitcodes.csx` (exit-code contract) and `08.loadresolution` (two repos sharing the same helper layout, one embedded inside the other's dependency folder, asserting each script binds its own repo's helpers); the SDL2 example disables `-msse3` on ARM64 and filters sources per platform; the MSYS2 extras test is skipped on non-Windows hosts
- [Feature] bin2obj extension: added Mach-O 64-bit object output (x86_64 and arm64) so binary embedding works on macOS; COFF output on other hosts is unchanged
- [Misc] Examples: exit code, built in types, child scripts, #load resolution, files / folders / compression and network tests rewritten with per check reports and colored OK / FAILED tags, child tool output is no longer dumped on screen; the network test downloads the project release assets (verified by size) and checks the expected failures against missing urls, the previous 1GB test file sits behind a bot check and returns 403

## [1.4.24072788]
- [Feature] Added methods in Http API to support uploads and credentials
- [Feature] Improved build system to automatically publish a release
- [Feature] Added a github.csx extension to manage github interaction
- [Bugfix] Kombine state now also keeps track of loaded dependencies to trigger rebuild if required
- [Feature] Added a bin2cpp extension to convert binary files to C++ source code
- [Feature] Added a bin2obj extension to convert binary files to object files
- [Feature] Added a modder extension to apply mods to other projects
- [Feature] Improved examples
- [Feature] Added static function to generate build numbers
- [Bugfix] Fixed HTTP file upload was multipart and was causing issues.

## [1.3.24494684]
- [Fixed] Documentation
- [Fixed] Upgraded dependencies. Now uncompressing operations do not fail.
- [Feature] File copy now accepts a file mask

## [1.2.24435852]

- [Feature] Added version function
- [Feature] Added internal Yaml parser
- [Feature] Improved and clang extensions
- [Security] Updated dependencies
- [Feature] Added a clang.doc extension
- [Misc] Improved examples (like msys2 packages)

## [1.1.24259864]

- [Bugfix] Fixed a potential deadlock when a set of parallel async tasks wants to be cancelled (for example on clang build failed)
