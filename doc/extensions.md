[Back to the readme](../readme.md)

# Kombine Extensions

Extensions are regular Kombine scripts located in the [extensions/](../extensions/) folder.
They encapsulate reusable functionality (a tool wrapper, a code generator, an API client)
so it can be shared between projects. Every extension has its own page, listed below.

## Loading an extension

Include an extension in your script with the `#load` directive, before any regular
statement:

```csharp
#load "extensions/clang.csx"
```

A relative path is resolved like any `#load`, in this order: the folder of the script
that contains the directive, the script folder, the current working directory, the parent
folders up to the root, and the tool folder. So `extensions/clang.csx` works from anywhere
below the repository root. The forward search of the subfolders is disabled by default,
since it could bind a foreign copy of a helper when repositories are nested; the
`-kforward` switch (or `Engine.ForwardSearch` from a script) enables it.

The provided extensions ship with the tool, in `extensions/` beside `mkb`, so a project that keeps no
copy of its own loads them by that same line. Every script of a run then loads one file: a project
built inside another one (a library its application builds as a part of itself) shares the
extension's types and statics with it, and no notice of two copies of one module is printed. A
project that keeps a copy of its own binds that copy first, since the parent folders are searched
before the tool folder, and two projects that keep one each load two modules, even when the two
files are the same.

An URL can be used as well; the file is fetched and cached:

```csharp
#load "https://raw.githubusercontent.com/kollective-networks/kltv.kombine/main/extensions/clang.csx"
```

The provided extensions are modules (they declare `#pragma kombine module`): an extension is
compiled once per run, as its own assembly, cached by its content and shared by every script
that loads it, instead of being compiled again inside each one. The script sees no difference,
the extension keeps one copy of its types and statics for the whole run, and editing an
extension compiles it once plus the scripts that load it. An extension loaded from an URL is a
module as well: it is fetched the first time and again with `-ksrb`, and its cached copy is
used otherwise. See [Loaded files and modules](api.md#loaded-files-and-modules) for what the
pragma changes in the meaning of the file.

## Provided extensions

| Extension | Documentation | Description |
| --- | --- | --- |
| [clang.csx](../extensions/clang.csx) | [clang.md](extensions/clang.md) | Clang toolchain: compile, static libraries, executables and shared libraries, clang-format, compile_commands.json; output modes, results per verb, up to date checks by content. Requires Kombine 1.6. |
| [clang.doc.csx](../extensions/clang.doc.csx) | [clang.doc.md](extensions/clang.doc.md) | Generates Markdown documentation from clang-doc YAML output. |
| [git.csx](../extensions/git.csx) | [git.md](extensions/git.md) | Git for build scripts: one verb per git command (clone, pull, fetch, checkout, submodules, push, status, info, diff, patch, tags, archives, worktrees, bundles, hooks...), results in `Git.Last<Verb>`, output modes, authentication inheritance. Requires Kombine 1.6. |
| [github.csx](../extensions/github.csx) | [github.md](extensions/github.md) | GitHub releases: create, upload assets, publish. Sign-in without a token (environment, the repository's pinned account through git credential, gh), and typed verbs for accounts, refs and tags, history, files, CI runs, pull requests and asset downloads. |
| [bin2cpp.csx](../extensions/bin2cpp.csx) | [bin2cpp.md](extensions/bin2cpp.md) | Embeds binary files into C++ sources as byte arrays; up to date by content, results and output modes. Requires Kombine 1.6. |
| [bin2obj.csx](../extensions/bin2obj.csx) | [bin2obj.md](extensions/bin2obj.md) | Embeds binary files into object files as data sections (COFF, ELF or Mach-O, the format and the machine of the host by default); up to date by content, reproducible objects, results and output modes. Requires Kombine 1.6. |
| [nasm.csx](../extensions/nasm.csx) | [nasm.md](extensions/nasm.md) | NASM, the Netwide Assembler: x86 and x86-64 sources assembled into objects for any linker, in the style of the clang extension (output modes, results per unit, up to date checks by content through the dependency files of nasm, reproducible objects); the format of the host by default. Requires Kombine 1.6 and NASM 2.16.03. |
| [modder.csx](../extensions/modder.csx) | [modder.md](extensions/modder.md) | Applies (and verifies) modifications over downloaded third-party sources. Removes them again, with a journal to finish an interrupted run, the dates kept, and no write through a link. |
| [dotnet.doc.csx](../extensions/dotnet.doc.csx) | [dotnet.doc.md](extensions/dotnet.doc.md) | Converts a C# XML documentation file into Markdown. |
| [env.win.msvc.csx](../extensions/env.win.msvc.csx) | [env.win.msvc.md](extensions/env.win.msvc.md) | The environment of MSVC on Windows: finds the Visual Studio installations, toolsets and Windows SDKs through several sources, selects what the script requires and sets the variables Visual Studio provides, without vcvarsall; the first of the `env.<platform>.<toolchain>` extensions. Requires Kombine 1.7. |

Each page lists the members of the extension, shows a usage example and links to the
example that demonstrates it.

## Writing an extension

An extension is a plain `.csx` file with a class, or static helpers, that scripts load
with `#load`. Some conventions of the provided ones, worth keeping:

- Declare the minimum Kombine version and the module pragma in the first lines
  (`#pragma kombine requires 1.6`, `#pragma kombine module`), so the file is compiled once
  per run and its top level statements (a version check, an environment export) run once.
  Leave the module pragma out of a helper that keeps per script state at its top level.
- Return values the script can act on (`bool`, `ToolResult`, a result class) instead of
  aborting; abort only when asked through an `abortwhenfailed` style parameter.
- Print with `Msg`, so the output honors the indentation and the log level, and report
  long operations through the [progress reporters](api.md#progress) with a `Progress`
  member the script can assign.
- Guard OS specific parts with `Host.IsWindows()`, `Host.IsLinux()` and `Host.IsMacOS()`,
  and run tools with `Exec` or `Tool` rather than through a shell.
- Share defaults with child scripts through `Share.Set` / `Share.Get`, the way
  `ClangOptions.SetAsDefault()` does.

## Contributing

These extensions are not exhaustive: they cover what the examples and this repository
need. If you create an extension that could be useful for others, please share it;
everything is welcome.

[Back to the readme](../readme.md)
