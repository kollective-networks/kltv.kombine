/*---------------------------------------------------------------------------------------------------------

	Kombine NASM Extension Example: child script

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

#load "extensions/nasm.csx"

// Remember, this is just used for intellisense, nothing else
#r "../../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// Assembles bad.asm, which fails on purpose, with the abort in effect: the script aborts and its
/// caller reads the reason (the first error line) in Engine.LastError.
/// </summary>
int abort(string[] args){
	Nasm nasm = new Nasm();
	nasm.Options.Output = NasmOutput.Silent;
	nasm.Options.IncludeDirs = new KList { CurrentScriptFolder + "/../inc" };
	nasm.Assemble(new KList { CurrentScriptFolder + "/../asm/bad.asm" }, new KList { CurrentScriptFolder + "/../.tmp.nasm/child/bad" + nasm.Options.ObjectExtension });
	return 0;
}
