/*---------------------------------------------------------------------------------------------------------

	Kombine NASM Extension Example

	(C)Kollective Networks 2026

	Test of the nasm extension (extensions/nasm.csx), by groups, on the sources of the asm and inc
	folders copied into a sandbox whose folders have spaces in their names (.tmp.nasm), removed at the
	end:

		[1/6] Version                  Version, VersionCheck, ToolVersion, a missing tool
		[2/6] Assemble                 the objects, their dependency files and records, every change that
		                               must assemble something assembles exactly that and nothing else,
		                               reproducible objects, a format other than the host's
		[3/6] Diagnostics              a unit with a warning, a unit with two errors among good ones, the
		                               abort through a child script
		[4/6] Failures                 mismatched lists, duplicates, a missing source, an unknown extension,
		                               an empty define, a missing tool
		[5/6] Defaults                 SetAsDefault, Clone and the object extension of every format
		[6/6] With clang               a C program built with the clang extension and linked with the
		                               objects nasm assembled, run; Clean

	Every group needs nasm 2.16.03 or newer on the PATH, and is skipped without it; the last group
	needs clang too.

		mkb test     runs every group
		mkb build    assembles the asm folder, compiles c/main.c with clang and links both into out/bin
		mkb clean    removes what build produced

---------------------------------------------------------------------------------------------------------*/
#load "extensions/nasm.csx"
#load "extensions/clang.csx"

// Remember, this is just used for intellisense, nothing else
#r "../../../out/bin/win-x64/debug/mkb.dll"
// The results of the checks, for the examples runner
#load "mkb.results.csx"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

int passed = 0;
int failed = 0;
int skipped = 0;
string Sandbox = ".tmp.nasm";
string Src = ".tmp.nasm/src dir";
string Inc = ".tmp.nasm/inc dir";
string Obj = ".tmp.nasm/obj dir";

/// <summary>
/// Runs every group.
/// </summary>
int test(string[] args){
	Msg.Print("----------------------------------------------------------");
	Msg.BeginIndent();
	Msg.Print("-Testing the nasm extension");
	Msg.BeginIndent();
	Nasm probe = new Nasm();
	NasmVersion version = Nasm.ToolVersion(probe.Options.NASM);
	if (!version.Available || !version.AtLeast(2, 16, 3)) {
		Skip("every group", version.Available ? "nasm " + version + " is older than " + Nasm.MinimumVersion : "nasm is not on the PATH");
	} else {
		Fixtures();
		TestVersion();
		TestAssemble();
		TestDiagnostics();
		TestFailures();
		TestDefaults();
		TestWithClang();
	}
	int total = passed + failed;
	TestSummary(passed, failed, skipped);
	Msg.EndIndent();
	Msg.EndIndent();
	Folders.Delete(Sandbox, true);
	Msg.Print("----------------------------------------------------------");
	Msg.Print("");
	if (failed != 0){
		Msg.PrintError($"nasm extension tests failed: {failed} of {total}");
		return 1;
	}
	return 0;
}

/// <summary>
/// Assembles the asm folder, compiles c/main.c with clang and links both, the way a build script
/// combines the two extensions. On macOS the C symbols take a leading underscore: SymbolPrefix adds it.
/// </summary>
int build(string[] args) {
	Nasm nasm = new Nasm();
	Clang clang = new Clang();
	nasm.Options.IncludeDirs = new KList { "inc" };
	if (Host.IsMacOS())
		nasm.Options.SymbolPrefix = "_";
	KList asmFiles = new KList { "asm/add.asm", "asm/mul.asm" };
	KList asmObjs = asmFiles.WithExtension(nasm.Options.ObjectExtension).WithReplace("asm/", "out/tmp/asm/");
	nasm.Assemble(asmFiles, asmObjs);
	KList cObjs = new KList { "out/tmp/c/main" + clang.Options.ObjectExtension };
	clang.Compile(new KList { "c/main.c" }, cObjs);
	KList all = new KList();
	all.Add(cObjs);
	all.Add(asmObjs);
	clang.Linker(all, "out/bin/nasmdemo" + clang.Options.BinaryExtension);
	return 0;
}

/// <summary>
/// Removes what build produced.
/// </summary>
int clean(string[] args) {
	Folders.Delete("out", true);
	Folders.Delete(Sandbox, true);
	return 0;
}

// ------------------------------------------------------------------------------------------------
// The fixtures: the asm and inc folders, copied so the test can change them
// ------------------------------------------------------------------------------------------------

void Fixtures(){
	Folders.Delete(Sandbox, true);
	Folders.Copy("asm", Src, Folders.CopyOptions.IncludeSubFolders);
	Folders.Copy("inc", Inc, Folders.CopyOptions.IncludeSubFolders);
}

KList Srcs(params string[] names){
	KList list = new KList();
	foreach (string n in names)
		list.Add(Src + "/" + n + ".asm");
	return list;
}

KList Objs(Nasm n, params string[] names){
	KList list = new KList();
	foreach (string name in names)
		list.Add(Obj + "/" + name + n.Options.ObjectExtension);
	return list;
}

Nasm Silent(){
	Nasm n = new Nasm();
	n.Options.Output = NasmOutput.Silent;
	n.Options.AbortOnFailure = false;
	n.Options.IncludeDirs = new KList { Inc };
	return n;
}

// ------------------------------------------------------------------------------------------------
// [1/6] Version
// ------------------------------------------------------------------------------------------------

void TestVersion(){
	Banner("[1/6] Version");
	Nasm n = Silent();
	NasmVersion v = n.Version();
	Check("Version", Show(v.Available) + ", " + (v.Text.StartsWith("NASM version") ? "NASM line" : v.Text), "true, NASM line");
	Check("VersionCheck minimum", Show(n.VersionCheck(2, 16, 3)), "true");
	Check("VersionCheck too new", Show(n.VersionCheck(99, 0, 0)) + ", " + n.LastError.Code, "false, NotSupported");
	Check("ToolVersion missing tool", Show(Nasm.ToolVersion("no-such-tool-here").Available), "false");
	var savedEnvironment = Env.Snapshot();
	try {
		Env.SetPaths(new KList());
		Check("hidden by script PATH", Show(Nasm.ToolVersion(n.Options.NASM).Available), "false");
	} finally {
		Env.Restore(savedEnvironment);
	}
	Check("found again on restored PATH", Show(Nasm.ToolVersion(n.Options.NASM).Available), "true");
	n.Options.NASM = "no-such-tool-here";
	Check("Version missing tool", Show(n.Version().Available) + ", " + n.LastError.Code, "false, NotFound");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [2/6] Assemble
// ------------------------------------------------------------------------------------------------

void TestAssemble(){
	Banner("[2/6] Assemble");
	Nasm n = Silent();
	KList src = Srcs("add", "mul");
	KList obj = Objs(n, "add", "mul");
	ToolResult r = n.Assemble(src, obj);
	Check("Assemble", r.Status + ", " + Counts(n), "Success, 2 assembled, 0 up to date, 0 failed");
	Check("objects", Show(Files.Exists(obj[0]) && Files.Exists(obj[1])), "true");
	Check("dependency files and records", Show(Files.Exists(obj[0] + ".d") && Files.Exists(obj[0] + ".kdep")), "true");
	string deps = Files.ReadTextFile(obj[0] + ".d");
	Check("dependencies of add", Show(deps.Contains("regs.inc") && deps.Contains("bias.inc")), "true");
	r = n.Assemble(src, obj);
	Check("second run", r.Status + ", " + Counts(n), "NoChanges, 0 assembled, 2 up to date, 0 failed");
	// Every change that must assemble something assembles exactly that
	Case(n, "include of one unit changed", () => Files.WriteTextFile(Inc + "/bias.inc", "%define ADD_BIAS 1\n"), "add");
	Case(n, "include of both, date only", () => File.SetLastWriteTimeUtc(Inc + "/regs.inc", DateTime.UtcNow.AddMinutes(1)), "");
	Case(n, "include of both changed", () => Files.WriteTextFile(Inc + "/regs.inc", Files.ReadTextFile(Inc + "/regs.inc") + "\n; changed\n"), "add,mul");
	Case(n, "source changed", () => Files.WriteTextFile(Src + "/mul.asm", Files.ReadTextFile(Src + "/mul.asm") + "\n; changed\n"), "mul");
	Case(n, "source, date only", () => File.SetLastWriteTimeUtc(Src + "/add.asm", DateTime.UtcNow.AddMinutes(1)), "");
	Case(n, "object deleted", () => Files.Delete(obj[0]), "add");
	Case(n, "dependency file deleted", () => Files.Delete(obj[1] + ".d"), "mul");
	Case(n, "record deleted", () => Files.Delete(obj[1] + ".kdep"), "mul");
	Case(n, "define added", () => n.Options.Defines.Add("EXAMPLE_DEFINE=1"), "add,mul");
	Case(n, "debug information", () => n.Options.Debug = true, "add,mul");
	Case(n, "nothing changed", () => { }, "");
	Case(n, "NASMENV changed", () => ((KValue)"-w-user").Export("NASMENV"), "add,mul");
	Case(n, "NASMENV back", () => ((KValue)"").Export("NASMENV"), "add,mul");
	n.Assemble(src, obj, null, true);
	Check("rebuild", Counts(n), "2 assembled, 0 up to date, 0 failed");
	// The same source gives the same bytes
	byte[] first = File.ReadAllBytes(obj[0]);
	Files.Delete(obj[0]);
	n.Assemble(src, obj);
	Check("reproducible object", Show(first.SequenceEqual(File.ReadAllBytes(obj[0]))), "true");
	// A format other than the host's, into a folder that does not exist yet
	Nasm elf = Silent();
	elf.Options.Format = "elf64";
	KList elfObj = new KList { Obj + "/elf/add" + elf.Options.ObjectExtension };
	r = elf.Assemble(Srcs("add"), elfObj);
	byte[] head = File.ReadAllBytes(elfObj[0]).Take(4).ToArray();
	Check("elf64 on any host", r.Status + ", " + elf.Options.ObjectExtension + ", " + (head.SequenceEqual(new byte[] { 0x7F, (byte)'E', (byte)'L', (byte)'F' }) ? "ELF" : "not ELF"), "Success, .o, ELF");
	Check("command of the unit", Show(elf.LastAssemble!.Units[0].Command.Contains("-f elf64") && elf.LastAssemble.Units[0].Command.Contains("--reproducible")), "true");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [3/6] Diagnostics
// ------------------------------------------------------------------------------------------------

void TestDiagnostics(){
	Banner("[3/6] Diagnostics");
	Nasm n = Silent();
	ToolResult r = n.Assemble(Srcs("warn"), Objs(n, "warn"));
	AsmUnit unit = n.LastAssemble!.Units[0];
	Check("a warning", r.Status + ", " + unit.Status + ", " + n.LastAssemble.Warnings + " warning", "Warnings, Warnings, 1 warning");
	Check("warning line", Show(unit.Diagnostics.Any(l => l.Contains("warn.asm") && l.Contains("warning: ") && l.Contains("on purpose"))), "true");
	r = n.Assemble(Srcs("add", "bad", "mul"), Objs(n, "add", "bad", "mul"), false, true);
	AssembleResult res = n.LastAssemble!;
	Check("two errors among good units", r.Status + ", " + res.Assembled + " assembled, " + res.Failed.Count + " failed, " + res.Errors + " errors", "Failed, 2 assembled, 1 failed, 2 errors");
	Check("failed unit", res.Failed[0].Status + ", " + Path.GetFileName(res.Failed[0].Source) + ", exit " + res.Failed[0].ExitCode, "Failed, bad.asm, exit 1");
	Check("reason", n.LastError.Code + ", " + (n.LastError.Message.Contains("bad.asm") && n.LastError.Message.Contains("error") ? "first error named" : n.LastError.Message), "Failed, first error named");
	Check("no record for the failed unit", Show(Files.Exists(Objs(n, "bad")[0] + ".kdep")), "false");
	r = n.Assemble(Srcs("add", "bad", "mul"), Objs(n, "add", "bad", "mul"), false);
	Check("failed unit tried again", r.Status + ", " + n.LastAssemble!.Queued + " queued", "Failed, 1 queued");
	Check("counters of the run", Show(Nasm.Status.Errors >= 4 && Nasm.Status.Warnings >= 1), "true");
	// What the Detailed mode renders, shown on screen once: a line per unit, the diagnostics, the result
	Msg.Print("--- Detailed mode: a unit with a warning, a unit with two errors ---");
	n.Options.Output = NasmOutput.Detailed;
	r = n.Assemble(Srcs("warn", "bad"), Objs(n, "warn", "bad"), false, true);
	Check("Detailed mode", r.Status + ", " + n.LastAssemble!.Warnings + " warning, " + n.LastAssemble.Errors + " errors", "Failed, 1 warning, 2 errors");
	// The abort, through a child script that returns 1 with the reason
	int code = Kombine(CurrentScriptFolder + "/child/child.csx", "abort", null, false);
	Check("abort through a child", code + ", " + (Engine.LastError.Message.Contains("bad.asm") ? "reason kept" : Engine.LastError.Message), "1, reason kept");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [4/6] Failures
// ------------------------------------------------------------------------------------------------

void TestFailures(){
	Banner("[4/6] Failures");
	Nasm n = Silent();
	Check("lists of different length", Failure(n, n.Assemble(Srcs("add", "mul"), Objs(n, "add"))), "Failed, InvalidArgument");
	Check("duplicate source", Failure(n, n.Assemble(Srcs("add", "add"), Objs(n, "add", "mul"))), "Failed, InvalidArgument");
	// The same object under two spellings: the second unit would overwrite the first
	Check("same object, two spellings", Failure(n, n.Assemble(Srcs("add", "mul"), new KList { Obj + "/add" + n.Options.ObjectExtension, Obj + "/./add" + n.Options.ObjectExtension })), "Failed, InvalidArgument");
	Check("missing source", Failure(n, n.Assemble(Srcs("nope"), Objs(n, "nope"))), "Failed, NotFound");
	Check("unknown extension", Failure(n, n.Assemble(new KList { Src + "/add.s" }, Objs(n, "add"))), "Failed, NotSupported");
	n.Options.Defines.Add("");
	Check("empty define", Failure(n, n.Assemble(Srcs("add"), Objs(n, "add"))), "Failed, InvalidArgument");
	n = Silent();
	n.Options.NASM = "no-such-tool-here";
	Check("missing tool", Failure(n, n.Assemble(Srcs("add"), Objs(n, "add"))) + ", " + (n.LastError.Message.Contains("NasmOptions.NASM") ? "option named" : n.LastError.Message), "Failed, NotFound, option named");
	n = Silent();
	n.Options.AsmExtension = ".s";
	Files.Copy(Src + "/add.asm", Src + "/copy.s");
	Check("other extension taken", n.Assemble(new KList { Src + "/copy.s" }, Objs(n, "copy")).Status.ToString(), "Success");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [5/6] Defaults
// ------------------------------------------------------------------------------------------------

void TestDefaults(){
	Banner("[5/6] Defaults");
	Nasm.NasmOptions defaults = new Nasm.NasmOptions();
	defaults.Format = "elf64";
	defaults.Defines.Add("FROM_DEFAULTS");
	defaults.SetAsDefault();
	Nasm n = new Nasm();
	Check("new instance takes the defaults", n.Options.Format + ", " + string.Join(",", n.Options.Defines.Select(v => (string)v)), "elf64, FROM_DEFAULTS");
	n.Options.Defines.Add("OWN");
	Check("lists are copies", string.Join(",", defaults.Defines.Select(v => (string)v)), "FROM_DEFAULTS");
	Nasm.NasmOptions clone = (Nasm.NasmOptions)n.Options.Clone();
	clone.Defines.Add("CLONE_ONLY");
	Check("Clone", n.Options.Defines.Count() + " defines kept", "2 defines kept");
	new Nasm.NasmOptions().SetAsDefault();
	Check("defaults back", new Nasm().Options.Format, "");
	// The object extension of every format, whatever the host
	Nasm.NasmOptions o = new Nasm.NasmOptions();
	string Ext(string format){ o.Format = format; return format + " " + (o.ObjectExtension.Length > 0 ? o.ObjectExtension : "none"); }
	Check("object extensions", string.Join(", ", new[] { "win64", "win32", "obj", "elf64", "elf32", "macho64", "coff", "bin", "ith", "srec" }.Select(Ext)), "win64 .obj, win32 .obj, obj .obj, elf64 .o, elf32 .o, macho64 .o, coff .o, bin none, ith .ith, srec .srec");
	o.Format = "";
	string host = Host.IsWindows() ? "win64" : Host.IsMacOS() ? "macho64" : "elf64";
	Check("format of the host", o.EffectiveFormat, host);
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// [6/6] With clang
// ------------------------------------------------------------------------------------------------

void TestWithClang(){
	Banner("[6/6] With clang");
	Clang clang = new Clang();
	if (!Clang.ToolVersion(clang.Options.CC).Available) {
		Skip("with clang", "clang is not on the PATH");
		EndBanner();
		return;
	}
	clang.Options.Output = ClangOutput.Silent;
	clang.Options.AbortOnFailure = false;
	Nasm n = new Nasm();
	n.Options.Output = NasmOutput.Silent;
	n.Options.AbortOnFailure = false;
	n.Options.IncludeDirs = new KList { "inc" };
	if (Host.IsMacOS())
		n.Options.SymbolPrefix = "_";
	string link = Sandbox + "/link";
	KList asmObjs = new KList { link + "/add" + n.Options.ObjectExtension, link + "/mul" + n.Options.ObjectExtension };
	ToolResult r = n.Assemble(new KList { "asm/add.asm", "asm/mul.asm" }, asmObjs);
	KList cObjs = new KList { link + "/main" + clang.Options.ObjectExtension };
	ToolResult c = clang.Compile(new KList { "c/main.c" }, cObjs);
	KList all = new KList();
	all.Add(cObjs);
	all.Add(asmObjs);
	string exe = link + "/nasmdemo" + clang.Options.BinaryExtension;
	ToolResult l = clang.Linker(all, exe);
	Check("assemble, compile, link", r.Status + ", " + c.Status + ", " + l.Status, "Success, Success, Success");
	Check("program run", "exit " + ExitCode(exe), "exit 25");
	Check("objects up to date for the link", n.Assemble(new KList { "asm/add.asm", "asm/mul.asm" }, asmObjs).Status + ", " + clang.Linker(all, exe).Status, "NoChanges, NoChanges");
	// Clean takes the objects, their dependency files and records, and leaves the folder and the rest
	Check("Clean", Show(n.Clean(asmObjs)), "true");
	Check("objects and their files gone", Show(!Files.Exists(asmObjs[0]) && !Files.Exists(asmObjs[0] + ".d") && !Files.Exists(asmObjs[0] + ".kdep")), "true");
	Check("folder and other files kept", Show(Folders.Exists(link) && Files.Exists(cObjs[0])), "true");
	Check("Clean again", Show(n.Clean(asmObjs)), "true");
	EndBanner();
}

// ------------------------------------------------------------------------------------------------
// Helpers
// ------------------------------------------------------------------------------------------------

/// <summary>
/// Applies one change and assembles add and mul again: exactly the expected units must be assembled.
/// </summary>
void Case(Nasm n, string name, Action change, string expected){
	change();
	ToolResult r = n.Assemble(Srcs("add", "mul"), Objs(n, "add", "mul"));
	string assembled = string.Join(",", n.LastAssemble!.Units.Where(u => u.Status == AsmUnitStatus.Assembled || u.Status == AsmUnitStatus.Warnings).Select(u => Path.GetFileNameWithoutExtension(u.Source)));
	Check(name, (r.Status == ToolStatus.Failed ? "FAILED " + n.LastError.Message + ", " : "") + "assembled [" + assembled + "]", "assembled [" + expected + "]");
}

string Counts(Nasm n){
	AssembleResult r = n.LastAssemble!;
	return r.Assembled + " assembled, " + r.UpToDate + " up to date, " + r.Failed.Count + " failed";
}

string Failure(Nasm n, ToolResult r){
	return r.Status + ", " + n.LastError.Code;
}

/// <summary>
/// Runs a program and returns its exit code, -1 when it could not run.
/// </summary>
int ExitCode(string program){
	return Exec(program, "");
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
	Msg.PrintTask($"{group,-40} : skipped ");
	Msg.PrintTaskWarning(reason);
	Msg.RawPrint(Environment.NewLine);
	TestResult("SKIPPED", group + " : " + reason);
}

void Check(string what, string actual, string expected){
	Msg.PrintTask($"{what,-40} : {actual,-52} ");
	if (actual == expected){
		Msg.PrintTaskSuccess("OK");
		passed++;
	} else {
		Msg.PrintTaskError("FAILED");
		failed++;
		Msg.PrintError($"{"expected",-40} : {expected}");
	}
	TestResult(actual == expected ? "OK" : "FAILED", what + " : " + actual);
}
