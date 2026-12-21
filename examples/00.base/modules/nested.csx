#load "outer.csx"
// Group 5: loads outer.csx, which loads counter.csx, and prints the order of their initializers

int order(string[] args) {
	Msg.Print("order=" + string.Join(",", Seen) + " name=" + OuterName());
	return 0;
}
