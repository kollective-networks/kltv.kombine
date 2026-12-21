/*---------------------------------------------------------------------------------------------------------

	Kombine Files, Folders and Compression Example: a check that stops the script

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

// Remember, this is just used for intellisense, nothing else
#r "../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;

/// <summary>
/// Checks the file given against a hash it cannot have, with ExitIfError: the script must abort
/// there, with the reason, and never reach the return.
/// </summary>
/// <param name="args">The file to check.</param>
/// <returns>0 only if the check did not stop the script, which the caller counts as a failure.</returns>
int mismatch(string[] args){
	Files.Verify(args[0], new string('0', 64), ExitIfError: true);
	return 0;
}
