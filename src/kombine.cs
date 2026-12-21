/*---------------------------------------------------------------------------------------------------------

	Kombine Makefile example

	(C)Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using Kltv.Kombine.Api;
using System.Reflection;
using System.Text.Json.Nodes;

namespace Kltv.Kombine {
	/// <summary>
	/// Kombine main class
	/// </summary>
	internal static partial class KombineMain {

		/// <summary>
		/// 
		/// Kombine Parameters:
		///
		/// mkb [parameters] [action] [action parameters]
		/// 
		/// [parameters] They are optional and can be any of the following:
		/// 
		/// -ksdbg: Script will include debug information so script debugging will be possible
		/// -ksdbgw: As -ksdbg but waits for a debugger to attach before executing the action
		/// -ksrb or -ksrebuild: Script will be rebuilt even if it is cached
		/// -ko:silent or -ko:s  : Output will be silent
		/// -ko:normal or -ko:n	 : Output will be normal
		/// -ko:verbose or -ko:v : Output will be verbose
		/// -ko:debug or -ko:d   : Output will be debug
		/// -kfile: Indicates which script file we should execute (default kombine.csx)
		/// -kforward: Allows the forward search of the subfolders to resolve #load / child script references (disabled by default)
		/// -kmodules:strict: Two different copies of one module in a run fail the script instead of warning
		///
		/// [action] Action to be executed. If not specified the default action is "khelp"
		/// The action is used to specify which function in the script should be called after evaluation but
		/// there are some reserved actions for the tool itself which cannot be used for the scripts:
		/// 
		/// kversion: Shows tool version and exit
		/// khelp: Show this help and exit
		/// kconfig: Manages the tool configuration (not yet implemented)
		/// kcache: Manages the tool cache (not fully implemented)
		/// kenv: Shows the environment the tools receive; kenv tool... shows where each tool resolves
		///
		/// [action parameters]
		/// They are optional and belong to the specified action. In case of scripts, they are passed to the
		/// executed function as parameters.
		///
		/// </summary>
		///-------------------------------------------------------------------------------------------------------------
		static int Main() {
			//
			// Set a console cancel event. Just to kill child process if parent gots canceled by console
			// Remove the handler is bugged at least until .NET 4.5.1 s
			//
			Console.CancelKeyPress += new ConsoleCancelEventHandler(CancelExecutionHandler);
			// The inherited working folder with its drive letter in upper case (Windows), before any full
			// path is made from it: the cache keys and the records of the extensions hash such paths
			FSAPI.NormalizeCurrentFolder();
			// Initialize systems
			//
			Config.Initialize();
			// Show the banner if required
			if (Config.LogLevel >= Msg.LogLevels.Verbose)
				Config.ShowBanner();
			Msg.PrintMod("Starting Kombine", ".main", Msg.LogLevels.Debug);
			// Execute builtin actions
			if (Config.Action == "khelp") {
				Config.ShowHelp();
				Msg.Deinitialize();
				return Constants.ExitCodeSuccess;
			}
			if (Config.Action == "kversion") {
				Config.ShowBanner();
				Msg.Deinitialize();
				return Constants.ExitCodeSuccess;
			}
			if (Config.Action == "kcache") {
				int cacheResult = Cache.Action(Config.ActionParameters);
				Msg.Deinitialize();
				return cacheResult;
			}
			if (Config.Action == "kconfig") {
				Msg.PrintErrorMod("Not yet implemented", ".main");
				Msg.Deinitialize();
				return Constants.ExitCodeFailure;
			}
			if (Config.Action == "kenv") {
				Env.DumpAction(Config.ActionParameters);
				Msg.Deinitialize();
				return Constants.ExitCodeSuccess;
			}

			// Future use: "kupdate" to update to latest version automatically
			// https://github.com/kollective-networks/kltv.kombine/releases/download/latest/kombine.debug.win.zip

			// Future use: "kinstall" to install the tool in the system (add to path)
			//

			// Execute the script
			//
			if (Config.Action == string.Empty) {
				Msg.PrintErrorMod("No action specified. Exiting.", ".main");
				Msg.Deinitialize();
				return Constants.ExitCodeFailure;
			}
			if (string.IsNullOrEmpty(Config.ScriptFile) == false) {
				// If requested, wait for a debugger to be attached before executing the script.
				// This is the reliable way to debug scripts when running the single file executable,
				// since the debuggers fail to launch/auto-detect single file apphosts but attaching works.
				if (Config.DebugWait)
					WaitForDebugger();
				// First script always change the current folder if required.
				int result = RunScript(Config.ScriptFile, Config.Action, Config.ActionParameters, true);
				Msg.Deinitialize();
				return result;
			} else {
				Msg.PrintErrorMod("Script file not defined. Exiting.", ".main");
				Msg.Deinitialize();
				return Constants.ExitCodeFailure;
			}
		}

		/// <summary>
		/// Executes one script
		/// </summary>
		/// <param name="script">Script to be executed</param>
		/// <param name="action">Action to be executed in the script</param>
		/// <param name="args">Arguments for the action.</param>
		/// <param name="changedir">If the current folder should be changed to enter where the script is.</param>
		/// <returns></returns>
		static internal int RunScript(string script, string action, string[]? args = null, bool changedir = true) {
			// Prepare name & path
			string? path = Path.GetDirectoryName(Path.GetFullPath(script));
			if (path == null) {
				path = Folders.GetCurrentFolder();
				if (path == null)
					path = string.Empty;
			}
			// There is a path with the name. Check if we need to use it.
			if (changedir) {
				// Set the current folder to the script folder and set the flag to pop it after execution
				Folders.SetCurrentFolder(path, true);
				// Also, script name should be fixed to contain just the script and not the relative path
				script = Path.GetFileName(script);
			}
			// Create a new script instance
			KombineScript main = new KombineScript(script,path, Config.BuildDebug);
			// Set the parent script (if any) on the new one
			main.ParentScript = CurrentRunningScript;
			// Load the references
			main.LoadReferences();
			// Set the current running script
			KombineScript? kombineScript = CurrentRunningScript;
			CurrentRunningScript = main;
			// Transport the environment variables & shared objects to the new script (if any)
			if (kombineScript != null) {
				main.State.Environment = kombineScript.State.Environment.Clone();
				main.State.SharedObjects = kombineScript.State.SharedObjects.Clone();
				// A scoped object is copied for the child: what the child changes or replaces reaches its own
				// children and never this script, and is gone with the child's state when it returns
				main.State.ScopedObjects = new HashSet<string>(kombineScript.State.ScopedObjects, StringComparer.Ordinal);
				foreach (string name in main.State.ScopedObjects) {
					if (!main.State.SharedObjects.TryGetValue(name, out object? shared) || shared is not ICloneable cloneable)
						continue;
					try {
						main.State.SharedObjects[name] = cloneable.Clone();
					} catch (Exception e) {
						Msg.PrintWarningMod("The scoped object " + name + " could not be copied for " + script + ", which shares the parent's: " + e.Message, ".main");
					}
				}
			}
			// The indentation is given back as it is now when the script returns, whatever it left open or changed
			Msg.IndentState indent = Msg.SaveIndent();
			// If its not the first script (is a nested one) add indentation, unless the caller turned it off
			if (kombineScript != null && Msg.IndentChildren)
				Msg.BeginIndent();
			// Execute the script. 
			//
			int result = Constants.ExitCodeSuccess;
			Msg.PrintMod("Script to execute: " + script + " with action: " + action, ".main", Msg.LogLevels.Debug);
			try {
				result = main.Execute(action, args);
			} catch (Exception e) {
				// We need to catch here to trap when the script itself wants to abort
				Msg.PrintErrorMod("Exception executing script: " + e.Message, ".main");
				result = Constants.ExitCodeFailure;
			}
			if (Config.SaveAlwaysOnExit) {
				// If we want to enable state saving on all executions
				Msg.PrintMod("Saving state", ".main", Msg.LogLevels.Debug);
				// Serialize the script state 
				main.State.Serialize();
			}
			Msg.RestoreIndent(indent);
			if (changedir)
				Folders.CurrentFolderPop();
			// Restore the current running script
			CurrentRunningScript = kombineScript;
			// And return the result
			return result;
		} 

		/// <summary>
		/// Waits until a managed debugger is attached to this process (-ksdbgw flag).
		/// It prints the process id so the user can pick it from the IDE attach dialog.
		/// The wait can be aborted with Ctrl+C like any other execution.
		/// </summary>
		private static void WaitForDebugger() {
			if (System.Diagnostics.Debugger.IsAttached)
				return;
			Msg.Print("Waiting for a debugger to attach. PID: " + Environment.ProcessId + " (Ctrl+C to abort)");
			while (!System.Diagnostics.Debugger.IsAttached) {
				Thread.Sleep(200);
			}
			Msg.Print("Debugger attached. Resuming execution.");
		}

		/// <summary>
		/// This handler is used to trap from the actual Kombine console an exit event
		/// that means, ctrl+c ... the idea is to add a gracefully exit
		/// </summary>
		/// <param name="sender"></param>
		/// <param name="args"></param>
		private static void CancelExecutionHandler(object? sender, ConsoleCancelEventArgs args) {
			// TODO: 
			// We must signal an event for the CurrentRunningScript thread asking to exit
			// We must control the signal on all the controlled functions to abort gracefully the script execution (return to invocation code)
			// After script is ended, then, save the state and exit.
			// Right now, we just exit. We will lose the state but is not the end of the world
			Msg.Print("");
			Msg.PrintErrorMod("User cancel execution.", ".main");
			ChildProcess.KillAllChilds();
			Msg.PrintErrorMod("All processes killed.", ".main");
			Environment.Exit(Constants.ExitCodeCanceled);
		}

		/// <summary>
		/// Holds the current running script
		/// </summary>
		internal static KombineScript? CurrentRunningScript { get; private set; } = null;



	}
}








