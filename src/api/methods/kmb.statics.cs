/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using Kltv.Kombine.Types;
using Microsoft.Extensions.FileSystemGlobbing.Abstractions;
using Microsoft.Extensions.FileSystemGlobbing;
using System.Reflection;

namespace Kltv.Kombine.Api {

	/// <summary>
	/// Static methods published into the script.
	/// They can be used directly without any class decoration.
	/// </summary>
	public static class Statics {

		/// <summary>
		/// Resolves a Glob pattern to a list of files.
		/// It uses the current working directory as the base path to resolve the pattern.
		/// </summary>
		/// <param name="pattern">Pattern to be resolved</param>
		/// <returns>A KList with the resolved files.</returns>
		public static KList Glob(string pattern) {
			Matcher matcher = new Matcher();
			matcher.AddInclude(pattern);
			DirectoryInfo d = new DirectoryInfo(Folders.CurrentWorkingFolder);
			DirectoryInfoWrapper dir = new DirectoryInfoWrapper(d);
			PatternMatchingResult res = matcher.Execute(dir);
			KList list = new KList();
			if (res.HasMatches) {
				foreach (FilePatternMatch p in res.Files) {
					Msg.PrintMod("Detected file to include in glob: " + p.Path, "statics.glob", Msg.LogLevels.Verbose);
					list.Add(p.Path);
				}
			}
			return list;
		}

		/// <summary>
		/// Resolves a Glob pattern to a list of files.
		/// It uses the current working directory as the base path to resolve the pattern.
		/// </summary>
		/// <param name="folder">Folder to be used as the base path.</param>
		/// <param name="pattern">Pattern to be resolved</param>
		/// <returns>A KList with the resolved files.</returns>
		public static KList Glob(string folder, string pattern) {
			Matcher matcher = new Matcher();
			matcher.AddInclude(pattern);
			DirectoryInfo d = new DirectoryInfo(folder);
			DirectoryInfoWrapper dir = new DirectoryInfoWrapper(d);
			PatternMatchingResult res = matcher.Execute(dir);
			KList list = new KList();
			if (res.HasMatches) {
				foreach (FilePatternMatch p in res.Files) {
					Msg.PrintMod("Detected file to include in glob: " + p.Path, "statics.glob", Msg.LogLevels.Verbose);
					list.Add(p.Path);
				}
			}
			return list;
		}

		/// <summary>
		/// Returns the real path of the given path.
		/// It is converted to the underlying OS if required.
		/// If its a relative path, it is converted to an absolute path.
		/// </summary>
		/// <param name="path">Path to be evaluated.</param>
		/// <returns>Realpath returned</returns>
		public static KValue RealPath(KValue path) {
			try {
				KValue ret = Path.GetFullPath(path);
				return ret;
			} catch (Exception ex) {
				Msg.PrintErrorMod("Error resolving path: " + path, ".statics.realpath", Msg.LogLevels.Verbose);
				Msg.PrintErrorMod(ex.Message, ".statics.realpath", Msg.LogLevels.Verbose);
				return string.Empty;
			}
		}


		/// <summary>
		/// Executes a child Kombine script.
		/// This method do not spawn a new process, it just executes the script in the current process.
		/// To exchange information check for import/export methods on kvalues and the shared object api.
		/// </summary>
		/// <param name="script">script to be executed.</param>
		/// <param name="action">action to be executed.</param>
		/// <param name="args">parameters to the action.</param>
		/// <param name="exitonerror">if true, exits the script on error.</param>
		/// <param name="changedir">if true, changes the current working directory to the script folder.</param>
		/// <param name="search">if true, search for the script in different routes.</param>
		/// <returns>The return code from the script execution.</returns>
		public static int Kombine(string script, string action, string[]? args = null, bool exitonerror = true, bool changedir = true, bool search = true) {
			if (search == true) {
				string? found = Folders.ResolveFilename(script);
				if (found != null)
					script = found;
			}
			// An engine failure of the child (not found, unresolved references, compile error, missing
			// action, exception) is reported through Engine.LastError together with the return code
			Engine.LastError = ApiError.None;
			int retCode = KombineMain.RunScript(script, action, args, changedir);
			if (exitonerror && retCode != 0)
				throw new ScriptAbortException(ReportChildFailure(script, retCode, Engine.LastError));
			return retCode;
		}

		/// <summary>
		/// Executes a child Kombine script in the current process, as Kombine() does, with its output
		/// captured instead of shown: every message the child prints (its tools and its own child scripts
		/// included) is kept in the result, and the progress reporters do not draw while it runs. It never
		/// aborts the calling script: a failure is in the result, whatever its cause. The output of a tool
		/// that writes to the console itself (Shell, a tool whose output is not captured) is not captured.
		/// </summary>
		/// <param name="script">script to be executed.</param>
		/// <param name="action">action to be executed.</param>
		/// <param name="args">parameters to the action.</param>
		/// <param name="changedir">if true, changes the current working directory to the script folder.</param>
		/// <param name="search">if true, search for the script in different routes.</param>
		/// <returns>The run: its exit code, its error, what it printed. Print() shows it all as Kombine() would have.</returns>
		public static KombineRun KombineCapture(string script, string action, string[]? args = null, bool changedir = true, bool search = true) {
			if (search == true) {
				string? found = Folders.ResolveFilename(script);
				if (found != null)
					script = found;
			}
			Engine.LastError = ApiError.None;
			System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
			Msg.Capture capture = Msg.BeginCapture();
			int retCode;
			try {
				retCode = KombineMain.RunScript(script, action, args, changedir);
			} catch (Exception ex) {
				// The script's own failures are trapped by RunScript; anything else is reported the same way
				Engine.LastError = new ApiError(ErrorCode.Failed, ex.Message, script);
				retCode = Constants.ExitCodeFailure;
			} finally {
				Msg.EndCapture(capture);
			}
			return new KombineRun(script, action, retCode, Engine.LastError, capture.Messages, watch.Elapsed);
		}

		/// <summary>
		/// Prints the failure of a child script as the caller sees it: "Script execution returned error"
		/// with the exit code and the first line of the reason, then the rest of the reason (the compiler
		/// errors, the references not resolved, the versions required), which the child printed at verbose
		/// level only. A child that aborted printed its own reason already: only the fact is repeated.
		/// </summary>
		/// <returns>The first line printed.</returns>
		internal static string ReportChildFailure(string script, int retCode, ApiError error) {
			string[] lines = error.IsError ? error.Message.Split('\n').Select(l => l.TrimEnd('\r')).ToArray() : Array.Empty<string>();
			bool aborted = lines.Length > 0 && lines[0].StartsWith("Script aborted execution");
			string reason = aborted ? " (aborted)" : lines.Length > 0 ? " (" + lines[0] + ")" : string.Empty;
			string header = "Script execution returned error: " + script + " exitcode:" + retCode + reason;
			Msg.PrintErrorMod(header, ".statics.kombine");
			if (!aborted && lines.Length > 1) {
				Msg.BeginIndent();
				for (int i = 1; i < lines.Length; i++)
					Msg.PrintError(lines[i]);
				Msg.EndIndent();
			}
			return header;
		}

		/// <summary>
		/// Executes a command line tool.
		/// </summary>
		/// <param name="command">Command to execute.</param>
		/// <param name="args">argument array for the command</param>
		/// <param name="showoutput">if true, shows the output of the command.</param>
		/// <param name="input">Text written to the input of the command, as it is, which is then closed (see Tool.Input). Never logged.</param>
		/// <returns>Exitcode from the command.</returns>
		public static int Exec(string command, string[]? args = null, bool showoutput = false, string? input = null) {
			Tool tool = new Tool(command);
			tool.CaptureOutput = showoutput;
			tool.Input = input;
			Tool.ToolResult result = tool.CommandSync(command, args, null);
			return result.ExitCode;
		}

		/// <summary>
		/// Executes a command line tool.
		/// </summary>
		/// <param name="command">Command to execute.</param>
		/// <param name="args">argument array for the command</param>
		/// <param name="showoutput">if true, shows the output of the command.</param>
		/// <param name="input">Text written to the input of the command, as it is, which is then closed (see Tool.Input). Never logged.</param>
		/// <returns>Exitcode from the command.</returns>
		public static int Exec(string command, string? args = null, bool showoutput = false, string? input = null) {
			Tool tool = new Tool(command);
			tool.CaptureOutput = showoutput;
			tool.Input = input;
			Tool.ToolResult result = tool.CommandSync(command, args, null);
			return result.ExitCode;
		}

		/// <summary>
		/// Executes a command line tool using the system shell.
		/// </summary>
		/// <param name="command">Command to execute.</param>
		/// <param name="args">Arguments for the command.</param>
		/// <returns>Exitcode from the command.</returns>
		public static int Shell(string command, string[]? args = null) {
			Tool tool = new Tool(command);
			tool.UseShell = true;
			Tool.ToolResult result = tool.CommandSync(command, args, null);
			return result.ExitCode;
		}
		/// <summary>
		/// Executes a command line tool using the system shell.
		/// </summary>
		/// <param name="command">Command to execute.</param>
		/// <param name="args">Arguments for the command.</param>
		/// <returns>Exitcode from the command.</returns>
		public static int Shell(string command, string? args = null) {
			Tool tool = new Tool(command);
			tool.UseShell = true;
			Tool.ToolResult result = tool.CommandSync(command, args, null);
			return result.ExitCode;
		}

		/// <summary>
		/// Function to escape parameters for command line processing
		/// </summary>
		/// <param name="arg">argument to be escaped</param>
		/// <returns>the escaped argument</returns>
		public static string ArgEscape(string arg) {
			// Right now just escapes the double quote
			string result = arg.Replace("\"", "\\\"");
			return result;
		}


		/// <summary>
		/// Cast an object to another type trying to copy as much as possible.
		/// </summary>
		/// <typeparam name="T">Returned type</typeparam>
		/// <param name="myobj">Object to be casted</param>
		/// <returns>A new created object of the new type or null if invalid.</returns>
		public static T? Cast<T>(object? myobj) {
			if (myobj == null)
				return default(T);
			Type objectType = myobj.GetType();
			Type target = typeof(T);
			var x = Activator.CreateInstance(target, false);
			var z = from source in objectType.GetMembers().ToList()
					where source.MemberType == MemberTypes.Property
					select source;
			var d = from source in target.GetMembers().ToList()
					where source.MemberType == MemberTypes.Property
					select source;
			// Copy only the properties present in BOTH the source object and the target type
			List<MemberInfo> members = d.Where(memberInfo => z.Select(c => c.Name)
			.ToList().Contains(memberInfo.Name)).ToList();
			PropertyInfo? propertyInfo;
			object? value;
			foreach (var memberInfo in members) {
				propertyInfo = typeof(T).GetProperty(memberInfo.Name);
				value = myobj.GetType().GetProperty(memberInfo.Name)?.GetValue(myobj, null);
				try {
					propertyInfo?.SetValue(x, value, null);
				} catch (Exception ex) {
					// Incompatible or read only property: skip it instead of crashing the cast
					Msg.PrintWarningMod("Cast: could not copy property " + memberInfo.Name + ": " + ex.Message, ".statics", Msg.LogLevels.Verbose);
				}
			}
			return (T?)x;
		}


		/// <summary>
		/// Retuns the Kombine version string.
		/// </summary>
		/// <returns>The string in dot formated</returns>
		public static string MkbVersion() {
			return KombineMain.Version.Major + "." + KombineMain.Version.Minor + "." + KombineMain.Version.Build;
		}

		/// <summary>
		/// Returns the major and minor version numbers of the application as a string in the format "Major.Minor".
		/// </summary>
		/// <returns>A string representing the application's major and minor version numbers, separated by a period. For example,
		/// "2.5".</returns>
		public static string MkbVersionShort() {
			return KombineMain.Version.Major + "." + KombineMain.Version.Minor;
		}


		/// <summary>
		/// Returns the major version number.
		/// </summary>
		/// <returns>The major version</returns>
		public static int MkbMajorVersion() {
			return int.Parse(KombineMain.Version.Major);
		}

		/// <summary>
		/// Returns the minor version number.
		/// </summary>
		/// <returns>The minor version</returns>
		public static int MkbMinorVersion() {
			return int.Parse(KombineMain.Version.Minor);

		}

		/// <summary>
		/// Returns the najor+minor version as a hex value.
		/// </summary>
		/// <returns>The version</returns>
		public static int MkbHexVersion() {
			return KombineMain.Version.HexVersion;
		}


		/// <summary>
		/// Generates a build number string based on the current UTC time and the start of the current year.
		/// </summary>
		/// <remarks>The build number is calculated using the number of minutes since January 1st of the current year
		/// in UTC, prefixed with the last two digits of the given year. The default, 24, keeps the numbers of the callers
		/// written before the parameter; pass the current year (DateTime.UtcNow.Year) so the prefix follows it.</remarks>
		/// <param name="year">The year of the prefix: its last two digits are used, so 2026 and 26 both give "26". 24 by default.</param>
		/// <returns>A string representing the build number in the format "YYXXXXXX", where the numeric portion indicates the number of
		/// minutes elapsed since the start of the current year, zero-padded to six digits.</returns>
		public static string GenVersionBuildNumber(int year = 24) {
			DateTime currentTime = DateTime.UtcNow;
			long now = ((DateTimeOffset)currentTime).ToUnixTimeSeconds();
			// The start of the year in UTC, as the current time: a local start moved the count by the
			// offset of the zone, and around New Year took the local year with the UTC time
			DateTime currentYear = new DateTime(currentTime.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
			long yearStart = ((DateTimeOffset)currentYear).ToUnixTimeSeconds();
			long bn = now - yearStart;
			string buildNumber = (Math.Abs(year) % 100).ToString("D2") + (bn / 60).ToString("D6");
			return buildNumber;
		}

	}
}
