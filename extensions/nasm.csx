#pragma kombine requires 1.6
#pragma kombine module
/*---------------------------------------------------------------------------------------------------------

	Kombine NASM Extension

	(C) Kollective Networks 2026

	Assembles x86 and x86-64 sources with NASM, the Netwide Assembler, for build scripts: one object
	per source, in the style of the clang extension (the same output modes, records, diagnostics report
	and abort), and with nothing of it: the objects go to any librarian and linker, the clang
	extension's or another's, and a script may load both extensions. Every public member is documented
	in place; this header is the overview.

	Verbs. Assemble, Clean, Version and VersionCheck on a Nasm instance, ToolVersion static. Each verb
	reads its configuration from the NasmOptions of the instance (nasm.Options); the options set as
	default with SetAsDefault() are copied into every new instance, in this script and in its child
	scripts, as a stack: what a child sets reaches its own children and never its parent.

	Results. Assemble returns the ToolResult of the batch (Success, Warnings when a unit warned,
	NoChanges when nothing was to do, Failed) and leaves what it did in LastAssemble (the units with their status, diagnostics and
	counts); every failure leaves its reason in LastError and the text of the tool in LastOutput.
	Nasm.Status accumulates the counters of the whole run, child scripts included.

	Output. NasmOptions.Output: Silent, Progress (one progress line per verb, the default) or Detailed
	(one task line per unit). After a build, the warnings and errors are printed grouped per unit.

	Up to date checks. A unit is assembled when its object is missing, when its command line or the
	NASMENV variable changed, when the source or a file it includes (from the dependency file nasm
	writes with -MD) is missing or changed in content, or with rebuild. The record of an object is a
	small file next to it (<object>.kdep), with the dependency file (<object>.d).

	Minimum version. NASM 2.16.03: the dependency files of older versions are not reliable (path names
	fixed in 2.16, generation fixed in 2.16.02). The version is checked once per run before the first
	unit. The file declares "#pragma kombine requires 1.6" for the Tool batches and progress reporters.

---------------------------------------------------------------------------------------------------------*/

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

// An engine that compiled this file but is older than what the verbs rely on stops here
if (MkbHexVersion() < 0x0106)
	Msg.PrintAndAbort("The nasm extension requires Kombine 1.6 or newer (running " + MkbVersion() + ")");

// ------------------------------------------------------------------------------------------------
// Enumerations and results
// ------------------------------------------------------------------------------------------------

/// <summary>
/// What reaches the console while nasm runs, the value of NasmOptions.Output.
/// </summary>
public enum NasmOutput {
	/// <summary>Nothing at all, not even the diagnostics: the script reads LastAssemble and LastError.</summary>
	Silent,
	/// <summary>One progress line per verb through NasmOptions.Progress, then the diagnostics of the build, if any. The default.</summary>
	Progress,
	/// <summary>One task line per unit ("Assembling x: Ok"), the diagnostics after the batch, the verb closed with its result line.</summary>
	Detailed
}

/// <summary>
/// The outcome of one unit of an Assemble, in AssembleResult.Units.
/// </summary>
public enum AsmUnitStatus {
	/// <summary>Nothing to do: the object exists and no input or command changed.</summary>
	UpToDate,
	/// <summary>Assembled without diagnostics.</summary>
	Assembled,
	/// <summary>Assembled with warnings.</summary>
	Warnings,
	/// <summary>Not assembled: the errors are in the diagnostics of the unit.</summary>
	Failed,
	/// <summary>Not run: the batch was cancelled before it ran.</summary>
	Skipped
}

/// <summary>
/// One unit of an Assemble: a source, its object and what happened to it.
/// </summary>
public class AsmUnit {
	/// <summary>The source file as given to Assemble.</summary>
	public string Source { get; internal set; } = string.Empty;
	/// <summary>The object file as given to Assemble.</summary>
	public string Object { get; internal set; } = string.Empty;
	/// <summary>What happened to the unit.</summary>
	public AsmUnitStatus Status { get; internal set; } = AsmUnitStatus.UpToDate;
	/// <summary>Every line nasm printed for this unit, endings removed, as nasm wrote them.</summary>
	public List<string> Diagnostics { get; internal set; } = new List<string>();
	/// <summary>Warning lines counted in the diagnostics.</summary>
	public int Warnings { get; internal set; } = 0;
	/// <summary>Error lines counted in the diagnostics (error, fatal, panic).</summary>
	public int Errors { get; internal set; } = 0;
	/// <summary>The exit code of nasm, -1 when it was killed or never ran.</summary>
	public int ExitCode { get; internal set; } = 0;
	/// <summary>The command line of the unit.</summary>
	public string Command { get; internal set; } = string.Empty;
}

/// <summary>
/// What Assemble did, in Nasm.LastAssemble. The run wide counters are in Nasm.Status.
/// </summary>
public class AssembleResult {
	/// <summary>Every unit given to the call, in order.</summary>
	public List<AsmUnit> Units { get; internal set; } = new List<AsmUnit>();
	/// <summary>Units that had to be assembled (out of date or rebuild).</summary>
	public int Queued { get; internal set; } = 0;
	/// <summary>Units assembled, with or without warnings.</summary>
	public int Assembled { get; internal set; } = 0;
	/// <summary>Units that were up to date.</summary>
	public int UpToDate { get; internal set; } = 0;
	/// <summary>Warning lines counted over every unit.</summary>
	public int Warnings { get; internal set; } = 0;
	/// <summary>Error lines counted over every unit.</summary>
	public int Errors { get; internal set; } = 0;
	/// <summary>The units that failed, in order.</summary>
	public List<AsmUnit> Failed { get; internal set; } = new List<AsmUnit>();
	/// <summary>True when the batch was cancelled by a failure with the abort in effect: the units after it are Skipped.</summary>
	public bool Cancelled { get; internal set; } = false;
}

/// <summary>
/// The version of nasm, read from "nasm -v" ("NASM version 3.02 compiled on ..."). The fields are -1
/// when the tool is missing or prints no version.
/// </summary>
public class NasmVersion {
	/// <summary>Major version, -1 when not available.</summary>
	public int Major { get; internal set; } = -1;
	/// <summary>Minor version, -1 when not available.</summary>
	public int Minor { get; internal set; } = -1;
	/// <summary>Patch version, -1 when not available (0 when nasm prints only major.minor).</summary>
	public int Patch { get; internal set; } = -1;
	/// <summary>The first line nasm printed.</summary>
	public string Text { get; internal set; } = string.Empty;
	/// <summary>True when a version was read.</summary>
	public bool Available { get { return Major >= 0; } }
	/// <summary>True when the version is at least the one given.</summary>
	public bool AtLeast(int major, int minor, int patch) {
		return Major > major || (Major == major && (Minor > minor || (Minor == minor && Patch >= patch)));
	}
	/// <summary>"major.minor.patch", or "not available".</summary>
	public override string ToString() {
		return Available ? Major + "." + Minor.ToString("00") + "." + Patch.ToString("00") : "not available";
	}
}

/// <summary>
/// The counters accumulated over the run by every Assemble of this script and of its child scripts.
/// </summary>
public class NasmStatus {

	private static readonly Dictionary<string, long> counters = new Dictionary<string, long>();

	private long Get(string key) {
		lock (counters) {
			return counters.TryGetValue(key, out long v) ? v : 0;
		}
	}

	internal void Add(string key, long n) {
		lock (counters) {
			counters[key] = (counters.TryGetValue(key, out long v) ? v : 0) + n;
		}
	}

	/// <summary>Units queued (out of date) over the run.</summary>
	public long Queued { get { return Get("queued"); } }
	/// <summary>Units assembled without error over the run.</summary>
	public long Completed { get { return Get("completed"); } }
	/// <summary>Warning lines counted over the run.</summary>
	public long Warnings { get { return Get("warnings"); } }
	/// <summary>Error lines counted over the run.</summary>
	public long Errors { get { return Get("errors"); } }

	/// <summary>Sets every counter to zero.</summary>
	public void Reset() {
		lock (counters) {
			counters.Clear();
		}
	}

	/// <summary>Prints the counters in one line ("Assembly status: ...") at normal level.</summary>
	public void Print() {
		Msg.Print("Assembly status: " + Queued + " queued, " + Completed + " completed, " + Warnings + " warnings, " + Errors + " errors");
	}
}

// ------------------------------------------------------------------------------------------------
// The extension
// ------------------------------------------------------------------------------------------------

/// <summary>
/// NASM for build scripts: one instance per configuration, its verbs reading the options of the
/// instance. See the header of the file for the overview.
/// </summary>
public class Nasm {

	/// <summary>The oldest nasm the extension takes: the dependency files of older versions are not reliable.</summary>
	public const string MinimumVersion = "2.16.03";

	/// <summary>
	/// The configuration of an instance, shared through SetAsDefault(): every new Nasm instance, in
	/// this script or in a child script, starts with a copy of the options set as default.
	/// </summary>
	public class NasmOptions : ICloneable {

		/// <summary>Takes the concurrency of the machine.</summary>
		public NasmOptions() {
			ConcurrentBuild = Host.ProcessorCount();
		}

		/// <summary>
		/// Stores these options as the defaults every new Nasm instance copies, in this script and in
		/// its child scripts. The defaults are a stack: every child script receives its own copy, so what
		/// a child sets reaches its own children and never its parent, and is gone when the child returns.
		/// </summary>
		public void SetAsDefault() {
			if (SetScoped != null)
				SetScoped.Invoke(null, new object[] { SharedName, this, false });
			else
				Share.Set(SharedName, this);
		}

		/// <summary>Share.SetScoped of the engine, or null when the engine predates it.</summary>
		private static readonly System.Reflection.MethodInfo? SetScoped = typeof(Share).GetMethod("SetScoped", new[] { typeof(string), typeof(object), typeof(bool) });

		/// <summary>A copy of these options, the lists as new lists.</summary>
		public object Clone() {
			NasmOptions copy = new NasmOptions();
			copy.CopyFrom(this);
			return copy;
		}

		/// <summary>The assembler, a name on the PATH or a path. Default "nasm".</summary>
		public string NASM { get; set; } = "nasm";

		/// <summary>The extensions of the sources, several separated by ";". Default ".asm;.nasm". The comparison ignores the case on Windows and macOS.</summary>
		public string AsmExtension { get; set; } = ".asm;.nasm";

		/// <summary>
		/// The output format (-f): win64, win32, elf64, elf32, elfx32, macho64, coff, obj, bin... Empty,
		/// the default, takes the one of the host: win64 on Windows (win32 on a 32-bit x86 Windows), elf64
		/// on Linux (elf32 on 32-bit x86), macho64 on macOS. NASM makes x86 code only: on an ARM host the
		/// 64-bit x86 format is taken, for an x86-64 build.
		/// </summary>
		public string Format { get; set; } = string.Empty;

		/// <summary>The format the units are assembled to: Format, or the one of the host. Read only.</summary>
		public string EffectiveFormat {
			get {
				if (Format.Trim().Length > 0)
					return Format.Trim();
				bool x86 = RuntimeInformation.OSArchitecture == Architecture.X86;
				if (Host.IsWindows())
					return x86 ? "win32" : "win64";
				if (Host.IsMacOS())
					return "macho64";
				return x86 ? "elf32" : "elf64";
			}
		}

		/// <summary>
		/// The object extension of the format, the one nasm itself would choose: .obj for win32, win64,
		/// obj and obj2; nothing for bin; .ith, .srec, .dbg for those; .o for the others. Read only.
		/// </summary>
		public string ObjectExtension {
			get {
				switch (EffectiveFormat.ToLowerInvariant()) {
					case "win32": case "win64": case "obj": case "obj2": return ".obj";
					case "bin": return string.Empty;
					case "ith": return ".ith";
					case "srec": return ".srec";
					case "dbg": return ".dbg";
					default: return ".o";
				}
			}
		}

		/// <summary>Include directories, each passed as -I.</summary>
		public KList IncludeDirs { get; set; } = new KList();

		/// <summary>Defines, each passed as -D (NAME or NAME=value).</summary>
		public KList Defines { get; set; } = new KList();

		/// <summary>Files included before every source, each passed as -P.</summary>
		public KList PreIncludes { get; set; } = new KList();

		/// <summary>Other switches of every unit (-w+class, -Werror, -O0, --bits 32...).</summary>
		public KList Switches { get; set; } = new KList();

		/// <summary>Debug information (-g), in DebugFormat. Default false.</summary>
		public bool Debug { get; set; } = false;

		/// <summary>
		/// The debug format (-F) with Debug. Empty, the default, takes the one of the format: cv8 for win32
		/// and win64, dwarf for the elf and macho formats, the default of nasm for the others.
		/// </summary>
		public string DebugFormat { get; set; } = string.Empty;

		/// <summary>
		/// Prepended to every global and external symbol (--gprefix): "_" for the C symbols of macho64 and
		/// win32, which take a leading underscore. Default empty.
		/// </summary>
		public string SymbolPrefix { get; set; } = string.Empty;

		/// <summary>
		/// --reproducible: no version and no timestamp in the objects, so the same source gives the same
		/// bytes and what is built from the objects is not made again for nothing. Default true.
		/// </summary>
		public bool Reproducible { get; set; } = true;

		/// <summary>Units assembled in parallel. Default: the number of processors.</summary>
		public int ConcurrentBuild { get; set; } = 0;

		/// <summary>The listings of include paths, defines and switches, printed in the Progress and Detailed modes. Default false.</summary>
		public bool Verbose { get; set; } = false;

		/// <summary>The start message of the progress line. Empty, the default: "Assembling 3 files".</summary>
		public string TaskLabel { get; set; } = string.Empty;

		/// <summary>True, the default, prints the warnings in full in the report; false reduces them to their count per unit.</summary>
		public bool ShowWarnings { get; set; } = true;

		/// <summary>Given the source of a unit and one diagnostic line, returns whether it is printed. Null prints everything; the counts are not affected.</summary>
		public Func<string, string, bool>? DiagnosticFilter { get; set; } = null;

		/// <summary>What reaches the console while nasm runs. Default Progress.</summary>
		public NasmOutput Output { get; set; } = NasmOutput.Progress;

		/// <summary>The reporter of the progress line: a ProgressBar, ProgressDots or ProgressPlain. Null takes Progress.Default of the engine.</summary>
		public ITaskProgress? Progress { get; set; } = null;

		/// <summary>The default of the abortwhenfailed parameter: true, the default, aborts the script on a failure after printing its reason.</summary>
		public bool AbortOnFailure { get; set; } = true;

		/// <summary>Milliseconds one unit may run before it is killed and counted as failed. Zero, the default, no limit.</summary>
		public int Timeout { get; set; } = 0;

		/// <summary>The name the options are shared under.</summary>
		internal const string SharedName = "NasmOptions";

		/// <summary>The defaults of this script (set here or received from its parent), or null.</summary>
		public static object? SharedDefaults() => Share.Get(SharedName);

		/// <summary>Copies every property of another options object into this one (matched by name, the lists as new lists).</summary>
		public void CopyFrom(object source) => CopyProperties(source, this);

		/// <summary>Copies every property of this options object into another.</summary>
		public void CopyInto(object target) => CopyProperties(this, target);

		static void CopyProperties(object source, object target) {
			foreach (System.Reflection.PropertyInfo to in target.GetType().GetProperties()) {
				if (to.SetMethod == null || !to.SetMethod.IsPublic)
					continue;
				System.Reflection.PropertyInfo? from = source.GetType().GetProperty(to.Name);
				if (from == null || from.GetMethod == null)
					continue;
				object? value = from.GetValue(source);
				if (value is KList list)
					value = new KList(list);
				else if (value != null && to.PropertyType.IsEnum && value.GetType().IsEnum) {
					if (!System.Enum.TryParse(to.PropertyType, value.ToString(), out object? same))
						continue;
					value = same;
				}
				if (value != null && !to.PropertyType.IsInstanceOfType(value))
					continue;
				to.SetValue(target, value);
			}
		}
	}

	/// <summary>Creates an instance with a copy of the options set as default, or the built in defaults.</summary>
	public Nasm() {
		if (NasmOptions.SharedDefaults() is object defaults)
			Options.CopyFrom(defaults);
	}

	/// <summary>The options of this instance, read by every verb.</summary>
	public NasmOptions Options { get; private set; } = new NasmOptions();

	/// <summary>Delegate called with every unit about to be assembled; returns extra arguments for it.</summary>
	public delegate string ProcessFileDelegate(string file);

	/// <summary>Called with every unit about to be assembled to add arguments for it. Null by default.</summary>
	public ProcessFileDelegate? ProcessFile = null;

	/// <summary>The reason of the last failure: NotFound (a source, the tool), Failed (an assembly error, a timeout, a failure of the tool), InvalidArgument, NotSupported (an unknown extension, a nasm too old), IoError. Reset by every verb.</summary>
	public ApiError LastError { get; private set; } = ApiError.None;

	/// <summary>The text nasm printed in the last verb, every unit in order.</summary>
	public string LastOutput { get; private set; } = string.Empty;

	/// <summary>What the last Assemble did. Null before the first call.</summary>
	public AssembleResult? LastAssemble { get; private set; } = null;

	/// <summary>The counters accumulated over the run by every instance of this script and of its child scripts.</summary>
	public static NasmStatus Status { get; } = new NasmStatus();

	// --------------------------------------------------------------------------------------------
	// Verbs
	// --------------------------------------------------------------------------------------------

	/// <summary>
	/// Assembles the sources that are out of date into their objects, one to one. A unit runs when its
	/// object is missing, when its command line or NASMENV changed, when the source or a file it
	/// includes is missing or changed in content, or with rebuild. The units run in parallel up to
	/// ConcurrentBuild; the folders of the objects are created, and the dependency file of each unit is
	/// written next to its object (-MD).
	/// </summary>
	/// <param name="src">The sources.</param>
	/// <param name="obj">The objects, in the same order and number (InvalidArgument otherwise, as are duplicates).</param>
	/// <param name="abortwhenfailed">Null takes NasmOptions.AbortOnFailure. True aborts the script on a failure after the report; false keeps assembling the other units and returns the failed result.</param>
	/// <param name="rebuild">True assembles every unit whatever its state.</param>
	/// <returns>Success, Warnings when a unit warned, NoChanges when nothing was to do, Failed otherwise with the reason in LastError. The detail is in LastAssemble.</returns>
	public ToolResult Assemble(KList src, KList obj, bool? abortwhenfailed = null, bool rebuild = false) {
		bool abort = abortwhenfailed ?? Options.AbortOnFailure;
		Begin();
		AssembleResult result = new AssembleResult();
		LastAssemble = result;
		if (src.Count() != obj.Count())
			return FailResult(ErrorCode.InvalidArgument, "the source and object lists must have the same number of elements (" + src.Count() + " and " + obj.Count() + ")", "Assemble", abort);
		// The same file under two spellings (same.obj, ./same.obj) is a duplicate: one unit would overwrite another
		string? repeated = Repeated(src) ?? Repeated(obj);
		if (repeated != null)
			return FailResult(ErrorCode.InvalidArgument, "the source or object list has duplicates: " + repeated, "Assemble", abort);
		Listing("Include paths:", Options.IncludeDirs, VerboseLevel);
		Listing("Defines:", Options.Defines, VerboseLevel);
		Listing("Pre includes:", Options.PreIncludes, VerboseLevel);
		Listing("Switches:", Options.Switches, VerboseLevel);
		foreach (KValue v in Options.IncludeDirs)
			if (v.IsEmpty())
				return FailResult(ErrorCode.InvalidArgument, "empty include directory found", "Assemble", abort);
		foreach (KValue v in Options.Defines)
			if (v.IsEmpty())
				return FailResult(ErrorCode.InvalidArgument, "empty define found", "Assemble", abort);
		string format = Options.EffectiveFormat;
		string common = Join(new[] {
			"-f " + format,
			Options.Debug ? "-g" : "",
			Options.Debug && DebugFormatOf(format).Length > 0 ? "-F " + DebugFormatOf(format) : "",
			Options.SymbolPrefix.Length > 0 ? "--gprefix " + Q(Options.SymbolPrefix) : "",
			Options.Reproducible ? "--reproducible" : "",
			Join(Options.IncludeDirs.Select(v => "-I" + Q(v))),
			Join(Options.Defines.Select(v => "-D" + Q(v))),
			Join(Options.PreIncludes.Select(v => "-P" + Q(v))),
			Join(Options.Switches.Select(v => (string)v))
		});
		// The units: checked, and queued when out of date
		List<Job> jobs = new List<Job>();
		bool toolChecked = false;
		System.Diagnostics.Stopwatch checks = System.Diagnostics.Stopwatch.StartNew();
		for (int a = 0; a != src.Count(); a++) {
			AsmUnit unit = new AsmUnit { Source = src[a], Object = obj[a] };
			result.Units.Add(unit);
			if (!HasExtension(src[a], Options.AsmExtension)) {
				unit.Status = AsmUnitStatus.Skipped;
				return FailResult(ErrorCode.NotSupported, "the source " + src[a] + " has an extension outside AsmExtension (" + Options.AsmExtension + ")", "Assemble", abort);
			}
			string srcf = RealPath(src[a]);
			string objf = RealPath(obj[a]);
			if (!Files.Exists(srcf))
				return FailResult(ErrorCode.NotFound, "source file not found: " + src[a], "Assemble", abort);
			// The tool and its version once per call, before anything is queued
			if (!toolChecked) {
				if (!CheckTool(abort, out ToolResult? failure))
					return failure!;
				toolChecked = true;
			}
			string args = Join(new[] { common, "-MD", Q(DepFile(objf)), Extra(src[a]), Q(srcf), "-o", Q(objf) });
			unit.Command = Options.NASM + " " + args;
			if (rebuild || !UpToDate(objf, unit.Command)) {
				jobs.Add(new Job { Cmd = Options.NASM, Args = args, Unit = unit, Label = src[a], Source = srcf, Output = objf });
			} else {
				unit.Status = AsmUnitStatus.UpToDate;
				result.UpToDate++;
			}
		}
		result.Queued = jobs.Count;
		Msg.Print("nasm: " + src.Count() + " units checked in " + checks.ElapsedMilliseconds + " ms, " + jobs.Count + " to assemble", Msg.LogLevels.Verbose);
		Status.Add("queued", jobs.Count);
		// nasm does not create the folder of its output
		if (jobs.Count > 0)
			Folders.Create(obj.AsFolders());
		string label = Options.TaskLabel.Length > 0 ? Options.TaskLabel : "Assembling " + src.Count() + " file" + (src.Count() == 1 ? "" : "s");
		DateTime batchStart = DateTime.UtcNow;
		ToolResult res = RunBatch(label, jobs, abort, result, result.UpToDate);
		DateTime batchEnd = DateTime.UtcNow;
		foreach (Job j in jobs) {
			AsmUnit u = j.Unit!;
			result.Warnings += u.Warnings;
			result.Errors += u.Errors;
			if (u.Status == AsmUnitStatus.Assembled || u.Status == AsmUnitStatus.Warnings) {
				result.Assembled++;
				Record(RecordFile(j.Output), u.Command, DepInputs(j.Source, j.Output), batchStart, batchEnd);
			} else {
				DeleteRecord(RecordFile(j.Output));
				if (u.Status == AsmUnitStatus.Failed)
					result.Failed.Add(u);
			}
		}
		Status.Add("completed", result.Assembled);
		Status.Add("warnings", result.Warnings);
		Status.Add("errors", result.Errors);
		LastOutput = string.Join("", jobs.Select(j => j.Text));
		Report(jobs, result.Warnings, result.Errors, result.Failed.Count, result.Queued == 0, jobs.Any(j => j.ToolFailure));
		if (result.Failed.Count > 0 || result.Cancelled)
			return FailResult(ErrorCode.Failed, FailureMessage(jobs), "Assemble", abort, res, AbortText(jobs));
		if (jobs.Count == 0)
			return ToolResult.DefaultNoChanges();
		return res;
	}

	/// <summary>
	/// Deletes the objects with their dependency files and records. Only those files: the folders stay,
	/// since the objects of other compilers may share them.
	/// </summary>
	/// <param name="obj">The objects, as given to Assemble.</param>
	/// <returns>True when the files are gone (already absent counts); false with IoError in LastError otherwise.</returns>
	public bool Clean(KList obj) {
		Begin();
		foreach (KValue o in obj) {
			string objf = RealPath(o);
			foreach (string f in new[] { objf, DepFile(objf), RecordFile(objf) }) {
				if (Files.Exists(f) && !Files.Delete(f))
					return Fail(ErrorCode.IoError, "file not deleted: " + f + " (" + Files.LastError.Message + ")", "Clean", false);
			}
		}
		return true;
	}

	/// <summary>The version of the nasm of the options (nasm -v).</summary>
	/// <returns>The version, fields -1 when the tool is missing or prints no version.</returns>
	public NasmVersion Version() {
		Begin();
		NasmVersion v = ToolVersion(Options.NASM);
		if (!v.Available)
			Fail(ErrorCode.NotFound, "tool not found or no version printed: " + Options.NASM + " (NasmOptions.NASM)", "Version", false);
		return v;
	}

	/// <summary>True when the nasm of the options is at least the given version.</summary>
	/// <returns>True when the version is enough; false with NotSupported (or NotFound when the tool is missing) in LastError.</returns>
	public bool VersionCheck(int major, int minor, int patch) {
		Begin();
		NasmVersion v = ToolVersion(Options.NASM);
		if (!v.Available)
			return Fail(ErrorCode.NotFound, "tool not found or no version printed: " + Options.NASM + " (NasmOptions.NASM)", "VersionCheck", false);
		if (!v.AtLeast(major, minor, patch))
			return Fail(ErrorCode.NotSupported, Options.NASM + " " + v + " is older than the required " + major + "." + minor + "." + patch, "VersionCheck", false);
		return true;
	}

	/// <summary>The version of a nasm, by name or path (nasm -v). Static: it needs nothing of an instance.</summary>
	/// <param name="tool">The tool, a name on the PATH or a path.</param>
	/// <returns>The version, fields -1 when the tool is missing or prints no version.</returns>
	public static NasmVersion ToolVersion(string tool) {
		NasmVersion info = new NasmVersion();
		if (FindTool(tool) == null)
			return info;
		Tool t = new Tool("nasm");
		t.Timeout = 20000;
		ToolResult r = t.CommandSync(tool, "-v");
		string text = string.Concat(r.Stdout) + string.Concat(r.Stderr);
		foreach (string line in text.Split('\n')) {
			string l = line.Trim('\r', ' ', '\t');
			if (l.Length == 0)
				continue;
			if (info.Text.Length == 0)
				info.Text = l;
			Match m = VersionPattern.Match(l);
			if (m.Success) {
				info.Major = int.Parse(m.Groups[1].Value);
				info.Minor = int.Parse(m.Groups[2].Value);
				info.Patch = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
			}
			break;
		}
		return info;
	}

	// --------------------------------------------------------------------------------------------
	// The tool
	// --------------------------------------------------------------------------------------------

	/// <summary>The versions of the tools checked in this run, by resolved path.</summary>
	private static readonly Dictionary<string, NasmVersion> CheckedTools = new Dictionary<string, NasmVersion>(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// The tool exists and is not older than MinimumVersion: looked at once per run for each tool.
	/// </summary>
	private bool CheckTool(bool abort, out ToolResult? failure) {
		failure = null;
		string? path = FindTool(Options.NASM);
		if (path == null) {
			failure = FailResult(ErrorCode.NotFound, "tool not found: " + Options.NASM + " (NasmOptions.NASM)", "Assemble", abort);
			return false;
		}
		NasmVersion? v;
		lock (CheckedTools) {
			CheckedTools.TryGetValue(path, out v);
		}
		if (v == null) {
			v = ToolVersion(path);
			lock (CheckedTools) {
				CheckedTools[path] = v;
			}
			Msg.Print("nasm: " + path + " is version " + v, Msg.LogLevels.Verbose);
		}
		string[] min = MinimumVersion.Split('.');
		if (!v.Available || !v.AtLeast(int.Parse(min[0]), int.Parse(min[1]), int.Parse(min[2]))) {
			failure = FailResult(ErrorCode.NotSupported, Options.NASM + " " + v + " is older than " + MinimumVersion + ", the oldest the extension takes: the dependency files of older versions are not reliable", "Assemble", abort);
			return false;
		}
		return true;
	}

	/// <summary>The debug format of an output format: DebugFormat, or cv8 for win, dwarf for elf and macho.</summary>
	private string DebugFormatOf(string format) {
		if (Options.DebugFormat.Trim().Length > 0)
			return Options.DebugFormat.Trim();
		string f = format.ToLowerInvariant();
		if (f == "win32" || f == "win64")
			return "cv8";
		if (f.StartsWith("elf") || f.StartsWith("macho"))
			return "dwarf";
		return string.Empty;
	}

	/// <summary>The tools found, by name, once per run.</summary>
	private static readonly Dictionary<string, string?> FoundTools = new Dictionary<string, string?>();

	/// <summary>The full path of a tool: a path is checked as it is, a name searched on the PATH (PATHEXT on Windows). Null when not found.</summary>
	private static string? FindTool(string tool) {
		lock (FoundTools) {
			if (FoundTools.TryGetValue(tool, out string? known))
				return known;
		}
		string? found = null;
		if (tool.Contains('/') || tool.Contains('\\')) {
			if (Files.Exists(tool))
				found = Path.GetFullPath(tool);
		} else {
			List<string> extensions = new List<string> { string.Empty };
			if (Host.IsWindows()) {
				string pathext = Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT";
				extensions.AddRange(pathext.Split(';').Where(e => e.Length > 0));
			}
			string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
			foreach (string dir in path.Split(Path.PathSeparator)) {
				if (dir.Length == 0)
					continue;
				foreach (string ext in extensions) {
					string candidate = Path.Combine(dir.Trim('"'), tool + ext);
					if (Files.Exists(candidate)) {
						found = candidate;
						break;
					}
				}
				if (found != null)
					break;
			}
		}
		lock (FoundTools) {
			FoundTools[tool] = found;
		}
		return found;
	}

	// --------------------------------------------------------------------------------------------
	// The runner
	// --------------------------------------------------------------------------------------------

	/// <summary>One unit of a batch and what it produced.</summary>
	private class Job {
		public string Cmd = string.Empty;
		public string Args = string.Empty;
		public string Label = string.Empty;
		public AsmUnit? Unit = null;
		public string Source = string.Empty;
		public string Output = string.Empty;
		public ToolResult? Result = null;
		public List<string> Lines = new List<string>();
		public string Text = string.Empty;
		public int Warnings = 0;
		public int Errors = 0;
		public bool Failed = false;
		public bool ToolFailure = false;
		public bool TimedOut = false;
		public bool Ran = false;
	}

	/// <summary>
	/// Runs the units as one batch with the concurrency, the timeout and the output mode of the
	/// options; with the abort in effect the batch is cancelled at the first failure.
	/// </summary>
	private ToolResult RunBatch(string label, List<Job> jobs, bool abort, AssembleResult result, int upToDate) {
		NasmOutput mode = Options.Output;
		if (jobs.Count == 0) {
			UpToDateLine(label);
			return ToolResult.DefaultNoChanges();
		}
		Tool tool = new Tool("nasm");
		tool.ConcurrentCommands = (uint)Math.Max(1, Options.ConcurrentBuild);
		tool.Timeout = Options.Timeout;
		ITaskProgress? progress = null;
		if (mode == NasmOutput.Progress) {
			progress = Options.Progress ?? Kltv.Kombine.Api.Progress.Default;
			progress.Start(label);
		}
		int done = 0;
		int warnings = 0;
		bool cancelled = false;
		bool closed = false;
		object sync = new object();
		foreach (Job job in jobs) {
			Job current = job;
			Msg.Print("nasm: " + current.Cmd + " " + current.Args, Msg.LogLevels.Verbose);
			tool.QueueCommand(current.Cmd, current.Args, current.Label, (ref ToolResult r) => {
				lock (sync) {
					if (closed)
						return;
					Collect(current, r, cancelled);
					done++;
					warnings += current.Warnings;
					if (current.Warnings > 0 && !current.Failed)
						r.Status = ToolStatus.Warnings;
					UnitLine(current, DetailLevel);
					if (progress != null)
						progress.Report((double)done / jobs.Count, done + "/" + jobs.Count + " assembled" + (upToDate > 0 ? ", " + upToDate + " up to date" : ""));
					if (current.Failed && abort && !cancelled) {
						cancelled = true;
						tool.CancelCommands();
					}
				}
			});
		}
		ToolResult res;
		try {
			res = tool.ExecuteCommands(true);
		} finally {
			lock (sync) {
				closed = true;
			}
			foreach (Job job in jobs) {
				if (!job.Ran) {
					job.Unit!.Status = AsmUnitStatus.Skipped;
					if (!cancelled) {
						// Never ran without a cancellation: the tool could not be launched
						job.Failed = true;
						job.ToolFailure = true;
						job.Unit.Status = AsmUnitStatus.Failed;
					}
				}
			}
			if (progress != null) {
				int errors = jobs.Sum(j => j.Errors);
				int failedJobs = jobs.Count(j => j.Failed);
				progress.Finish(ResultText(failedJobs, errors, warnings, jobs.Any(j => j.ToolFailure), false), failedJobs > 0 ? ProgressOutcome.Error : (warnings > 0 ? ProgressOutcome.Warning : ProgressOutcome.Success));
			}
		}
		result.Cancelled = cancelled;
		return res;
	}

	/// <summary>Records the result of one unit: the text, the lines, the counts and the status.</summary>
	private void Collect(Job job, ToolResult r, bool cancelled) {
		job.Ran = true;
		job.Result = r;
		job.Text = string.Concat(r.Stdout) + string.Concat(r.Stderr);
		job.Lines = Lines(r.Stderr).Concat(Lines(r.Stdout)).ToList();
		job.TimedOut = job.Lines.Any(l => l.StartsWith("timeout after "));
		foreach (string line in job.Lines) {
			switch (Severity(line)) {
				case 1: job.Warnings++; break;
				case 2: job.Errors++; break;
			}
		}
		bool exitFailed = r.ExitCode != 0;
		job.Failed = exitFailed;
		if (exitFailed && job.Errors == 0 && !job.TimedOut) {
			// Killed by the cancellation of the batch: not a failure of its own
			if (cancelled) {
				job.Failed = false;
				job.Ran = false;
				return;
			}
			job.ToolFailure = true;
		}
		AsmUnit unit = job.Unit!;
		unit.ExitCode = r.ExitCode;
		unit.Diagnostics = job.Lines;
		unit.Warnings = job.Warnings;
		unit.Errors = job.Errors;
		unit.Status = job.Failed ? AsmUnitStatus.Failed : (job.Warnings > 0 ? AsmUnitStatus.Warnings : AsmUnitStatus.Assembled);
	}

	/// <summary>The level of the detailed lines: normal in Detailed, verbose otherwise (a message handler receives them always).</summary>
	private Msg.LogLevels DetailLevel { get { return Options.Output == NasmOutput.Detailed ? Msg.LogLevels.Normal : Msg.LogLevels.Verbose; } }

	/// <summary>The level of the listings: normal with Verbose in Progress and Detailed, verbose otherwise.</summary>
	private Msg.LogLevels VerboseLevel { get { return Options.Verbose && Options.Output != NasmOutput.Silent ? Msg.LogLevels.Normal : Msg.LogLevels.Verbose; } }

	/// <summary>The level of the diagnostics report: normal in Progress and Detailed, verbose in Silent.</summary>
	private Msg.LogLevels ReportLevel { get { return Options.Output == NasmOutput.Silent ? Msg.LogLevels.Verbose : Msg.LogLevels.Normal; } }

	/// <summary>The task line of one unit: "Assembling x: Ok".</summary>
	private static void UnitLine(Job job, Msg.LogLevels level) {
		Msg.PrintTask("Assembling " + job.Label + ":", level);
		if (job.Failed)
			Msg.PrintTaskError(" Failed", level);
		else if (job.Warnings > 0)
			Msg.PrintTaskWarning(" Warnings", level);
		else
			Msg.PrintTaskSuccess(" Ok", level);
	}

	/// <summary>The line of a call with nothing to do: the progress line ended "ok (up to date)" in Progress, the result line otherwise.</summary>
	private void UpToDateLine(string label) {
		if (Options.Output == NasmOutput.Progress) {
			ITaskProgress progress = Options.Progress ?? Kltv.Kombine.Api.Progress.Default;
			progress.Start(label);
			progress.Finish("ok (up to date)", ProgressOutcome.Success);
		} else {
			Msg.PrintTask("Assemble: ", DetailLevel);
			Msg.PrintTaskSuccess("ok (up to date)", DetailLevel);
		}
	}

	/// <summary>The result text: ok, ok (up to date), ok (n warnings), failed (n errors), failed (tool failure).</summary>
	private static string ResultText(int failed, int errors, int warnings, bool toolFailure, bool upToDate) {
		if (failed > 0) {
			if (errors > 0)
				return "failed (" + errors + " error" + (errors == 1 ? "" : "s") + ")";
			return toolFailure ? "failed (tool failure)" : "failed";
		}
		if (upToDate)
			return "ok (up to date)";
		if (warnings > 0)
			return "ok (" + warnings + " warning" + (warnings == 1 ? "" : "s") + ")";
		return "ok";
	}

	/// <summary>The report after a batch: the diagnostics grouped per unit, then the result line at the detail level.</summary>
	private void Report(List<Job> jobs, int warnings, int errors, int failed, bool upToDate, bool toolFailure) {
		foreach (Job job in jobs) {
			if (job.Warnings == 0 && job.Errors == 0 && !job.Failed && job.Lines.Count == 0)
				continue;
			PrintDiagnostics(job, ReportLevel);
		}
		Msg.PrintTask("Assemble: ", DetailLevel);
		string text = ResultText(failed, errors, warnings, toolFailure, upToDate);
		if (failed > 0)
			Msg.PrintTaskError(text, DetailLevel);
		else if (warnings > 0)
			Msg.PrintTaskWarning(text, DetailLevel);
		else
			Msg.PrintTaskSuccess(text, DetailLevel);
	}

	/// <summary>
	/// The diagnostics of one unit: a header with the unit, then each line indented as warning or error;
	/// the warnings with ShowWarnings false and the lines DiagnosticFilter refuses go out at verbose level.
	/// </summary>
	private void PrintDiagnostics(Job job, Msg.LogLevels level) {
		int hiddenWarnings = 0;
		bool shown = false;
		List<(string line, int kind, Msg.LogLevels level)> lines = new List<(string, int, Msg.LogLevels)>();
		foreach (string line in job.Lines) {
			int severity = Severity(line);
			Msg.LogLevels l = level;
			if (severity == 1 && !Options.ShowWarnings) {
				l = Msg.LogLevels.Verbose;
				hiddenWarnings++;
			}
			if (l == level && severity != 0 && Options.DiagnosticFilter != null && !Options.DiagnosticFilter(job.Label, line))
				l = Msg.LogLevels.Verbose;
			if (severity == 0 && !job.Failed && !job.TimedOut)
				l = Msg.LogLevels.Verbose;
			if (l == level)
				shown = true;
			lines.Add((line, severity, l));
		}
		if (lines.Count == 0)
			return;
		Msg.LogLevels headerLevel = shown || hiddenWarnings > 0 ? level : Msg.LogLevels.Verbose;
		string header = job.Label + ":" + (hiddenWarnings > 0 ? " " + hiddenWarnings + " warning" + (hiddenWarnings == 1 ? "" : "s") : "");
		if (job.Failed && job.Errors > 0)
			Msg.PrintError(header, headerLevel);
		else if (job.Failed)
			Msg.PrintError(header + (job.TimedOut ? " timed out" : " tool failure, see below"), headerLevel);
		else if (job.Warnings > 0)
			Msg.PrintWarning(header, headerLevel);
		else
			Msg.Print(header, headerLevel);
		Msg.BeginIndent();
		foreach ((string line, int kind, Msg.LogLevels l) in lines) {
			if (kind == 2)
				Msg.PrintError(line, l);
			else if (kind == 1)
				Msg.PrintWarning(line, l);
			else
				Msg.Print(line, l);
		}
		Msg.EndIndent();
	}

	/// <summary>The message of LastError for a failed batch: the first error line and the counts, or the hint of a tool failure.</summary>
	private string FailureMessage(List<Job> jobs) {
		Job? first = jobs.FirstOrDefault(j => j.Failed);
		if (first == null)
			return "the batch was cancelled";
		if (first.TimedOut)
			return first.Label + ": timeout after " + Options.Timeout + " ms (" + jobs.Count(j => j.Failed) + " failed)";
		if (first.ToolFailure) {
			string hint = first.Lines.Count > 0 ? first.Lines[0] : "no output";
			return first.Cmd + " failed without any diagnostic (exit code " + (first.Result?.ExitCode ?? -1) + "): check that '" + first.Cmd + "' (NasmOptions.NASM) is installed and on the PATH. " + hint;
		}
		string line = first.Lines.FirstOrDefault(l => Severity(l) == 2) ?? first.Label + ": failed";
		return line + " (" + FailureSummary(jobs) + ")";
	}

	/// <summary>The counts of a failed batch: "2 errors in 1 unit", "tool failure", "timeout".</summary>
	private static string FailureSummary(List<Job> jobs) {
		int errors = jobs.Sum(j => j.Errors);
		int failed = jobs.Count(j => j.Failed);
		Job? first = jobs.FirstOrDefault(j => j.Failed);
		if (first == null)
			return "cancelled";
		if (first.TimedOut)
			return "timeout" + (failed > 1 ? " (" + failed + " units)" : "");
		if (first.ToolFailure && errors == 0)
			return "tool failure";
		return errors + " error" + (errors == 1 ? "" : "s") + " in " + failed + " unit" + (failed == 1 ? "" : "s");
	}

	/// <summary>The abort line after a failed batch: the counts when the report printed the diagnostics, the full reason in Silent.</summary>
	private string? AbortText(List<Job> jobs) {
		if (Options.Output == NasmOutput.Silent)
			return null;
		return "nasm Assemble failed: " + FailureSummary(jobs);
	}

	// --------------------------------------------------------------------------------------------
	// Diagnostics
	// --------------------------------------------------------------------------------------------

	/// <summary>file:line: severity: text and file: severity: text (a fatal error has no line), a drive letter allowed in front; nasm: severity: text.</summary>
	private static readonly Regex DiagnosticGnu = new Regex(@"^(?:[A-Za-z]:)?[^:\r\n]+(?::\d+)?: (warning|error|fatal|panic|critical|note|info|debug): ", RegexOptions.Compiled);
	/// <summary>file(line) : severity: text, the -Xvc form.</summary>
	private static readonly Regex DiagnosticVc = new Regex(@"^.+?\(\d+\) ?: (warning|error|fatal|panic|critical|note|info|debug): ", RegexOptions.Compiled);
	/// <summary>The first major.minor[.patch] of a version line.</summary>
	private static readonly Regex VersionPattern = new Regex(@"(\d+)\.(\d+)(?:\.(\d+))?", RegexOptions.Compiled);

	/// <summary>1 for a warning line, 2 for an error, fatal, critical or panic line, 0 for anything else.</summary>
	private static int Severity(string line) {
		Match m = DiagnosticGnu.Match(line);
		if (!m.Success)
			m = DiagnosticVc.Match(line);
		if (!m.Success)
			return 0;
		switch (m.Groups[1].Value) {
			case "warning": return 1;
			case "error": case "fatal": case "panic": case "critical": return 2;
			default: return 0;
		}
	}

	/// <summary>The fragments of an output as lines, endings removed, empty ones dropped.</summary>
	private static List<string> Lines(string[] fragments) {
		return string.Concat(fragments).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
	}

	// --------------------------------------------------------------------------------------------
	// Failures and command lines
	// --------------------------------------------------------------------------------------------

	/// <summary>Starts a verb: the last failure and output are reset.</summary>
	private void Begin() {
		LastError = ApiError.None;
		LastOutput = string.Empty;
		states.Clear();
	}

	/// <summary>Records a failure, logs it at verbose level and aborts when the abort is in effect. Returns false.</summary>
	private bool Fail(ErrorCode code, string message, string source, bool abort, string? abortText = null) {
		LastError = new ApiError(code, message, source);
		Msg.PrintWarning("nasm: " + LastError.ToString(), Msg.LogLevels.Verbose);
		if (abort)
			Msg.PrintAndAbort(abortText ?? "nasm " + source + " failed (" + code + "): " + message);
		return false;
	}

	/// <summary>
	/// The first file of a list that repeats an earlier one, compared by full path (case aside on
	/// Windows and macOS); null when none repeats.
	/// </summary>
	private static string? Repeated(KList list) {
		HashSet<string> seen = new HashSet<string>(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
		foreach (KValue v in list)
			if (!seen.Add(Path.GetFullPath(v.ToString())))
				return v.ToString();
		return null;
	}

	/// <summary>Records a failure and returns the failed ToolResult (the one given, or a default).</summary>
	private ToolResult FailResult(ErrorCode code, string message, string source, bool abort, ToolResult? result = null, string? abortText = null) {
		Fail(code, message, source, abort, abortText);
		if (result != null && result.Status != ToolStatus.Failed)
			result.Status = ToolStatus.Failed;
		return result ?? ToolResult.DefaultFailed();
	}

	/// <summary>Quotes an argument that contains spaces.</summary>
	private static string Q(string arg) {
		if (arg.Length == 0)
			return arg;
		if (arg.Contains(' ') && !arg.StartsWith("\""))
			return "\"" + arg + "\"";
		return arg;
	}

	/// <summary>Joins arguments with one space, skipping the empty ones.</summary>
	private static string Join(IEnumerable<string> parts) {
		return string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
	}

	/// <summary>The extra arguments of a unit from the ProcessFile delegate.</summary>
	private string Extra(string file) {
		return ProcessFile != null ? (ProcessFile.Invoke(file) ?? string.Empty) : string.Empty;
	}

	/// <summary>The listing of one option at the level given.</summary>
	private static void Listing(string title, KList values, Msg.LogLevels level) {
		Msg.Print(title, level);
		Msg.BeginIndent();
		foreach (KValue v in values)
			Msg.Print(v, level);
		Msg.EndIndent();
	}

	/// <summary>True when the file has one of the extensions of a list ("a;b"), the case ignored on Windows and macOS.</summary>
	private static bool HasExtension(string file, string extensions) {
		StringComparison c = Host.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
		foreach (string e in extensions.Split(';')) {
			string ext = e.Trim();
			if (ext.Length > 0 && file.EndsWith(ext, c))
				return true;
		}
		return false;
	}

	// --------------------------------------------------------------------------------------------
	// Up to date checks
	// --------------------------------------------------------------------------------------------

	/// <summary>The dependency file of an object, written by nasm with -MD.</summary>
	private static string DepFile(string obj) {
		return obj + ".d";
	}

	/// <summary>The record of an object, next to it.</summary>
	private static string RecordFile(string output) {
		return output + ".kdep";
	}

	/// <summary>The inputs of an assembled unit: the source and the files of its dependency file.</summary>
	private List<string> DepInputs(string source, string obj) {
		List<string> inputs = new List<string> { source };
		string dep = DepFile(obj);
		if (Files.Exists(dep))
			inputs.AddRange(ParseDepFile(Files.ReadTextFile(dep)));
		return inputs.Select(i => Path.GetFullPath(i)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	/// <summary>The first line of a record, with the version of its layout.</summary>
	private const string RecordHeader = "kombine-record 2";

	/// <summary>The hash recorded for an input written while nasm ran: no content has it, so the next check assembles again.</summary>
	private const string ChangedWhileBuilding = "changed-while-building";

	/// <summary>
	/// The part of the environment that changes what nasm produces, hashed with the command line: the
	/// NASMENV options and the file the tool resolves to on the path.
	/// </summary>
	private string EnvironmentKey() {
		string resolved = FindTool(Options.NASM) ?? Options.NASM;
		if (Host.IsWindows())
			resolved = resolved.ToLowerInvariant();
		return "\nNASMENV=" + KValue.Import("NASMENV", "") + "\nTOOL=" + resolved;
	}

	/// <summary>A drive letter in lower case at the start of a path inside a command line.</summary>
	private static readonly Regex LowerDrive = new Regex(@"(?<=^|[\s""'=,;]|(?:^|[\s""'])[-/][A-Za-z])[a-z](?=:[\\/])", RegexOptions.Compiled);

	/// <summary>The command line as it is hashed: on Windows the drive letters in upper case.</summary>
	private static string CommandKey(string command) {
		if (!Host.IsWindows())
			return command;
		return LowerDrive.Replace(command, m => m.Value.ToUpperInvariant());
	}

	/// <summary>
	/// Decides whether an object is up to date from its record: the command line must be the same and
	/// every recorded input must exist and be unchanged (by date and size, or else by content).
	/// </summary>
	private bool UpToDate(string output, string command) {
		if (!Files.Exists(output)) {
			Msg.Print("nasm: " + output + " does not exist, it will be assembled", Msg.LogLevels.Verbose);
			return false;
		}
		if (!Files.Exists(DepFile(output))) {
			Msg.Print("nasm: " + DepFile(output) + " is missing, " + output + " will be assembled", Msg.LogLevels.Verbose);
			return false;
		}
		string commandHash = Hash(Encoding.UTF8.GetBytes(CommandKey(command) + EnvironmentKey()));
		string recordFile = RecordFile(output);
		if (!Files.Exists(recordFile)) {
			Msg.Print("nasm: " + output + " has no record, it will be assembled", Msg.LogLevels.Verbose);
			return false;
		}
		string[] lines = ((string)Files.ReadTextFile(recordFile)).Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
		if (lines.Length < 2 || lines[0] != RecordHeader || !lines[1].StartsWith("command ")) {
			Msg.Print("nasm: the record of " + output + " is of another layout, it will be assembled", Msg.LogLevels.Verbose);
			return false;
		}
		if (lines[1].Substring(8) != commandHash) {
			Msg.Print("nasm: the command of " + output + " changed, it will be assembled", Msg.LogLevels.Verbose);
			return false;
		}
		bool refresh = false;
		for (int l = 2; l < lines.Length; l++) {
			string line = lines[l];
			if (line.Length == 0)
				continue;
			string[] fields = line.Split('\t', 4);
			if (fields.Length != 4) {
				Msg.Print("nasm: the record of " + output + " is unreadable, it will be assembled", Msg.LogLevels.Verbose);
				return false;
			}
			string path = fields[3];
			FileState? state = StateOf(path);
			if (state == null) {
				Msg.Print("nasm: " + path + " is missing, " + output + " will be assembled", Msg.LogLevels.Verbose);
				return false;
			}
			if (long.TryParse(fields[1], out long ticks) && long.TryParse(fields[2], out long size) && ticks == state.Ticks && size == state.Size)
				continue;
			if (HashOf(path, state) != fields[0]) {
				Msg.Print("nasm: " + path + " changed, " + output + " will be assembled", Msg.LogLevels.Verbose);
				return false;
			}
			lines[l] = fields[0] + "\t" + state.Ticks + "\t" + state.Size + "\t" + path;
			refresh = true;
		}
		if (refresh && !Files.WriteTextFile(recordFile, string.Join("\n", lines)))
			Msg.PrintWarning("nasm: record not refreshed: " + recordFile + " (" + Files.LastError.Message + ")", Msg.LogLevels.Verbose);
		return true;
	}

	/// <summary>
	/// Writes the record of an object: the header, the hash of its command line, and one line per input
	/// with its content hash, date, size and path. An input written while nasm ran is recorded as changed.
	/// </summary>
	private void Record(string recordFile, string command, List<string> inputs, DateTime from, DateTime to) {
		List<string> lines = new List<string> { RecordHeader, "command " + Hash(Encoding.UTF8.GetBytes(CommandKey(command) + EnvironmentKey())) };
		foreach (string i in inputs.Distinct(StringComparer.OrdinalIgnoreCase)) {
			string path = Path.IsPathRooted(i) ? i : Path.GetFullPath(i);
			FileState? state = StateOf(path);
			if (state == null)
				continue;
			if (state.Ticks > from.Ticks && state.Ticks <= to.Ticks) {
				lines.Add(ChangedWhileBuilding + "\t0\t-1\t" + path);
				continue;
			}
			lines.Add(HashOf(path, state) + "\t" + state.Ticks + "\t" + state.Size + "\t" + path);
		}
		if (!Files.WriteTextFile(recordFile, string.Join("\n", lines) + "\n"))
			Msg.PrintWarning("nasm: record not written: " + recordFile + " (" + Files.LastError.Message + ")", Msg.LogLevels.Verbose);
	}

	/// <summary>Removes the record of an object that failed, so the next call assembles it again.</summary>
	private static void DeleteRecord(string recordFile) {
		if (Files.Exists(recordFile))
			Files.Delete(recordFile);
	}

	/// <summary>What is known of an input during one verb call.</summary>
	private class FileState {
		public long Ticks;
		public long Size;
		public string? Hash;
	}

	/// <summary>The states of the inputs seen during the current verb call. Cleared by every verb.</summary>
	private readonly Dictionary<string, FileState?> states = new Dictionary<string, FileState?>(StringComparer.OrdinalIgnoreCase);

	/// <summary>The state of a file, null when it is missing.</summary>
	private FileState? StateOf(string path) {
		if (states.TryGetValue(path, out FileState? known))
			return known;
		FileState? state = null;
		FileInfo fi = new FileInfo(path);
		if (fi.Exists)
			state = new FileState { Ticks = fi.LastWriteTimeUtc.Ticks, Size = fi.Length };
		states[path] = state;
		return state;
	}

	/// <summary>The content hash of a file, read once per verb call.</summary>
	private string HashOf(string path, FileState state) {
		if (state.Hash == null) {
			using (FileStream s = File.OpenRead(path)) {
				state.Hash = Convert.ToHexString(SHA256.HashData(s));
			}
		}
		return state.Hash;
	}

	private static string Hash(byte[] data) {
		return Convert.ToHexString(SHA256.HashData(data));
	}

	/// <summary>
	/// Parses a dependency file in the make syntax nasm writes: a backslash before a newline continues
	/// the line, "\ " is a space inside a path, "$$" a dollar, "\#" a hash, any other backslash a
	/// directory separator of a Windows path; the target ends at the first ":" token.
	/// </summary>
	internal static List<string> ParseDepFile(string text) {
		List<string> tokens = new List<string>();
		StringBuilder token = new StringBuilder();
		int i = 0;
		while (i < text.Length) {
			char c = text[i];
			if (c == '\\' && i + 1 < text.Length) {
				char n = text[i + 1];
				if (n == '\r' || n == '\n') {
					i += 2;
					if (n == '\r' && i < text.Length && text[i] == '\n')
						i++;
					Flush(tokens, token);
					continue;
				}
				if (n == ' ' || n == '#') {
					token.Append(n);
					i += 2;
					continue;
				}
				token.Append(c);
				i++;
				continue;
			}
			if (c == '$' && i + 1 < text.Length && text[i + 1] == '$') {
				token.Append('$');
				i += 2;
				continue;
			}
			if (c == ' ' || c == '\t' || c == '\r' || c == '\n') {
				Flush(tokens, token);
				i++;
				continue;
			}
			token.Append(c);
			i++;
		}
		Flush(tokens, token);
		int start = 0;
		for (int t = 0; t < tokens.Count; t++) {
			string tk = tokens[t];
			if (tk == ":" || (tk.EndsWith(":") && !(tk.Length == 2 && char.IsLetter(tk[0])))) {
				start = t + 1;
				break;
			}
		}
		return tokens.Skip(start).ToList();
	}

	private static void Flush(List<string> tokens, StringBuilder token) {
		if (token.Length > 0) {
			tokens.Add(token.ToString());
			token.Clear();
		}
	}
}
