/*---------------------------------------------------------------------------------------------------------

	Kombine Clang Extension Example: child script

	(C)Kollective Networks 2026

	Run by mkb.ext.clang.csx with the sandbox (.tmp.clang) as the working folder: the sources it
	compiles (src/), the objects (obj/) and the compile database are the sandbox's.

---------------------------------------------------------------------------------------------------------*/

#load "extensions/clang.csx"

// Remember, this is just used for intellisense, nothing else
#r "../../../../out/bin/win-x64/debug/mkb.dll"
using Kltv.Kombine.Api;
using Kltv.Kombine.Types;
using static Kltv.Kombine.Api.Statics;
using static Kltv.Kombine.Api.Tool;

/// <summary>
/// Group 4: compiles the error unit with the abort in effect. The script aborts, and its caller
/// reads the reason in Engine.LastError.
/// </summary>
int abort(string[] args){
	string obj = new Clang().Options.ObjectExtension;
	Clang clang = new Clang();
	clang.Options.Output = ClangOutput.Silent;
	clang.Options.IncludeDirs = new KList { "inc", "inc dir" };
	clang.Compile(new KList { "src/a.c", "src/bad.c", "src/c.c" }, new KList { "obj/child_a" + obj, "obj/child_bad" + obj, "obj/child_c" + obj }, true);
	return 0;
}

/// <summary>
/// Group 7: compiles three units with the defaults of the parent, into the parent's compile database.
/// </summary>
int compile(string[] args){
	string obj = new Clang().Options.ObjectExtension;
	Clang clang = new Clang();
	clang.OpenCompileCommands("compile_commands.json");
	ToolResult r = clang.Compile(new KList { "src/a.c", "src/c.c", "src/main2.c" }, new KList { "obj/child_a" + obj, "obj/child_c" + obj, "obj/child_main2" + obj }, false, true);
	return r.Status == ToolStatus.Failed ? 1 : 0;
}

/// <summary>
/// The defines of the defaults this script sees, joined by commas.
/// </summary>
string Defines(){
	string s = "";
	foreach (KValue d in new Clang().Options.Defines)
		s += (s.Length > 0 ? "," : "") + (string)d;
	return s;
}

/// <summary>
/// Group 7: adds a define to its own defaults, registers what it sees, and runs this script again
/// with report, which registers what its own child sees.
/// </summary>
int layer(string[] args){
	Clang clang = new Clang();
	clang.Options.Defines.Add("FROM_CHILD=1");
	clang.Options.SetAsDefault();
	Share.Register("stack", "child", Defines());
	return Kombine(CurrentScriptFolder + "/child.csx", "report", null, false, false);
}

/// <summary>
/// Group 7: registers the defines its defaults hold.
/// </summary>
int report(string[] args){
	Share.Register("stack", "grandchild", Defines());
	return 0;
}

/// <summary>
/// Group 7: changes its copy of the defaults in place; the parent's must not change.
/// </summary>
int mutate(string[] args){
	((Clang.ClangOptions)Clang.ClangOptions.SharedDefaults()!).Defines.Add("MUTATED=1");
	return 0;
}

/// <summary>
/// Group 7: sets its own defaults and aborts; the parent's must not change.
/// </summary>
int fail(string[] args){
	Clang clang = new Clang();
	clang.Options.Defines.Add("FAILED_CHILD=1");
	clang.Options.SetAsDefault();
	Msg.PrintAndAbort("the child fails after setting its own defaults");
	return 0;
}
