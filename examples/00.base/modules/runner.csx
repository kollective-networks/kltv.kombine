#load "counter.csx"
#load "helper.csx"
// The runner of groups 1, 2 and 4: loads the module and the helper and runs the three children
using System.Collections.Generic;

int once(string[] args) {
	int failed = 0;
	new Widget("runner");
	if (Kombine("child1.csx", "once", args) != 0) failed++;
	if (Kombine("child2.csx", "once", args) != 0) failed++;
	if (Kombine("child3.csx", "once", args) != 0) failed++;
	if (Inits != 1) failed++;
	if (string.Join(",", Seen) != "counter-init,runner,child1,child2") failed++;
	Msg.Print("seen=" + string.Join(",", Seen) + " inits=" + Inits, Msg.LogLevels.Verbose);
	return failed;
}

int merge(string[] args) {
	Bump(); Bump(); Bump();
	int a = Kombine("child1.csx", "merge", args, false);
	int b = Kombine("child2.csx", "merge", args, false);
	int mine = Bump();
	Msg.Print("merge=" + mine + "," + a + "," + b, Msg.LogLevels.Verbose);
	return (mine == 4 && a == 2 && b == 1) ? 0 : 1;
}
