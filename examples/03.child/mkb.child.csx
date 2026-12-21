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
	Banner("[1/7] Export a value and share an object");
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
	Banner("[2/7] Child script child01 (runs its own child subchild01)");
	int code = Kombine("child01/child01.csx", "test", args, false);
	Check("child01 returned", code.ToString(), "0");
	EndBanner();

	//
	// What the parent sees once the child finished: registry values are run wide, exports are not
	//
	Banner("[3/7] Parent state after child01");
	KValue regvalue = Share.Registry("myreg", "mykey");
	Verify("Registry myreg/mykey", Tail(regvalue, 3), Unix(regvalue).TrimEnd('/').EndsWith("/child01/includes"), "a path ending in /child01/includes");
	Check("Import another", Quote(KValue.Import("another", "not visible")), "\"not visible\"");
	Check("shared object Name", obj.Name, "myname");
	EndBanner();

	//
	// Second child: a sibling of the first one. It receives the parent exports and the registry,
	// but not the values exported by its sibling.
	//
	Banner("[4/7] Child script child02 (sibling of child01)");
	code = Kombine("child02/child02.csx", "test", args, false);
	Check("child02 returned", code.ToString(), "0");
	EndBanner();

	//
	// Tools: direct execution and through the system shell. The tool itself is used in silent mode,
	// so the checks do not depend on any other program being installed.
	//
	Banner("[5/7] Tool execution");
	string mkb = CurrentToolFolder + (Host.IsWindows() ? "/mkb.exe" : "/mkb");
	Check("Exec kversion", Exec(mkb, new string[] { "-ko:silent", "kversion" }).ToString(), "0");
	Check("Exec missing script", Exec(mkb, new string[] { "-ko:silent", "-kfile:missing.csx", "any" }).ToString(), "1");
	Check("Shell kversion", Shell(mkb, "-ko:silent kversion").ToString(), "0");
	EndBanner();

	//
	// A child that does not compile. With the default Kombine() the caller aborts, and the compiler
	// errors are printed under the abort line at normal level, not only the first line of the reason.
	// With exitonerror false nothing is printed: the caller reads the reason in Engine.LastError.
	//
	Banner("[6/7] A child that does not compile");
	string sandbox = CurrentWorkingFolder + "/.tmp.child";
	System.IO.Directory.CreateDirectory(sandbox);
	string broken = sandbox + "/broken.csx";
	System.IO.File.WriteAllText(broken, "int broken(string[] args){\n\treturn undefined_symbol;\n}\n");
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
	System.IO.Directory.Delete(sandbox, true);
	EndBanner();

	//
	// Quiet runs: KombineCapture keeps what the child prints instead of showing it, and returns it
	// with the exit code and the error. It never aborts the caller. The console is watched to verify
	// that nothing reaches it while the children run.
	//
	Banner("[7/7] Quiet child runs (KombineCapture)");
	System.IO.Directory.CreateDirectory(sandbox);
	string quiet = sandbox + "/quiet.csx";
	System.IO.File.WriteAllText(quiet, string.Join("\n", new string[] {
		"int ok(string[] args){",
		"	Msg.Print(\"child says ok\");",
		"	Msg.PrintTask(\"work: \");",
		"	Msg.PrintTaskSuccess(\"done\");",
		"	Progress.Default.Start(\"progress\");",
		"	Progress.Default.Report(0.5);",
		"	Progress.Default.Finish(\"finished\");",
		"	return 0;",
		"}",
		"int fails(string[] args){",
		"	Msg.Print(\"child says failing\");",
		"	return 3;",
		"}",
		"int abort(string[] args){",
		"	Msg.PrintAndAbort(\"child gives up\");",
		"	return 0;",
		"}",
		"int nest(string[] args){",
		"	KombineRun inner = KombineCapture(\"quiet.csx\", \"ok\");",
		"	Msg.Print(\"inner \" + (inner.Succeeded ? \"ok\" : \"failed\"));",
		"	return 0;",
		"}",
		""
	}));
	System.IO.File.WriteAllText(broken, "int broken(string[] args){\n\treturn undefined_symbol;\n}\n");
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
	System.IO.Directory.Delete(sandbox, true);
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
