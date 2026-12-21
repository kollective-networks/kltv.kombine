[Back to the extensions index](../extensions.md)

# nasm.csx

Assembles x86 and x86-64 sources with [NASM](https://www.nasm.us/), the Netwide Assembler, one
object per source, in the style of the [clang extension](clang.md): the same output modes, up to
date checks by content, diagnostics report, results and abort. It depends on no other extension:
the objects go to any librarian or linker, the clang extension's or another's, and a script loads
both when it builds C or C++ with assembly. Requires Kombine 1.6 (the file declares it with
`#pragma kombine requires 1.6`) and NASM 2.16.03 or newer. Demonstrated and tested by
[examples/06.extensions/07.nasm](../../examples/06.extensions/07.nasm/).

```csharp
#load "extensions/nasm.csx"
```

## How it works

- **One verb to build.** `Assemble(src, obj)` assembles every source that is out of date into its
  object, the units in parallel up to `ConcurrentBuild`. It creates the folders of the objects (nasm
  does not) and returns the `ToolResult` of the batch: `Success`, `Warnings` when a unit warned,
  `NoChanges` when nothing was to do, `Failed` with the reason in `LastError` (`NotFound` for a
  missing source or tool, `NotSupported` for an extension outside `AsmExtension` or a nasm older
  than 2.16.03, `InvalidArgument` for mismatched lists, duplicates or an empty include folder or
  define, `Failed` for an assembly error, a timeout or a failure of the tool). What was done is in
  `LastAssemble`, unit by unit.
- **The format of the host by default.** `win64` on Windows, `elf64` on Linux, `macho64` on macOS
  (`win32` and `elf32` on a 32-bit x86 host). `Format` takes any other nasm format, whatever the
  host: `elf64` objects assemble on Windows as well. `ObjectExtension` is the extension of the
  format, the one nasm itself would choose (`.obj` for `win32`, `win64`, `obj`; `.o` for `elf*`,
  `macho*`, `coff`; none for `bin`).
- **Up to date by content.** A unit is assembled again when its object, its dependency file
  (`<object>.d`, written by nasm with `-MD`) or its record (`<object>.kdep`) is missing, when its
  command line, the `NASMENV` variable or the nasm the name resolves to changed, or when the source
  or a file it includes changed in content. A file touched without an edit assembles nothing. A
  unit that failed has no record, so the next call tries it again.
- **Reproducible objects.** `Reproducible`, true by default, passes `--reproducible`: no version
  and no timestamp in the objects, so the same source gives the same bytes and the archive or the
  link behind them is not made again for nothing.
- **Diagnostics.** The warnings and errors of every unit are counted and, after the batch, printed
  grouped per unit, as the clang extension does (`file:line: warning: ...`, the `-Xvc` form
  `file(line) : error: ...` too). nasm reports every error of a pass, and stops after the pass that
  had one.
- **One minimum version.** The dependency files of nasm before 2.16.03 are not reliable (path names
  fixed in 2.16, generation fixed in 2.16.02), so the extension refuses an older one before the
  first unit, once per run for each tool, with `NotSupported`.

```csharp
#load "extensions/nasm.csx"
#load "extensions/clang.csx"

int build(string[] args) {
	Nasm nasm = new Nasm();
	Clang clang = new Clang();
	nasm.Options.IncludeDirs = new KList { "inc" };
	if (Host.IsMacOS())
		nasm.Options.SymbolPrefix = "_";               // C symbols on macOS take a leading underscore
	KList asm = Glob("asm/*.asm");
	KList asmObjs = asm.WithExtension(nasm.Options.ObjectExtension).WithReplace("asm/", "out/tmp/asm/");
	nasm.Assemble(asm, asmObjs);
	KList cObjs = new KList { "out/tmp/c/main" + clang.Options.ObjectExtension };
	clang.Compile(new KList { "c/main.c" }, cObjs);
	KList all = new KList();
	all.Add(cObjs);
	all.Add(asmObjs);
	clang.Linker(all, "out/bin/app" + clang.Options.BinaryExtension);
	return 0;
}
```

The calling convention is the source's business: the Microsoft x64 one passes the first integer
arguments in `rcx` and `rdx`, the System V one (Linux, macOS) in `rdi` and `rsi`. A source can
choose by the output format, as the example does:

```nasm
%ifidn __?OUTPUT_FORMAT?__, win64
	%define ARG0 rcx
%else
	%define ARG0 rdi
%endif
```

## Settings

Members of `NasmOptions`, the `Options` of an instance:

| Member | Default | Meaning |
| --- | --- | --- |
| `string NASM` | `"nasm"` | The assembler, a name on the `PATH` or a path. |
| `string AsmExtension` | `".asm;.nasm"` | The extensions of the sources, several separated by `;`. The case is ignored on Windows and macOS. |
| `string Format` | empty, the host's | The output format (`-f`): `win64`, `win32`, `elf64`, `elf32`, `elfx32`, `macho64`, `coff`, `obj`, `bin`... `EffectiveFormat` (read only) is the one used. |
| `string ObjectExtension` | by the format | Read only: the extension of the objects of the format. |
| `KList IncludeDirs` | empty | Include folders, each passed as `-I`. |
| `KList Defines` | empty | Defines, each passed as `-D` (`NAME` or `NAME=value`). |
| `KList PreIncludes` | empty | Files included before every source, each passed as `-P`. |
| `KList Switches` | empty | Other switches of every unit: `-w+class`, `-Werror`, `-O0`, `--bits 32`... |
| `bool Debug` | false | Debug information (`-g`), in `DebugFormat`. |
| `string DebugFormat` | empty, by the format | The debug format (`-F`): `cv8` for `win32` and `win64`, `dwarf` for the `elf` and `macho` formats. |
| `string SymbolPrefix` | empty | Prepended to every global and external symbol (`--gprefix`): `_` for the C symbols of `macho64` and `win32`. |
| `bool Reproducible` | true | `--reproducible`: no version and no timestamp in the objects. |
| `int ConcurrentBuild` | the processors | Units assembled in parallel. |
| `NasmOutput Output` | `Progress` | What reaches the console: `Silent` (nothing), `Progress` (one progress line per call, then the diagnostics), `Detailed` (one line per unit, the diagnostics, the result line). |
| `ITaskProgress? Progress` | null, the engine default | The reporter of the progress line (see [Progress](../api.md#progress)). |
| `string TaskLabel` | empty | The start message of the progress line; empty uses "Assembling N files". |
| `bool Verbose` | false | Prints the include folders, defines, pre includes and switches in the `Progress` and `Detailed` modes. |
| `bool ShowWarnings` | true | False reduces the warnings of a unit to their count in the report (the lines go out at verbose level). |
| `Func<string, string, bool>? DiagnosticFilter` | null | Given the source of a unit and one diagnostic line, returns whether it is printed; the counts are not affected. |
| `bool AbortOnFailure` | true | The default of `abortwhenfailed`: a failure prints its reason and aborts the script. |
| `int Timeout` | 0, none | Milliseconds one unit may run before it is killed and counted as failed. |

`SetAsDefault()` stores the options as the defaults every new `Nasm` copies, in this script and in
its child scripts, as a stack: what a child sets reaches its own children and never its parent,
as with `ClangOptions` (see [clang.md](clang.md)). `Clone()`, `CopyFrom()`, `CopyInto()` and
`SharedDefaults()` work as theirs.

Members of `Nasm`:

| Member | Meaning |
| --- | --- |
| `NasmOptions Options` | The options of the instance, read by every verb. |
| `ProcessFileDelegate? ProcessFile` | Called with every unit about to be assembled; returns extra arguments for it. |
| `ApiError LastError` | The reason of the last failure. Reset by every verb. |
| `string LastOutput` | The text nasm printed in the last verb. |
| `AssembleResult? LastAssemble` | What the last `Assemble` did: `Units` (each `AsmUnit` with `Source`, `Object`, `Status`, `Diagnostics`, `Warnings`, `Errors`, `ExitCode`, `Command`), `Queued`, `Assembled`, `UpToDate`, `Warnings`, `Errors`, `Failed`, `Cancelled`. |
| `static NasmStatus Status` | The counters of the run, child scripts included: `Queued`, `Completed`, `Warnings`, `Errors`; `Reset()`, `Print()`. |
| `const string MinimumVersion` | `"2.16.03"`. |

`AsmUnitStatus`: `UpToDate`, `Assembled`, `Warnings`, `Failed`, `Skipped` (not run: the batch was
cancelled by an earlier failure with the abort in effect).

## Verbs

| Method | Description |
| --- | --- |
| `ToolResult Assemble(KList src, KList obj, bool? abortwhenfailed = null, bool rebuild = false)` | Assembles the sources that are out of date into their objects, in the same order and number. `rebuild` assembles every unit. With the abort off, a failed unit does not stop the others. |
| `bool Clean(KList obj)` | Deletes the objects with their dependency files and records, and only them: the folders stay, since the objects of other compilers may share them. |
| `NasmVersion Version()` | The version of the nasm of the options (`nasm -v`): `Major`, `Minor`, `Patch`, `Text`, `Available`, `AtLeast()`. NASM 3.02 reads as `Major` 3, `Minor` 2, `Patch` 0, shown `3.02.00`. |
| `bool VersionCheck(int major, int minor, int patch)` | True when the nasm of the options is at least that version; `NotSupported` (or `NotFound`) in `LastError` otherwise. |
| `static NasmVersion ToolVersion(string tool)` | The version of any nasm, by name or path. |

[Back to the extensions index](../extensions.md)
