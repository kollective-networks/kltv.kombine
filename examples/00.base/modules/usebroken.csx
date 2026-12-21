#load "broken.csx"
// Group 3: loads the module that does not compile; leaves a mark if it ever runs
int run(string[] args) {
	Files.WriteTextFile(CurrentScriptFolder + "/usebroken.ran", "ran");
	return 0;
}
