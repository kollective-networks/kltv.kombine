/*---------------------------------------------------------------------------------------------------------

	Kombine Child Scripts Example: a child run quietly (KombineCapture)

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

// Remember, this is just used for intellisense, nothing else
#r "../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// Prints a line, a task line and a progress line, and succeeds.
/// </summary>
int ok(string[] args){
	Msg.Print("child says ok");
	Msg.PrintTask("work: ");
	Msg.PrintTaskSuccess("done");
	Progress.Default.Start("progress");
	Progress.Default.Report(0.5);
	Progress.Default.Finish("finished");
	return 0;
}

/// <summary>
/// Prints a line and returns 3, without any error.
/// </summary>
int fails(string[] args){
	Msg.Print("child says failing");
	return 3;
}

/// <summary>
/// Aborts with a reason.
/// </summary>
int abort(string[] args){
	Msg.PrintAndAbort("child gives up");
	return 0;
}

/// <summary>
/// Runs the action ok of this same script quietly, and prints only whether it succeeded.
/// </summary>
int nest(string[] args){
	KombineRun inner = KombineCapture("quiet.csx", "ok");
	Msg.Print("inner " + (inner.Succeeded ? "ok" : "failed"));
	return 0;
}
