#load "counter.csx"
#load "helper.csx"
// First child of the runner: records itself in the module and bumps its own helper counter

int once(string[] args) {
	new Widget("child1");
	return 0;
}

int merge(string[] args) {
	Bump();
	return Bump();
}
