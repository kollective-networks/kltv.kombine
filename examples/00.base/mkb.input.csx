/*---------------------------------------------------------------------------------------------------------

	Kombine Base Standard Input Tests

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

// Remember, this is just used for intellisense, nothing else
#r "../../out/bin/win-x64/debug/mkb.dll"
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

/// <summary>
/// Verifies the standard input of the programs a script launches: a program never waits on an input
/// nobody writes, and a script can feed or drive the input of any program, sync or async. The programs
/// are child mkb scripts that read their input, so the test runs the same on every platform.
/// </summary>
/// <param name="args"></param>
/// <returns>0 if every check holds, 1 otherwise.</returns>
int test(string[] args){
	Msg.Print("----------------------------------------------------------");
	Msg.BeginIndent();
	Msg.Print("-Testing the standard input of launched programs");
	Msg.BeginIndent();

	mkbBinary = CurrentToolFolder + (Host.IsWindows() ? "/mkb.exe" : "/mkb");
	sandbox = CurrentWorkingFolder + "/.tmp.input";
	if (Folders.Exists(sandbox))
		Folders.Delete(sandbox, true);
	Folders.Create(sandbox);
	// Reads to the end of its input and says how much it read
	Files.WriteTextFile(sandbox + "/readall.csx", "int readall(string[] args){ string s = System.Console.In.ReadToEnd(); System.Console.WriteLine(\"read \" + s.Length); return 0; }");
	// Echoes every line read, between brackets, and returns how many
	Files.WriteTextFile(sandbox + "/lines.csx", "int lines(string[] args){ string? l; int n = 0; while ((l = System.Console.ReadLine()) != null) { System.Console.WriteLine(\"got [\" + l + \"]\"); n++; } return n; }");
	// Succeeds only when the first line read is x
	Files.WriteTextFile(sandbox + "/expect.csx", "int expect(string[] args){ return System.Console.ReadLine() == \"x\" ? 0 : 3; }");
	// Asks two questions, echoes each answer, then reads to the end
	Files.WriteTextFile(sandbox + "/dialog.csx", string.Join("\n", new[] {
		"int dialog(string[] args){",
		"\tSystem.Console.WriteLine(\"name?\");",
		"\tstring? name = System.Console.ReadLine();",
		"\tSystem.Console.WriteLine(\"hello [\" + name + \"]\");",
		"\tSystem.Console.WriteLine(\"again?\");",
		"\tstring? again = System.Console.ReadLine();",
		"\tSystem.Console.WriteLine(\"bye [\" + again + \"]\");",
		"\tSystem.Console.WriteLine(\"end \" + System.Console.In.ReadToEnd().Length);",
		"\treturn 0;",
		"}",
	}));

	Msg.Print("Tool    : " + Path.GetFullPath(mkbBinary));
	Msg.Print("Sandbox : " + Path.GetFullPath(sandbox));
	Msg.RawPrint(Environment.NewLine);

	var checks = new List<(string Name, Func<(bool, string, ToolResult?)> Run)> {
		("Input given none: the program reads its end, no wait", NoInput),
		("Kept open with nobody to drive it: closed as well", KeptOpenNoDriver),
		("One shot input: the lines as written, no BOM", OneShot),
		("Exec with input", ExecInput),
		("Input driven from the output", Driven),
		("Concurrent commands: each answered on its own input", Concurrent),
		("A driver that throws: input closed, no wait", DriverThrows),
	};

	int passed = 0;
	int failed = 0;
	for (int i = 0; i < checks.Count; i++){
		var c = checks[i];
		string title = $"[{i + 1:00}/{checks.Count:00}] {c.Name}";
		Msg.Print(title);
		Msg.BeginIndent();
		TestGroup(title);
		(bool ok, string detail, ToolResult? result) = c.Run();
		Msg.PrintTask($"{detail,-40}");
		if (ok){
			Msg.PrintTaskSuccess("OK");
			passed++;
		} else {
			Msg.PrintTaskError("FAILED");
			failed++;
			if (result != null)
				PrintChildOutput(result);
		}
		TestResult(ok ? "OK" : "FAILED", detail);
		Msg.EndIndent();
		Msg.RawPrint(Environment.NewLine);
	}

	Folders.Delete(sandbox, true);

	TestSummary(passed, failed, 0, "input checks verified");

	Msg.EndIndent();
	Msg.EndIndent();
	Msg.Print("----------------------------------------------------------");
	Msg.Print("");
	if (failed != 0){
		Msg.PrintError($"Standard input tests failed: {failed} of {checks.Count}");
		return 1;
	}
	return 0;
}

string mkbBinary = string.Empty;
string sandbox = string.Empty;

/// <summary>
/// The arguments that run one of the child scripts.
/// </summary>
string[] Child(string name){
	return new[] { "-kfile:" + sandbox + "/" + name + ".csx", name };
}

/// <summary>
/// A tool for the checks: output kept, not shown, and a time limit so a program left waiting fails the
/// check instead of stopping the test.
/// </summary>
Tool NewTool(){
	Tool tool = new Tool("input");
	tool.CaptureOutput = false;
	tool.Timeout = 60000;
	return tool;
}

/// <summary>
/// True when the standard output of a result holds every text given.
/// </summary>
bool Holds(ToolResult r, params string[] texts){
	string all = string.Join("\n", r.Stdout);
	return texts.All(t => all.Contains(t));
}

(bool, string, ToolResult?) NoInput(){
	ToolResult r = NewTool().CommandSync(mkbBinary, Child("readall"), null);
	return (r.ExitCode == 0 && Holds(r, "read 0"), "exitcode " + r.ExitCode, r);
}

(bool, string, ToolResult?) KeptOpenNoDriver(){
	Tool tool = NewTool();
	tool.KeepInputOpen = true;
	ToolResult r = tool.CommandSync(mkbBinary, Child("readall"), null);
	return (r.ExitCode == 0 && Holds(r, "read 0"), "exitcode " + r.ExitCode, r);
}

(bool, string, ToolResult?) OneShot(){
	Tool tool = NewTool();
	tool.Input = "alpha\nbeta\n";
	// The program returns the number of lines it read
	tool.ExpectedExitCode = 2;
	ToolResult r = tool.CommandSync(mkbBinary, Child("lines"), null);
	// A BOM would reach the program in front of the first line
	return (r.ExitCode == 2 && Holds(r, "got [alpha]", "got [beta]"), "lines read " + r.ExitCode, r);
}

(bool, string, ToolResult?) ExecInput(){
	int code = Exec(mkbBinary, Child("expect"), false, input: "x\n");
	return (code == 0, "exitcode " + code, null);
}

(bool, string, ToolResult?) Driven(){
	Tool tool = NewTool();
	tool.KeepInputOpen = true;
	tool.OnOutput = (string text, bool error, ToolInput input) => {
		string line = text.Trim();
		if (line == "name?")
			input.WriteLine("kombine");
		if (line == "again?"){
			input.WriteLine("again");
			input.Close();
		}
	};
	ToolResult r = tool.CommandSync(mkbBinary, Child("dialog"), null);
	return (r.ExitCode == 0 && Holds(r, "hello [kombine]", "bye [again]", "end 0"), "exitcode " + r.ExitCode, r);
}

(bool, string, ToolResult?) Concurrent(){
	Tool tool = NewTool();
	tool.ConcurrentCommands = 3;
	tool.KeepInputOpen = true;
	// Every command answers with its own id
	tool.OnOutput = (string text, bool error, ToolInput input) => {
		string line = text.Trim();
		if (line == "name?")
			input.WriteLine((string)input.Id!);
		if (line == "again?"){
			input.WriteLine((string)input.Id!);
			input.Close();
		}
	};
	Dictionary<string, ToolResult> results = new Dictionary<string, ToolResult>();
	string[] ids = { "one", "two", "three" };
	string args = string.Join(" ", Child("dialog").Select(a => a.Contains(' ') ? "\"" + a + "\"" : a));
	foreach (string id in ids)
		tool.QueueCommand(mkbBinary, args, id, (ref ToolResult r) => { lock (results) { results[(string)r.Id!] = r; } });
	ToolResult all = tool.ExecuteCommands(true);
	int answered = ids.Count(id => results.ContainsKey(id) && Holds(results[id], "hello [" + id + "]", "bye [" + id + "]"));
	return (all.Status != ToolStatus.Failed && answered == ids.Length, answered + " of " + ids.Length + " answered", all);
}

(bool, string, ToolResult?) DriverThrows(){
	Tool tool = NewTool();
	tool.KeepInputOpen = true;
	tool.OnOutput = (string text, bool error, ToolInput input) => {
		if (text.Trim() == "name?")
			throw new InvalidOperationException("driver failed on purpose");
	};
	ToolResult r = tool.CommandSync(mkbBinary, Child("dialog"), null);
	// The input closed by the failure: every read gets its end
	return (r.ExitCode == 0 && Holds(r, "hello []", "bye []", "end 0"), "exitcode " + r.ExitCode, r);
}

/// <summary>
/// Prints the captured output of a failed check, so the reason is visible without polluting the passing ones.
/// </summary>
/// <param name="result">Result of the child tool execution.</param>
void PrintChildOutput(ToolResult result){
	const int maxLines = 10;
	List<string> lines = new List<string>();
	foreach (string line in result.Stdout.Concat(result.Stderr)) {
		string clean = line.TrimEnd('\r', '\n');
		if (!string.IsNullOrWhiteSpace(clean))
			lines.Add(clean);
	}
	if (lines.Count == 0)
		return;
	Msg.Print("output   :");
	Msg.BeginIndent();
	for (int i = 0; i < lines.Count && i < maxLines; i++)
		Msg.Print("| " + lines[i]);
	if (lines.Count > maxLines)
		Msg.Print($"| ... ({lines.Count - maxLines} more lines)");
	Msg.EndIndent();
}
