#load "helper.csx"
// Third child of the runner: loads only the helper, whose counter starts at zero here

int once(string[] args) {
	return Bump() == 1 ? 0 : 1;
}
