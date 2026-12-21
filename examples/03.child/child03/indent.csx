/*---------------------------------------------------------------------------------------------------------

	Kombine Child Scripts Example: indentation of a child

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

// Remember, this is just used for intellisense, nothing else
#r "../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// Prints the depth it runs at, which the parent reads through Msg.OnMessage.
/// </summary>
int show(string[] args){
	Msg.Print("depth " + Msg.Indent);
	return 0;
}

/// <summary>
/// Opens two levels and never closes them: the parent must get its own depth back.
/// </summary>
int open(string[] args){
	Msg.BeginIndent();
	Msg.BeginIndent();
	return 0;
}

/// <summary>
/// Aborts inside an indented block.
/// </summary>
int abort(string[] args){
	Msg.BeginIndent();
	Msg.PrintAndAbort("gives up inside an indented block", Msg.LogLevels.Verbose);
	return 0;
}

/// <summary>
/// Throws inside an indented block.
/// </summary>
int throws(string[] args){
	Msg.BeginIndent();
	throw new System.InvalidOperationException("thrown inside an indented block");
}

/// <summary>
/// Narrows the width to 2 spaces a level and prints one level deeper: a capture keeps those 2 spaces.
/// </summary>
int narrow(string[] args){
	Msg.IndentWidth = 2;
	Msg.BeginIndent();
	Msg.Print("narrow");
	return 0;
}

/// <summary>
/// Turns the automatic level off and narrows the width for itself and its children, prints its
/// depth, and runs show: its child prints at the same depth.
/// </summary>
int settings(string[] args){
	Msg.IndentChildren = false;
	Msg.IndentWidth = 2;
	Msg.Print("depth " + Msg.Indent);
	Kombine("indent.csx", "show");
	return 0;
}
