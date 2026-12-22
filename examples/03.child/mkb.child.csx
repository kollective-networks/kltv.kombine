/*---------------------------------------------------------------------------------------------------------

	Kombine Child Scripts Example

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

// Report helpers shared with the child scripts
#load "mkb.child.checks.csx"

// Remember, this is just used for intellisense, nothing else
#r "../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

// Every script is compiled on its own, so this class is a different type in each one of them.
// That is why the children recover the shared object with Cast<TestObject>(), which copies
// the matching properties into an instance of their own type.
class TestObject{
	public string Name {get;set;} = string.Empty;
	public KValue Value {get;set;} = string.Empty;
	public KList List {get;set;} = new KList();
}

class Uncopyable : ICloneable {
	public object Clone() => throw new InvalidOperationException("clone failed");
}

// A scoped object must copy itself: every child script receives its own copy
class ScopedObject : ICloneable{
	public string Name {get;set;} = string.Empty;
	public object Clone(){ return new ScopedObject { Name = Name }; }
}

/// <summary>
/// Exercises the child script API: values exported to the environment, objects shared between
/// scripts, the run wide registry, nested child scripts and tool execution. Every child verifies
/// what it receives and returns its number of failed checks, which is verified here as well.
/// </summary>
/// <param name="args"></param>
/// <returns>0 if every check passed, 1 otherwise.</returns>
int test(string[] args){
	Msg.Print("----------------------------------------------------------");
	Msg.BeginIndent();
	Msg.Print("-Testing child scripts");
	Msg.BeginIndent();

	//
	// Values and objects to be shared with the children
	//
	Banner("[1/8] Export a value and share an object");
	// Exported values go to the script environment, inherited by the children (and by executed tools)
	KValue myvar = "my value";
	myvar.Export("myvar");
	Check("Export myvar", Quote(KValue.Import("myvar", "not exported")), "\"my value\"");
	// Shared objects are stored by name, only once
	TestObject obj = new TestObject();
	obj.Name = "myname";
	obj.Value = "myvalue";
	obj.List.Add("item1");
	Check("Share.Set myobj", Show(Share.Set("myobj", obj)), "true");
	Check("Share.Set again", Show(Share.Set("myobj", obj)), "false");
	Check("Share.Get myobj", Show(object.ReferenceEquals(Share.Get("myobj"), obj)), "true");
	// Scoped objects are replaced in this script and copied for every child; they must be ICloneable
	Check("Share.SetScoped not cloneable", Show(Share.SetScoped("myscoped", obj)) + ", " + Share.LastError.Code, "false, InvalidArgument");
	ScopedObject first = new ScopedObject { Name = "first" };
	ScopedObject second = new ScopedObject { Name = "second" };
	Check("Share.SetScoped myscoped", Show(Share.SetScoped("myscoped", first)), "true");
	Check("Share.SetScoped replaces", Show(Share.SetScoped("myscoped", second)) + ", " + Show(object.ReferenceEquals(Share.Get("myscoped"), second)), "true, true");
	EndBanner();

	//
	// First child: imports the value and the object, exports a value for its own child, runs it
	// and registers a run wide value. Its output is indented below.
	//
	Banner("[2/8] Child script child01 (runs its own child subchild01)");
	int code = Kombine("child01/child01.csx", "test", args, false);
	Check("child01 returned", code.ToString(), "0");
	EndBanner();

	//
	// What the parent sees once the child finished: registry values are run wide, exports are not
	//
	Banner("[3/8] Parent state after child01");
	KValue regvalue = Share.Registry("myreg", "mykey");
	Verify("Registry myreg/mykey", Tail(regvalue, 3), Unix(regvalue).TrimEnd('/').EndsWith("/child01/includes"), "a path ending in /child01/includes");
	Check("Import another", Quote(KValue.Import("another", "not visible")), "\"not visible\"");
	Check("shared object Name", obj.Name, "myname");
	EndBanner();

	//
	// Second child: a sibling of the first one. It receives the parent exports and the registry,
	// but not the values exported by its sibling.
	//
	Banner("[4/8] Child script child02 (sibling of child01)");
	code = Kombine("child02/child02.csx", "test", args, false);
	Check("child02 returned", code.ToString(), "0");
	EndBanner();

	//
	// Tools: direct execution and through the system shell. The tool itself is used in silent mode,
	// so the checks do not depend on any other program being installed.
	//
	Banner("[5/8] Tool execution");
	string mkb = CurrentToolFolder + (Host.IsWindows() ? "/mkb.exe" : "/mkb");
	Check("Exec kversion", Exec(mkb, new string[] { "-ko:silent", "kversion" }).ToString(), "0");
	Check("Exec missing script", Exec(mkb, new string[] { "-ko:silent", "-kfile:missing.csx", "any" }).ToString(), "1");
	Check("Shell kversion", Shell(mkb, "-ko:silent kversion").ToString(), "0");
	var bounded = new Tool { Timeout = 20000 };
	string fixture = "-kfile:child03/context.csx";
	Check("argument boundaries", bounded.CommandSync(mkb, new[] { fixture, "arguments", "one\ttwo", "three", "space here\\", "a\"b" }).ExitCode.ToString(), "0");
	Check("nested callback command", bounded.CommandSync(mkb, new[] { fixture, "callback" }).ExitCode.ToString(), "0");
	Check("cancellation drains callbacks before reuse", bounded.CommandSync(mkb, new[] { fixture, "cancel" }).ExitCode.ToString(), "0");
	Env.Set("KMB_REMOVE_BEFORE_LAUNCH", "original");
	Check("tool does not inherit removed values", bounded.CommandSync(mkb, new[] { fixture, "remove" }).ExitCode.ToString(), "0");
	Env.Remove("KMB_REMOVE_BEFORE_LAUNCH");
	Share.SetScoped("bad-copy", new Uncopyable());
	var refused = KombineCapture("child03/context.csx", "move");
	Check("scoped clone failure stops child", Show(!refused.Succeeded && refused.Error.Message.Contains("bad-copy")), "true");
	Share.SetScoped("bad-copy", new ScopedObject());
	string caller = Folders.GetCurrentFolder();
	Check("child pushes another folder", KombineCapture("child03/context.csx", "move").ExitCode.ToString(), "0");
	Check("caller folder restored", Folders.GetCurrentFolder(), caller);
	var missing = KombineCapture("absent/mkb.child.csx", "marker", search: false);
	Check("missing folder cannot run local basename", missing.Error.Code.ToString(), "NotFound");
	Check("negative argument indexes", Args.Get(-1) + EntryArgs.Get(-1), "");
	var keys = new System.Collections.Generic.Dictionary<KList, int> { [new KList { "x" }] = 1 };
	Check("equal list key", Show(keys.ContainsKey(new KList { "x" })), "true");
	EndBanner();

	//
	// A child that does not compile. With the default Kombine() the caller aborts, and the compiler
	// errors are printed under the abort line at normal level, not only the first line of the reason.
	// With exitonerror false nothing is printed: the caller reads the reason in Engine.LastError.
	//
	Banner("[6/8] A child that does not compile");
	string broken = "child03/broken.csx";
	System.Collections.Generic.List<string> printed = new System.Collections.Generic.List<string>();
	Msg.OnMessage = (level, kind, module, message, indent) => {
		if (level == Msg.LogLevels.Normal && kind == Msg.MessageKind.Error)
			printed.Add(message);
	};
	bool aborted = false;
	try {
		Kombine(broken, "broken", null);
	} catch (Exception) {
		aborted = true;
	}
	Msg.OnMessage = null;
	string all = string.Join("\n", printed);
	Check("default Kombine() aborts the caller", Show(aborted), "true");
	Check("abort line names the child", Show(all.Contains("Script execution returned error") && all.Contains("broken.csx")), "true");
	Check("compiler error printed", Show(all.Contains("CS0103")), "true");
	printed.Clear();
	Msg.OnMessage = (level, kind, module, message, indent) => {
		if (level == Msg.LogLevels.Normal && kind == Msg.MessageKind.Error)
			printed.Add(message);
	};
	code = Kombine(broken, "broken", null, false);
	Msg.OnMessage = null;
	Check("exitonerror false: code, printed, reason", code + ", " + printed.Count + ", " + Show(Engine.LastError.Message.Contains("CS0103")), "1, 0, true");
	EndBanner();

	//
	// Quiet runs: KombineCapture keeps what the child prints instead of showing it, and returns it
	// with the exit code and the error. It never aborts the caller. The console is watched to verify
	// that nothing reaches it while the children run.
	//
	Banner("[7/8] Quiet child runs (KombineCapture)");
	string quiet = "child03/quiet.csx";
	System.IO.TextWriter console = Console.Out;
	System.IO.StringWriter screen = new System.IO.StringWriter();
	KombineRun okRun, failRun, abortRun, brokenRun, nestRun;
	Console.SetOut(screen);
	try {
		okRun = KombineCapture(quiet, "ok");
		failRun = KombineCapture(quiet, "fails");
		abortRun = KombineCapture(quiet, "abort");
		brokenRun = KombineCapture(broken, "broken");
		nestRun = KombineCapture(quiet, "nest");
	} finally {
		Console.SetOut(console);
	}
	Check("nothing reached the console", Quote(screen.ToString()), "\"\"");
	Check("ok: result", okRun.Succeeded + ", " + okRun.ExitCode + ", " + okRun.Error.Code, "True, 0, None");
	Check("ok: output kept", Show(okRun.Output.Contains("child says ok") && okRun.Output.Contains("work: done")), "true");
	Check("ok: progress kept, not drawn", Show(okRun.Output.Contains("progress: finished")), "true");
	Check("returns 3: result", failRun.Succeeded + ", " + failRun.ExitCode + ", " + failRun.Error.Code + ", " + Show(failRun.Output.Contains("child says failing")), "False, 3, None, true");
	Check("aborts: result", abortRun.Succeeded + ", " + Show(abortRun.Error.Message.StartsWith("Script aborted execution")) + ", " + Show(abortRun.Output.Contains("child gives up")), "False, true, true");
	Check("does not compile: result", brokenRun.Succeeded + ", " + Show(brokenRun.Error.Message.Contains("CS0103")), "False, true");
	Check("nested: each run keeps its own", Show(nestRun.Output.Contains("inner ok")) + ", " + Show(!nestRun.Output.Contains("child says ok")), "true, true");
	screen = new System.IO.StringWriter();
	Console.SetOut(screen);
	try {
		brokenRun.Print();
		okRun.Print();
	} finally {
		Console.SetOut(console);
	}
	string shown = screen.ToString();
	Check("Print: the failure report", Show(shown.Contains("Script execution returned error") && shown.Contains("CS0103")), "true");
	Check("Print: the output", Show(shown.Contains("child says ok") && shown.Contains("progress: finished")), "true");
	EndBanner();

	//
	// Indentation of child scripts. By default a child starts one level deeper than its caller. With
	// Msg.IndentChildren false it starts where the caller left the indentation, so the caller decides.
	// Msg.IndentWidth sets the spaces per level. Whatever a child leaves open or changes (a level it did
	// not close, an abort inside an indented block, the two settings) is given back when it returns.
	//
	Banner("[8/8] Indentation of child scripts");
	string indented = "child03/indent.csx";
	System.Collections.Generic.List<string> depths = new System.Collections.Generic.List<string>();
	Msg.OnMessage = (level, kind, module, message, indent) => {
		if (message.StartsWith("depth "))
			depths.Add(message.Substring(6));
	};
	int start = Msg.Indent;
	Kombine(indented, "show");
	Check("default: the child is one level deeper", string.Join(",", depths), (start + 1).ToString());
	depths.Clear();
	Msg.IndentChildren = false;
	try {
		Kombine(indented, "show");
		Msg.BeginIndent();
		Kombine(indented, "show");
		Msg.EndIndent();
	} finally {
		Msg.IndentChildren = true;
	}
	Check("IndentChildren false: the caller decides", string.Join(",", depths), start + "," + (start + 1));
	depths.Clear();
	Kombine(indented, "settings");
	Check("a child's settings reach its own children", string.Join(",", depths), (start + 1) + "," + (start + 1));
	Check("a child's settings never reach its caller", Show(Msg.IndentChildren) + ", " + Msg.IndentWidth + ", " + Msg.Indent, "true, 4, " + start);
	Kombine(indented, "open");
	Check("a level left open is closed", Msg.Indent.ToString(), start.ToString());
	code = Kombine(indented, "abort", null, false);
	Check("abort inside a level: code, depth", code + ", " + Msg.Indent, "1, " + start);
	code = Kombine(indented, "throws", null, false);
	Check("exception inside a level: code, depth", code + ", " + Msg.Indent, "1, " + start);
	Msg.OnMessage = null;
	KombineRun deeper = KombineCapture(indented, "show");
	Msg.IndentChildren = false;
	KombineRun level = KombineCapture(indented, "show");
	Msg.IndentChildren = true;
	Check("KombineCapture follows the setting", Quote(deeper.Output.TrimEnd()) + " " + Quote(level.Output.TrimEnd()), "\"    depth " + (start + 1) + "\" \"depth " + start + "\"");
	// A child with 2 spaces a level, captured by a caller with 4: two levels deeper, 4 spaces, in
	// Output and in Print(), as the child printed them
	KombineRun narrow = KombineCapture(indented, "narrow");
	Check("captured width: Output", Quote(narrow.Output.TrimEnd('\r', '\n')), "\"    narrow\"");
	screen = new System.IO.StringWriter();
	Console.SetOut(screen);
	try {
		narrow.Print();
	} finally {
		Console.SetOut(console);
	}
	string replayed = Array.Find(screen.ToString().Replace("\r", "").Split('\n'), l => l.TrimStart() == "narrow") ?? "(none)";
	Check("captured width: Print()", Quote(replayed), Quote(new string(' ', start * 4 + 4) + "narrow"));
	screen = new System.IO.StringWriter();
	Console.SetOut(screen);
	try {
		Msg.IndentWidth = 2;
		Msg.Print("two per level");
		Msg.IndentWidth = 0;
		Msg.Print("none");
		Msg.IndentWidth = -3;
		Msg.Print("negative");
	} finally {
		Msg.IndentWidth = 4;
		Console.SetOut(console);
	}
	string[] widths = screen.ToString().Replace("\r", "").Split('\n');
	Check("IndentWidth: spaces per level", Show(widths[0] == new string(' ', start * 2) + "two per level" && widths[1] == "none" && widths[2] == "negative"), "true");
	EndBanner();

	int failedChecks = Summary();
	Msg.EndIndent();
	Msg.EndIndent();
	Msg.Print("----------------------------------------------------------");
	Msg.Print("");
	if (failedChecks != 0){
		Msg.PrintError($"Child scripts tests failed: {failedChecks}");
		return 1;
	}
	return 0;
}

// A missing directory must never fall back to this file.
int marker(string[] args) => 37;
