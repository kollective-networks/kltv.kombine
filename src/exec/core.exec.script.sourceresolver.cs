/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis;
using Kltv.Kombine.Api;

namespace Kltv.Kombine {

	/// <summary>
	/// 
	/// Compiles and executes a Kombine script
	/// Since is not correctly documented, some references has been taken from:
	/// https://www.strathweb.com/2016/06/implementing-custom-load-behavior-in-roslyn-scripting/
	/// 
	/// </summary>
	internal partial class KombineScript {

		/// <summary>
		/// 
		/// </summary>
		private class SourceResolver : SourceReferenceResolver {

			private string ScriptPath { get; set; } = string.Empty;


			public SourceResolver(string scriptPath) {
				ScriptPath = scriptPath;
			}


			/// <summary>
			/// 
			/// </summary>
			/// <param name="path"></param>
			/// <param name="baseFilePath"></param>
			/// <returns></returns>
			public override string? NormalizePath(string path, string? baseFilePath) {
				Msg.PrintMod("NormalizePath:"+path,".exec.script.sourceresolver", Msg.LogLevels.Debug);
				SourceFileResolver r = new SourceFileResolver(new string[0], AppContext.BaseDirectory);
				r.NormalizePath(path, baseFilePath);
				return null;
			}


			/// <summary>
			/// 
			/// </summary>
			/// <param name="resolvedPath"></param>
			/// <returns></returns>
			public override Stream OpenRead(string resolvedPath) {
				Msg.PrintMod("OpenRead:"+resolvedPath,".exec.script.sourceresolver", Msg.LogLevels.Debug);
				FileStream fs = new FileStream(resolvedPath, FileMode.Open, FileAccess.Read);
				return fs;
			}

			/// <summary>
			/// 
			/// </summary>
			/// <param name="resolvedPath"></param>
			/// <returns></returns>
			public override SourceText ReadText(string resolvedPath) {
				Msg.PrintMod("ReadText:"+resolvedPath,".exec.script.sourceresolver", Msg.LogLevels.Debug);
				// A module is referenced as an assembly, prepared before the compilation was created: nothing merges
				if (Modules.IsModule(resolvedPath))
					return SourceText.From("");

				// The minimum version the loaded file declares: an unsatisfied one fails the script before the compile
				string? versionError = null;
				try {
					versionError = KombineScript.CheckRequiredVersion(resolvedPath, File.ReadLines(resolvedPath).Take(40));
				} catch (Exception ex) {
					Msg.PrintWarningMod("Source cannot be read. Exception:"+ex.Message,".exec.script.sourceresolver", Msg.LogLevels.Verbose);
					return SourceText.From("");
				}
				if (versionError != null) {
					KombineMain.CurrentRunningScript?.VersionErrors.Add(versionError);
					return SourceText.From("");
				}
				try {
					using (Stream stream = OpenRead(resolvedPath)) {
						var source = SourceText.From(stream, null, SourceHashAlgorithm.Sha1, true, true);
						return Modules.ActiveSource(source);
					}
				} catch (Exception ex) {
					Msg.PrintWarningMod("Source cannot be read. Exception:"+ex.Message,".exec.script.sourceresolver", Msg.LogLevels.Verbose);
					return SourceText.From("");
				}
			}

			/// <summary>
			/// Resolve a source reference.
			/// We will resolve following an order (in case is relative):
			///
			/// IncludingFileDirectory (when baseFilePath is provided)
			/// ScriptDirectory
			/// CurrentDirectory
			/// Backtrace directories
			/// Tool directory
			/// Forward trace directories (disabled by default, -kforward)
			///
			/// In case the given path is absolute, we will just return it if it exists
			/// In case the given path is a URL, we will just return it.
			/// The resolved path is converted into an absolute path following the host os conventions.
			///
			/// </summary>
			/// <param name="path">The path and filename for the reference to be resolved</param>
			/// <param name="baseFilePath">The base file path in case is used.</param>
			/// <returns>The resolved path or null if cannot be resolved.</returns>
			public override string? ResolveReference(string path, string? baseFilePath) {
				// baseFilePath carries the file containing the reference when it comes from an
				// already loaded include (Roslyn sets the loaded tree path to the path we resolved).
				// For the root script it is null/empty because its tree is parsed without a path.
				string? baseDir = null;
				if (string.IsNullOrEmpty(baseFilePath) == false)
					baseDir = Path.GetDirectoryName(baseFilePath);
				string? resolvedPath = Folders.ResolveFilename(path, baseDir, ScriptPath);
				if (resolvedPath != null) {
					// One line per include on real compiles, behind verbose so normal builds stay quiet
					Msg.PrintMod("#load \"" + path + "\" -> " + resolvedPath, ".exec.script.sourceresolver", Msg.LogLevels.Verbose);
					// The dependency is already in the state: the pre pass of the loaded files recorded every one with its content hash
					return resolvedPath;
				}
				// The reason is collected for the failure report of the script; the compile errors that
				// follow are its consequence and are not shown
				string reason = Folders.LastResolveReason.Length > 0 ? Folders.LastResolveReason : "'" + path + "' could not be resolved";
				KombineScript? failing = KombineMain.CurrentRunningScript;
				if (failing != null)
					failing.ResolveErrors.Add("#load " + reason);
				Msg.PrintWarningMod("#load \"" + path + "\" could not be resolved.", ".exec.script.sourceresolver", Msg.LogLevels.Verbose);
				return null;
			}

			public override bool Equals(object? other) {
				// TODO: Even looks like is not used, we should implement it.
				throw new NotImplementedException();
			}

			public override int GetHashCode() {
				// TODO: Even looks like is not used, we should implement it.
				throw new NotImplementedException();
			}


		}
	}
}