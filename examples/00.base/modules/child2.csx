#load "counter.csx"
#load "helper.csx"
// Second child of the runner: sees what the first one recorded in the module

int once(string[] args) {
	new Widget("child2");
	// The static set by child1 is visible here: the same type, the same assembly
	return Seen.Contains("child1") ? 0 : 1;
}

int merge(string[] args) {
	return Bump();
}
