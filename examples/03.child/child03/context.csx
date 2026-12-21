// An inactive load must not trigger the module's deliberately impossible version check.
#if false
#load "../../00.base/modules/future.csx"
#endif
using Kltv.Kombine.Api;
using static Kltv.Kombine.Api.Statics;

int move(string[] args) {
	return Folders.SetCurrentFolder("..") ? 0 : 1;
}

int arguments(string[] args) {
	return args.Length == 4 && args[0] == "one\ttwo" && args[1] == "three"
		&& args[2] == "space here\\" && args[3] == "a\"b" ? 0 : 1;
}

int callback(string[] args) {
	string engine = CurrentToolFolder + (Host.IsWindows() ? "/mkb.exe" : "/mkb");
	var queue = new Tool();
	int nested = -1;
	queue.QueueCommand(engine, "-ko:silent kversion", null, (ref Tool.ToolResult result) => {
		nested = Exec(engine, new[] { "-ko:silent", "kversion" });
	});
	queue.ExecuteCommands();
	return nested;
}
