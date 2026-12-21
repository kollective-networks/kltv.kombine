#load "shared.csx"
// Group 6: loads b/shared.csx, the other copy of the module
int run(string[] args) {
	Msg.Print("usedup=" + Which());
	return Which() == "b" ? 0 : 1;
}
