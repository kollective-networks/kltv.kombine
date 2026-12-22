// An inactive load must not trigger the module's deliberately impossible version check.
#if false
# load "../../00.base/modules/future.csx"
#pragma kombine requires 99.0
#endif
using Kltv.Kombine.Api;
using static Kltv.Kombine.Api.Statics;

int inherited(string[] args) => Env.Get("KMB_REMOVE_BEFORE_LAUNCH").IsEmpty() ? 0 : 1;

int remove(string[] args) {
	if (!Env.Remove("KMB_REMOVE_BEFORE_LAUNCH"))
		return 2;
	string engine = CurrentToolFolder + (Host.IsWindows() ? "/mkb.exe" : "/mkb");
	return new Tool().CommandSync(engine, new[] { "-kfile:context.csx", "inherited" }).ExitCode;
}

int cancel(string[] args) {
	string engine = CurrentToolFolder + (Host.IsWindows() ? "/mkb.exe" : "/mkb");
	var queue = new Tool();
	bool firstDone = false;
	queue.QueueCommand(engine, "-ko:silent kversion", null, (ref Tool.ToolResult result) => {
		queue.CancelCommands();
		System.Threading.Thread.Sleep(120);
		firstDone = true;
	});
	var cancelled = queue.ExecuteCommands();
	if (!firstDone || cancelled.Status != Tool.ToolStatus.Failed)
		return 1;
	bool secondDone = false;
	queue.QueueCommand(engine, "-ko:silent kversion", null, (ref Tool.ToolResult result) => secondDone = true);
	return queue.ExecuteCommands().Status == Tool.ToolStatus.Success && secondDone ? 0 : 2;
}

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
