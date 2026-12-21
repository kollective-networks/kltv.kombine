/*---------------------------------------------------------------------------------------------------------

	Kombine Bin2cpp Extension Example: child script

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

#load "extensions/bin2cpp.csx"

// Remember, this is just used for intellisense, nothing else
#r "../../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// Generates from an input that does not exist, with the abort in effect: the script aborts and its
/// caller reads the reason (NotFound) in Engine.LastError.
/// </summary>
int abort(string[] args){
	Bin2cpp c = new Bin2cpp();
	c.Output = Bin2cpp.OutputMode.Silent;
	c.Generate(new KList { "in/nope.bin" }, new KList { "gen/nope.cpp" });
	return 0;
}
