/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kltv.Kombine.Api;

namespace Kltv.Kombine {

	/// <summary>
	/// Helper class to execute and obtain results from third party child processes
	/// </summary>
	internal class ChildProcess {

		/// <summary>
		/// This will be triggered if the user pressed ctrl+z so all executions will be skipped
		/// </summary>
		static public bool AbortExecution { get; private set; } = false;

		/// <summary>
		/// Static lock object to protect the list of running processes
		/// </summary>
		static object CurrentRunningProcessesLock = new object();
		
		/// <summary>
		/// Static list of running processes
		/// </summary>
		static private List<ChildProcess> CurrentRunningProcesses = new List<ChildProcess>();

		/// <summary>
		/// Destroys a childprocess instance. Is just intended to kill the child process if we exit
		/// </summary>
		static public void KillAllChilds(){
			// Signal to not accept more executions
			AbortExecution = true;
			// Lock the current running processes list and take a copy.
			//			
			List<ChildProcess> crp;
			lock (CurrentRunningProcessesLock) {
				crp = new List<ChildProcess>(CurrentRunningProcesses);
			}
			// Now start killing and let the exitng handler to do the rest against the global list
			// If not we can cause a deadlock between our lock and the process object lock
			// No more processes will be added into the list because we've set the abort signal
			//
			Msg.PrintMod("Destroying all ChildProcesses", ".exec", Msg.LogLevels.Debug);
			foreach(ChildProcess proc in crp) {
				try{
					Msg.PrintMod("Destroying ChildProcess: " + proc.Name, ".exec", Msg.LogLevels.Debug);
					proc.Kill();
				} catch(Exception ex){
					Msg.PrintMod("Error destroying ChildProcess: " + proc.Name + " Message: " + ex.Message, ".exec", Msg.LogLevels.Debug);
				}
			}
			crp.Clear();
			Msg.PrintMod("Destroying all ChildProcesses completed", ".exec", Msg.LogLevels.Debug);
		}

		/// <summary>
		/// Arguments that will be passed to the new process
		/// Arguments should be space separated in the same way you specify in a command line
		/// </summary>
		public string? Arguments { get; private set; } = null;
		internal string[]? ArgumentList { get; init; }

		/// <summary>
		/// Commandline to execute
		/// </summary>
		public string? CmdLine { get; private set; } = null;

		/// <summary>
		/// Name to identify this process (its extracted from the commandline and represent the filename without extension)
		/// </summary>
		public string? Name { get; private set; } = null;

		/// <summary>
		/// Indicates if the process should be launched through a shell. By default is false and use it on true
		/// is not recomended unless the process you want to run is a shell itself with an script or a link with schema for another application
		/// Anyway, always is better to use as command the self itself and pass the parameters as arguments
		/// This property should be avoided unless you know what you're doing and you're sure that you need it
		/// </summary>
		public bool UseShell { get; set; } = false;

		/// <summary>
		/// Exitcode value returned by the execution if its completed
		/// </summary>
		public int ExitCode { get; private set; } = 0;

		/// <summary>
		/// Time elapsed in milliseconds comprising the execution time from start to end.
		/// </summary>
		public long ProcessTime { get; private set; } = 0;

		/// <summary>
		/// If set to false we will let the application output without any control
		/// </summary>
		public bool OutputCapture { get; set; } = true;

		/// <summary>
		/// If set, we will capture using the streams at char level without any modification (no encoding) 
		/// </summary>
		public bool OutputCharCapture {get; set;} = true;

		/// <summary>
		/// A Public object Id which may be used to identify concurrent process operations (user property)
		/// </summary>
		public object Id { get; set;}

		/// <summary>
		/// A Public object for user data which may be used to hold any class / callback reference
		/// </summary>
		public object? UserData { get; set; }

		/// <summary>
		/// Delegate type to be called when the process is exited
		/// </summary>
		/// <param name="proc"></param>
		public delegate void pOnProcessExit(ChildProcess proc);

		/// <summary>
		/// Delegate property to be called once the process is finished
		/// </summary>
		public pOnProcessExit? OnProcessExit { get; set; }

		/// <summary>
		/// 
		/// </summary>
		private ProcessStartInfo? ProcessInfo;

		/// <summary>
		/// 
		/// </summary>
		private Process? ProcessHandle;

		/// <summary>
		/// 
		/// </summary>
		private List<string> OutputStd = new();

		/// <summary>
		/// 
		/// </summary>
		private List<string> OutputErr = new();

		/// <summary>
		///
		/// </summary>
		private bool ProcessExited = false;

		/// <summary>
		/// Signals that the process was successfully launched.
		/// </summary>
		private bool ProcessLaunched = false;

		/// <summary>
		/// Signaled when the process exit has been fully handled (exit code fetched).
		/// WaitExit uses this event instead of the process handle because the exit handler
		/// disposes the handle, which races with waiters for fast exiting processes.
		/// </summary>
		private readonly ManualResetEventSlim ProcessExitedEvent = new ManualResetEventSlim(false);

		/// <summary>
		/// Class to intercept the output streams in raw format without altering the contents.
		/// </summary>
		private ChildProcessOutput? Outstreams = null;

		/// <summary>
		///  Constructs a new Child process object
		/// </summary>
		/// <param name="CmdLine">Command line to execute. May include absolute/relative path and/or process name.</param>
		/// <param name="Arguments">Arguments to be passed into the new process</param>
		public ChildProcess(string CmdLine, string? Arguments) {
			this.Name = Path.GetFileNameWithoutExtension(CmdLine);
			this.CmdLine = CmdLine;
			if (Arguments != null)
				this.Arguments = Arguments;
			else
				this.Arguments = string.Empty;
			ProcessInfo = null;
			ProcessHandle = null;
			OnProcessExit = null;
			Id = string.Empty;
			UserData = null;
		}

		/// <summary>
		/// Fetch the contents of the stdout of the child process
		/// </summary>
		/// <returns>A string array with stdout content line by line</returns>
		public string[] GetOutput() {
			return OutputStd.ToArray();
		}

		/// <summary>
		/// Fetch the contents of the stderr of the child process
		/// </summary>
		/// <returns>A string array with stderr content line by line</returns>
		public string[] GetErrors() {
			return OutputErr.ToArray();
		}

		/// <summary>
		/// Wait for the process to exit without fetching the exit code
		/// </summary>
		/// <returns></returns>
		public bool WaitExit() {
			return WaitExit(out _);
		}
		/// <summary>
		/// Wait for the process to exit fetching the exit code
		/// </summary>
		/// <param name="pExitCode">Variable to receive the exit code</param>
		/// <returns>true if the process was launched, false otherwise</returns>
		public bool WaitExit(out int pExitCode) {
			// If the process was never launched there is nothing to wait for
			if (ProcessLaunched == false) {
				pExitCode = 0;
				return false;
			}
			// Wait on the exit event and not on the process handle: for fast exiting processes
			// the exit handler may have already fetched the exit code and disposed the handle.
			ProcessExitedEvent.Wait();
			pExitCode = ExitCode;
			return true;
		}

		/// <summary>
		/// Wait for the process to exit at most the given time. When the time expires the process and its
		/// children are killed, the exit code is -1, TimedOut is set and a last stderr line says so.
		/// </summary>
		/// <param name="timeoutMs">Milliseconds to wait. Zero or less waits without limit.</param>
		/// <param name="pExitCode">Variable to receive the exit code</param>
		/// <returns>true if the process was launched, false otherwise</returns>
		public bool WaitExit(int timeoutMs, out int pExitCode) {
			if (timeoutMs <= 0)
				return WaitExit(out pExitCode);
			if (ProcessLaunched == false) {
				pExitCode = 0;
				return false;
			}
			if (ProcessExitedEvent.Wait(timeoutMs) == false)
				TimeoutExpired(timeoutMs);
			pExitCode = ExitCode;
			return true;
		}

		/// <summary>
		/// Signals that the process was killed because its wait time (WaitExit) or its watchdog (StartWatchdog) expired.
		/// </summary>
		public bool TimedOut { get; private set; } = false;

		/// <summary>
		/// The time that expired, in milliseconds, for the result of a timed out process.
		/// </summary>
		private int TimeoutMs = 0;

		/// <summary>
		/// Timer of StartWatchdog, disposed by the exit handler.
		/// </summary>
		private System.Threading.Timer? Watchdog = null;

		/// <summary>
		/// Starts a timer that kills the process the way WaitExit(timeoutMs) does once the time expires, for a
		/// process nobody waits on synchronously (the asynchronous commands of Tool). The exit handler then reports
		/// the result of a timeout: exit code -1 and a last standard error line "timeout after N ms", before the
		/// exit delegate is called. Zero or less starts nothing.
		/// </summary>
		/// <param name="timeoutMs">Milliseconds the process may run.</param>
		public void StartWatchdog(int timeoutMs) {
			if (timeoutMs <= 0 || ProcessLaunched == false)
				return;
			lock (CurrentRunningProcessesLock) {
				if (ProcessExited)
					return;
				Watchdog = new System.Threading.Timer((object? state) => { TimeoutExpired(timeoutMs); }, null, timeoutMs, System.Threading.Timeout.Infinite);
			}
		}

		/// <summary>
		/// Kills the process after the wait time expired. The kill runs outside the process list lock: the exit
		/// callback of the process holds the process object lock while it calls the exit handler, which takes the
		/// list lock, so disposing or waiting under the list lock would deadlock. The handle stays alive, so the
		/// normal exit handler fetches the exit code, completes the result of the timeout (TimedOut is already
		/// set), calls the exit delegate, disposes the handle and signals the exit.
		/// </summary>
		private void TimeoutExpired(int timeoutMs) {
			Process? handle;
			lock (CurrentRunningProcessesLock) {
				if (ProcessExited || TimedOut)
					return;
				TimedOut = true;
				TimeoutMs = timeoutMs;
				handle = ProcessHandle;
			}
			Msg.PrintWarningMod("Timeout after " + timeoutMs + " ms, killing: " + this.Name, ".exec", Msg.LogLevels.Verbose);
			try {
				// Descendants as well: a shell or a launcher would otherwise leave the real worker running
				handle?.Kill(true);
			} catch (Exception ex) {
				Msg.PrintWarningMod("Error when killing a timed out tool: " + this.Name + " Message:" + ex.Message, ".exec", Msg.LogLevels.Verbose);
			}
			// The exit handler runs now that the process is gone; if it does not, close the bookkeeping here
			if (ProcessExitedEvent.Wait(10000) == false) {
				bool closeHere = false;
				lock (CurrentRunningProcessesLock) {
					if (ProcessExited == false) {
						Msg.PrintWarningMod("No exit notification after killing: " + this.Name, ".exec", Msg.LogLevels.Verbose);
						ProcessExited = true;
						ExitCode = -1;
						ProcessTime = timeoutMs;
						OutputErr.Add("timeout after " + timeoutMs + " ms");
						CurrentRunningProcesses.Remove(this);
						closeHere = true;
					}
				}
				if (closeHere) {
					// The exit delegate never ran: an asynchronous caller still needs its result and its pending count
					OnProcessExit?.Invoke(this);
					ProcessExitedEvent.Set();
				}
			}
		}

		/// <summary>
		/// Environment variables to be passed to the child process
		/// </summary>
		public Dictionary<string,string> Environment { get; set; } = new Dictionary<string, string>();

		// ----------------------------------------------------------------------------------------------
		// Standard input
		// ----------------------------------------------------------------------------------------------

		/// <summary>
		/// Text written to the input of the process once it started. Null writes nothing. The text is never
		/// logged nor kept in a result.
		/// </summary>
		public string? Input { get; set; } = null;

		/// <summary>
		/// If true, the input stays open after Input was written, for whoever drives it (WriteInput,
		/// CloseInput). If false, the default, it is closed right after: a process that reads its input gets
		/// the end of it and never waits on an input nobody writes. Either way it is closed at the exit.
		/// </summary>
		public bool KeepInputOpen { get; set; } = false;

		/// <summary>
		/// The input of the running process, taken when it starts, before the exit handler may dispose the handle.
		/// </summary>
		private StreamWriter? InputWriter = null;

		/// <summary>
		/// The pending writes, in order. They are queued so a caller (an output callback on a reader thread)
		/// never blocks on a process that does not read: blocked, the reader would stop draining the output
		/// and the process, writing, would wait for it.
		/// </summary>
		private Task InputQueue = Task.CompletedTask;

		/// <summary>
		/// Protects InputWriter, InputQueue and InputClosed.
		/// </summary>
		private readonly object InputLock = new object();

		/// <summary>
		/// True until the input is opened at the start, and again once it is closed.
		/// </summary>
		private bool InputClosed = true;

		/// <summary>
		/// True while the input can be written.
		/// </summary>
		public bool InputOpen { get { lock (InputLock) { return !InputClosed; } } }

		/// <summary>
		/// Queues a text to be written to the input, as it is (no newline added), in UTF-8 without BOM.
		/// </summary>
		/// <param name="text">The text.</param>
		/// <returns>False if the input is not open (not started, closed, exited, or not redirected).</returns>
		public bool WriteInput(string text) {
			lock (InputLock) {
				if (InputClosed || InputWriter == null)
					return false;
				StreamWriter w = InputWriter;
				InputQueue = InputQueue.ContinueWith(_ => {
					try {
						w.Write(text);
						w.Flush();
					} catch (Exception ex) {
						// The content is never logged, only the failure
						Msg.PrintMod("Input not written to " + this.Name + ": " + ex.Message, ".exec", Msg.LogLevels.Debug);
					}
				}, TaskScheduler.Default);
				return true;
			}
		}

		/// <summary>
		/// Closes the input once the writes queued before are done: the process reads the end of it.
		/// Closing an input already closed does nothing.
		/// </summary>
		public void CloseInput() {
			lock (InputLock) {
				if (InputClosed)
					return;
				InputClosed = true;
				StreamWriter? w = InputWriter;
				InputWriter = null;
				if (w == null)
					return;
				InputQueue = InputQueue.ContinueWith(_ => {
					try {
						w.Dispose();
					} catch (Exception ex) {
						Msg.PrintMod("Input not closed for " + this.Name + ": " + ex.Message, ".exec", Msg.LogLevels.Debug);
					}
				}, TaskScheduler.Default);
			}
		}

		/// <summary>
		/// Opens the input of a process just started, inside the launch lock. Without a redirected input
		/// (a shell launch) there is nothing to open.
		/// </summary>
		private void OpenInput() {
			if (ProcessHandle == null || ProcessInfo == null || !ProcessInfo.RedirectStandardInput)
				return;
			lock (InputLock) {
				InputWriter = ProcessHandle.StandardInput;
				InputWriter.AutoFlush = false;
				InputClosed = false;
			}
		}

		/// <summary>
		/// Writes Input and closes the input unless KeepInputOpen, once the process started.
		/// </summary>
		private void FeedInput() {
			if (Input != null)
				WriteInput(Input);
			if (!KeepInputOpen)
				CloseInput();
		}

		// ----------------------------------------------------------------------------------------------
		// Output callbacks
		// ----------------------------------------------------------------------------------------------

		/// <summary>
		/// The first exception an output callback threw. The callbacks run on the reader threads: an exception
		/// let through would end the reading, and a process writing more output than the pipe holds would then
		/// wait forever. It is caught, the reading goes on, and an abort of the script kills the process; the
		/// caller rethrows it once the process is gone (RethrowCallbackAbort).
		/// </summary>
		public Exception? CallbackException { get; private set; } = null;

		/// <summary>
		/// Handles the exception of a callback of the script about this process (its output, its start): the
		/// input is closed, since whoever drove it failed, and an abort kills the process.
		/// </summary>
		public void CallbackFailed(Exception ex) {
			lock (InputLock) {
				CallbackException ??= ex;
			}
			CloseInput();
			if (ex is ScriptAbortException) {
				Msg.PrintMod("Script aborted from a callback, killing: " + this.Name, ".exec", Msg.LogLevels.Debug);
				// The handle stays alive: the exit handler runs and signals the waiters as for any exit
				try {
					Process? handle;
					lock (CurrentRunningProcessesLock) {
						handle = ProcessExited ? null : ProcessHandle;
					}
					handle?.Kill(true);
				} catch (Exception kex) {
					Msg.PrintMod("Error killing after an abort: " + this.Name + " Message: " + kex.Message, ".exec", Msg.LogLevels.Debug);
				}
			} else {
				Msg.PrintErrorMod("Script exception in a callback of " + this.Name + ": " + ex.Message, ".exec.script");
			}
		}

		/// <summary>
		/// Rethrows the abort an output callback raised, once the process is gone, so the script aborts as if
		/// the callback had run on its own thread.
		/// </summary>
		public void RethrowCallbackAbort() {
			if (CallbackException is ScriptAbortException)
				ExceptionDispatchInfo.Capture(CallbackException).Throw();
		}


		/// <summary>
		/// Returns if the process is running or not
		/// </summary>
		/// <returns>True if stills running. False otherwise</returns>
		public bool IsRunning() {
			if (ProcessHandle != null) {
				if (ProcessHandle.HasExited == true)
					return false;
				return true;
			}
			// No handle: either never launched or already exited and disposed
			return false;
		}

		/// <summary>
		/// Kills the running instance and cancel the reading. 
		/// </summary>
		/// <returns></returns>
		public bool Kill() {
			CloseInput();
			if (IsRunning()) {
				try {
					if ( (!UseShell) && (ProcessHandle != null) ){
						if (OutputCapture) {
							Msg.PrintMod("Kill: stopping the output readers of " + this.Name, ".exec", Msg.LogLevels.Debug);
							if (OutputCharCapture){
								Outstreams?.StopMonitoringProcessOutput();
							} else {
								ProcessHandle.CancelOutputRead();
								ProcessHandle.CancelErrorRead();
							}
						} 
					}
					if (ProcessHandle != null) { 
						// We kill descendants as well.
						Msg.PrintMod("Kill: killing the process tree of " + this.Name, ".exec", Msg.LogLevels.Debug);
						ProcessHandle.Kill(true);
						Msg.PrintMod("Kill: disposing the handle of " + this.Name, ".exec", Msg.LogLevels.Debug);
						ProcessHandle.Dispose();
						Msg.PrintMod("Kill: done with " + this.Name, ".exec", Msg.LogLevels.Debug);
						ProcessHandle = null;
					}
				} catch (Exception ex) {
					Msg.PrintWarningMod("Error when killing a requested tool: " + this.Name + " Message:"+ex.Message, ".exec", Msg.LogLevels.Verbose);
				}
			}
			return true;
		}

		/// <summary>
		/// Returns the exit code of the process
		/// If process has not been launched or not exited it returns false and -1
		/// Valid exit code and true otherwise
		/// </summary>
		/// <param name="pExitCode">Exit code or -1</param>
		/// <returns>False if process has not been launched nor finished. True otherwise</returns>
		public bool GetExitCode(out int pExitCode ) {
			if (ProcessExited == true) {
				pExitCode = ExitCode;
				return true;
			}
			pExitCode = -1;
			return false;
		}


		/// <summary>
		/// Launch a configured process
		/// </summary>
		/// <param name="KillPrevious">If previous process instances should be killed</param>
		/// <returns>True if the process was launched, false otherwise.</returns>
		public bool Launch(bool KillPrevious = false) {
			if (AbortExecution){
				Msg.PrintMod("Abort execution signal received. Skipping process: " + this.Name, ".exec", Msg.LogLevels.Debug);
				return false;
			}
			//
			// Remove already launched processes with the same name if required
			//
			if (KillPrevious)
				this.KillPrevious();
			//
			ProcessHandle = new Process();
			if (ProcessHandle != null) {
				//
				// create process info and process instances:
				//
				ProcessInfo = new ProcessStartInfo();
				if (ProcessInfo != null) {

					// Set the kind of launch, process and arguments
					//
					ProcessInfo.UseShellExecute = UseShell;
					if (ArgumentList == null)
						ProcessInfo.Arguments = Arguments;
					else
						foreach (string argument in ArgumentList)
							ProcessInfo.ArgumentList.Add(argument);
					ProcessInfo.FileName = CmdLine;
					Msg.PrintMod("Launching: " + CmdLine + " with arguments: " + Arguments, ".exec", Msg.LogLevels.Debug);
					// Disable error dialogs / window creation
					ProcessInfo.ErrorDialog = false;
					// Configure if we should capture the output or not					
					ProcessInfo.CreateNoWindow = false;
					if (OutputCapture)
						ProcessInfo.CreateNoWindow = true;
					// If a new window is created it should be hidden.
					ProcessInfo.WindowStyle = ProcessWindowStyle.Hidden;
					// Supplied credentials
					// -> ProcessInfo.Domain 
					// -> ProcessInfo.UserName
					// -> ProcessInfo.Password / PasswordInClearText
					// Set Environment if we've. If Environment is empty, we don't set it and we leave the current environment to be used
					if (!UseShell){
						// Under shell we cannot set the environment
						// This is just weird.
						if (Environment.Count > 0) {
							foreach(KeyValuePair<string,string> entry in Environment) {
								ProcessInfo.EnvironmentVariables[entry.Key] =  entry.Value;
							}
						}
					}
					// Set redirections
					// Redirections are not possible if we're launching the tool through the predefined OS Shell
					// so, in case of use shell, output trap will be disabled 
					if (!UseShell) {
						if (OutputCapture){
							ProcessInfo.RedirectStandardInput = true;
							ProcessInfo.RedirectStandardOutput = true;
							ProcessInfo.RedirectStandardError = true;
							// UTF8 so non ascii tool output (paths, localized messages) is not mangled
							ProcessInfo.StandardOutputEncoding = Encoding.UTF8;
							ProcessInfo.StandardErrorEncoding = Encoding.UTF8;
							// The input in UTF-8 without BOM: a BOM would reach the program as the first characters it reads
							ProcessInfo.StandardInputEncoding = new UTF8Encoding(false);
						}
					}
					// Exit handler
					//
					ProcessHandle.EnableRaisingEvents = true;
					ProcessHandle.Exited += new EventHandler(ExitedExecutionHandler);
					// 
					// Stderr / stdout handlers
					//
					
					if (!UseShell) {
						// OutputCharCapture
						if (OutputCapture){
							if (OutputCharCapture){
								Outstreams = new ChildProcessOutput(ProcessHandle);
								Outstreams.OutputDataReceived += StdoutOutputHandlerCustom;
								Outstreams.ErrorDataReceived += StderrOutputHandlerCustom;
							} else	{
								ProcessHandle.OutputDataReceived += new DataReceivedEventHandler(StdoutOutputHandler);
								ProcessHandle.ErrorDataReceived += new DataReceivedEventHandler(StderrOutputHandler);
							}
						}
					}
					//
					ProcessHandle.StartInfo = ProcessInfo;
					try {
						// Lock the current running processes list and start the process
						lock(CurrentRunningProcessesLock) {
							// The start time comes from our own clock, taken before the start. Asking the process for it
							// afterwards fails on Linux and macOS once the child has exited and been reaped, which a
							// tool that runs for a millisecond often has by then
							ProcessStartTime = DateTime.Now;
							// Try to start the process
							if (ProcessHandle.Start() == false) {
								Msg.PrintWarningMod("Error when executing a requested tool: " + this.Name, ".exec", Msg.LogLevels.Verbose);
								ProcessHandle.Dispose();
								ProcessHandle = null;
								return false;
							}
							// Add the process to the list of running processes
							Msg.PrintMod("Adding process to the list of running processes: " + this.Name, ".exec", Msg.LogLevels.Debug);
							CurrentRunningProcesses.Add(this);
							ProcessLaunched = true;
							// If we're using shell, we cannot capture.
							if (!UseShell) {
								// If we're not using the shell, start reading the stderr / stdout of the child process
								if (OutputCapture){
									if (OutputCharCapture){
										Outstreams?.StartProcessOutputRead();
									} else {
										ProcessHandle.BeginErrorReadLine();
										ProcessHandle.BeginOutputReadLine();
									}
									// The input once the output is read, so nothing written to it can wait on an output
									// nobody drains
									OpenInput();
								}
							}
						}
					} catch (Exception ex) {
						Msg.PrintWarningMod("Error when executing a requested tool: " + this.Name,".exec", Msg.LogLevels.Verbose);
						Msg.PrintWarningMod("Error Message: " + ex.Message,".exec", Msg.LogLevels.Verbose);
						if (ProcessHandle != null){
							ProcessHandle.Dispose();
							ProcessHandle = null;
						}
						return false;
					}
					// Outside the launch lock: Input written, and the input closed unless someone drives it
					FeedInput();
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// The start time, taken from our clock when the process is launched. Process.StartTime cannot be used:
		/// on Linux and macOS it throws once the process has exited and been reaped.
		/// </summary>
		private DateTime ProcessStartTime = DateTime.Now;


		/// <summary>
		/// Handle Exited event 
		/// Obtain exit code, signal process termination and dispose the process handle
		/// </summary>
		/// <param name="sender">Sender object</param>
		/// <param name="e">Event arguments</param>
		private void ExitedExecutionHandler(object? sender, System.EventArgs e) {
			// We lock the list of running processes to avoid concurrency issues
			// because the process can exit so quickly and we are still in the process launch
			lock (CurrentRunningProcessesLock) {
				if (ProcessExited == true){
					// This handler looks like it could be called twice
					// Reason is unkonwn yet.
					// https://stackoverflow.com/questions/26728952/why-does-the-process-exited-event-fire-two-times
					Msg.PrintMod("Process already exited: " + this.Name, ".exec", Msg.LogLevels.Debug);
					return;
				}
				Msg.PrintMod("Process exited: " + this.Name, ".exec", Msg.LogLevels.Debug);
				ProcessExited = true;
				// Nothing reads the input any more
				CloseInput();
				// A watchdog still armed has nothing left to kill
				Watchdog?.Dispose();
				Watchdog = null;
				if (ProcessHandle != null) {
					// Even if we're on the exit callback we need to wait because stderr / stdout maybe are not flushed
					// so, if we don't wait we will miss output lines for processes which runs quickly
					Msg.PrintMod("Waiting for process to exit (flushing): " + this.Name, ".exec", Msg.LogLevels.Debug);
					ProcessHandle.WaitForExit();
					// The reader threads may still hold the last fragments: the output is complete only when they end
					Outstreams?.WaitForOutputEnd(5000);
					Msg.PrintMod("Fetching exitcode: " + this.Name, ".exec", Msg.LogLevels.Debug);
					ExitCode = ProcessHandle.ExitCode;
					Msg.PrintMod("Fetching process time: " + this.Name, ".exec", Msg.LogLevels.Debug);
					ProcessTime = (long)Math.Round((ProcessHandle.ExitTime - ProcessStartTime).TotalMilliseconds);
					Msg.PrintMod("Process running time: "+ ProcessTime+"ms", ".exec", Msg.LogLevels.Debug);
				} else {
					// If the process was null, we signalize a normal error return code.
					Msg.PrintWarningMod("Process was null when exiting: " + this.Name, ".exec", Msg.LogLevels.Verbose);
					ExitCode = -1;
					ProcessTime = -1;
				}
				if (TimedOut) {
					// Killed by the timeout: the result says so whatever exit code the kill produced, before the
					// delegate reads it
					ExitCode = -1;
					ProcessTime = TimeoutMs;
					OutputErr.Add("timeout after " + TimeoutMs + " ms");
				}
				Msg.PrintMod("Process exited with code: " + ExitCode + " and time: " + ProcessTime, ".exec", Msg.LogLevels.Debug);
				// Dispose the process handle if required
				if (ProcessHandle != null) {
					ProcessHandle.Dispose();
					ProcessHandle = null;
				}
				CurrentRunningProcesses.Remove(this);
			}
			// A completion callback can start a command and wait for its own exit handler.
			try {
				OnProcessExit?.Invoke(this);
			} finally {
				ProcessExitedEvent.Set();
			}
		}

		/// <summary>
		/// Delegate type to be called when a new line is received from the child process
		/// </summary>
		/// <param name="line"></param>
		public delegate void OnOutContent(string line);
		
		/// <summary>
		/// Set a delegate to be called when a new line is received from the child process
		/// </summary>
		public OnOutContent? OnStderrLine {get; set;} = null;

		/// <summary>
		/// Set a delegate to be called when a new line is received from the child process
		/// </summary>
		public OnOutContent? OnStdoutLine {get; set;} = null;

		/// <summary>
		/// Std Output Handler
		/// </summary>
		/// <param name="sendingProcess">object representing the process</param>
		/// <param name="outLine">data</param>
		private void StdoutOutputHandler(object sendingProcess, DataReceivedEventArgs outLine) {
			StdoutOutputHandlerCustom(sendingProcess,outLine.Data);
		}
		private void StdoutOutputHandlerCustom(object sendingProcess, string? outLine) {
			if (!String.IsNullOrEmpty(outLine)) {
				OutputStd.Add(outLine);
				try {
					OnStdoutLine?.Invoke(outLine);
				} catch (Exception ex) {
					CallbackFailed(ex);
				}
			}
		}

		/// <summary>
		/// Std Error Handler
		/// </summary>
		/// <param name="sendingProcess">object representing the process</param>
		/// <param name="outLine">data</param>
		private void StderrOutputHandler(object sendingProcess, DataReceivedEventArgs outLine) {
			StderrOutputHandlerCustom(sendingProcess,outLine.Data);
		}
		private void StderrOutputHandlerCustom(object sendingProcess, string? outLine) {
			if (!String.IsNullOrEmpty(outLine)) {
				OutputErr.Add(outLine);
				try {
					OnStderrLine?.Invoke(outLine);
				} catch (Exception ex) {
					CallbackFailed(ex);
				}
			}
		}

		/// <summary>
		/// Kill all the previous instances which process name equals to this one
		/// </summary>
		private void KillPrevious() {
			Process[] processes = Process.GetProcesses();
			foreach (Process ProcessInstance in processes) {
				if (ProcessInstance.ProcessName == Name) {
					Msg.PrintMod("Kill process "+ProcessInstance.Id+":"+ProcessInstance.ProcessName,".exec",Msg.LogLevels.Debug);
					ProcessInstance.Kill();
				}
			}
		}
	}
}
