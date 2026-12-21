#load "a/shared.csx"
// Group 6: loads a/shared.csx and runs b/usedup.csx, which loads b/shared.csx
int run(string[] args) {
	Msg.Print("dup=" + Which());
	return Kombine("b/usedup.csx", "run", args);
}
