/*---------------------------------------------------------------------------------------------------------

	Kombine Child Scripts Example: a child that does not compile

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

// Remember, this is just used for intellisense, nothing else
#r "../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// DOES NOT COMPILE ON PURPOSE: mkb.child.csx runs it to verify how a compile failure of a child
/// reaches its caller (error CS0103, the name 'undefined_symbol' does not exist).
/// </summary>
int broken(string[] args){
	return undefined_symbol;
}
