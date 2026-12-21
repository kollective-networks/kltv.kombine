/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using System.Security.Cryptography;
using System.Text;
using Kltv.Kombine.Api;

namespace Kltv.Kombine {

	internal static class Cache {

		/// <summary>
		/// Base cache folder
		/// </summary>
		internal static string CacheFolder { get; private set; } = string.Empty;

		/// <summary>
		/// Folder for cached states (precompiled scripts)
		/// </summary>
		internal static string CacheStates { get; private set; } = string.Empty;

		/// <summary>
		/// Folder for downloaded scripts
		/// </summary>
		internal static string CacheScripts { get; private set; } = string.Empty;


		/// <summary>
		/// Cache actions. Execute cache related actions.
		/// </summary>
		/// <param name="args">Arguments for the action.</param>
		internal static int Action(string[] args) {
			if (args.Length == 0) {
				Msg.PrintErrorMod("No arguments specified. Exiting.", ".cache");
				return Constants.ExitCodeFailure;
			}
			if (args[0] == "clear") {
				Msg.Print("[*] Deleting all cache folders.");
				Folders.Delete(CacheFolder,true);
				return Constants.ExitCodeSuccess;
			}
			if (args[0] == "help") {
				Msg.BeginIndent();
				Msg.Print("");
				Msg.Print("kcache clear: Deletes all cache folders.");
				Msg.EndIndent();
				return Constants.ExitCodeSuccess;
			}
			Msg.PrintErrorMod("Unknown cache action: " + args[0], ".cache");
			return Constants.ExitCodeFailure;
		}


		/// <summary>
		/// Initializes the cache folders.
		/// </summary>
		internal static void Init() {
			// The cache lives in the application data folder of the user: %APPDATA% on Windows, $XDG_CONFIG_HOME
			// or ~/.config on Linux and macOS. On those, .NET returns an empty path while the folder does not exist
			// unless asked to create it; an empty path would put the cache in the working folder.
			try {
				string baseCacheFolder = System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData, System.Environment.SpecialFolderOption.Create);
				// Still none (no HOME): no cache rather than one relative to the working folder, or one in a shared
				// temporary folder where another user could leave the compiled states mkb loads
				if (string.IsNullOrEmpty(baseCacheFolder) || !Path.IsPathRooted(baseCacheFolder))
					throw new InvalidOperationException("the application data folder of the user cannot be found" + (OperatingSystem.IsWindows() ? " (APPDATA)" : " (set HOME, or XDG_CONFIG_HOME)"));
				CacheFolder = Path.GetFullPath(Path.Combine(baseCacheFolder, Constants.Cache_Folder));
				if (!Directory.Exists(CacheFolder))
					Directory.CreateDirectory(CacheFolder);
				CacheStates = Path.GetFullPath(Path.Combine(baseCacheFolder, Constants.Cache_States));
				if (!Directory.Exists(CacheStates))
					Directory.CreateDirectory(CacheStates);
				CacheScripts = Path.GetFullPath(Path.Combine(baseCacheFolder, Constants.Cache_Scripts));
				if (!Directory.Exists(CacheScripts))
					Directory.CreateDirectory(CacheScripts);
			} catch (Exception ex){
				// This is a fatal error, we can't continue without the cache folder
				Msg.PrintErrorMod("Failed to fetch/Create cache folder: "+ ex.Message,".cache");
				Msg.Deinitialize();
				Environment.Exit(Constants.ExitCodeFailure);
			}
		}

		/// <summary>
		/// Returns if the script has a state in the cache. Whether the state is still valid is decided
		/// by its content: the script hash and the hashes of the loaded files it records.
		/// </summary>
		/// <param name="scriptname">Scriptname to check on the cache.</param>
		/// <returns>True if there is a state. False otherwise.</returns>
		internal static bool IsScriptCached(string scriptname) {
			string filename = ConvertFilename(scriptname);
			Msg.PrintMod("Trying to fetch this: "+filename+" from cache.", ".cache", Msg.LogLevels.Debug);
			if (!Files.Exists(filename)) {
				Msg.PrintMod(filename + " does not exists in cache.", ".cache", Msg.LogLevels.Debug);
				return false;
			}
			return true;
		}

		/// <summary>
		/// The state file of a module (a loaded file with "#pragma kombine module"): one per full path,
		/// in the states folder, named by the hash of the path with the module extension.
		/// </summary>
		/// <param name="modulepath">The full path of the module file.</param>
		/// <returns>The state file name including the cache path.</returns>
		internal static string ConvertModuleFilename(string modulepath) {
			byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(PathKey(Path.GetFullPath(modulepath))));
			StringBuilder sb = new StringBuilder();
			foreach (byte b in hash)
				sb.Append(b.ToString("x2"));
			return Path.GetFullPath(Path.Combine(CacheStates, sb + Constants.Ext_Module));
		}

		/// <summary>
		/// Returns if the script is cached and it could be used.
		/// </summary>
		/// <param name="includename">URI for the script to lookup in the cache</param>
		/// <returns>true if we've one copy there. false otherwise</returns>
		internal static bool IsIncludeCached(string includename){
			string filename = ConvertFilename(includename,true);
			if (Files.Exists(filename)) {
				return true;
			}
			return false;
		}

		/// <summary>
		/// Get the include name from the cache to be used in source resolver.
		/// </summary>
		/// <param name="includename">URI for the script</param>
		/// <returns>filename to use</returns>
		internal static string GetIncludeCached(string includename){
			string filename = ConvertFilename(includename,true);
			return filename;
		}

		/// <summary>
		/// Set the include in the cache.
		/// </summary>
		/// <param name="includename">URI origin of the script.</param>
		/// <param name="content">Content of the script</param>
		/// <returns>The filename used to store it on the cache or empty if error.</returns>
		internal static string SetIncludeCached(string includename, string content){
			string filename = ConvertFilename(includename,true);
			if (Files.WriteTextFile(filename,content) == false){
				Msg.PrintErrorMod("Failed to save include to cache: "+includename,".cache",Msg.LogLevels.Verbose);
				return string.Empty;
			}
			return filename;
		}


		/// <summary>
		/// Load a cached script.
		/// </summary>
		/// <param name="scriptname">Filename for the script to be loaded.</param>
		/// <returns>A byte array with the contents or null if failed.</returns>
		internal static byte[]? LoadScriptCached(string scriptname) {
			string filename = ConvertFilename(scriptname);
			try {
				byte[] result = File.ReadAllBytes(filename);
				return result;
			} catch (Exception ex) {
				Msg.PrintErrorMod("Failed to load cached script: "+ex.Message,".cache",Msg.LogLevels.Verbose);
				return null;
			}
		}

		/// <summary>
		/// Saves a cached script.
		/// </summary>
		/// <param name="scriptname">Filename for the script to be saved</param>
		/// <param name="content">Byte array with the contents.</param>
		/// <returns>True if saving was okey. False otherwise.</returns>
		internal static bool SaveScriptCached(string scriptname, byte[] content) {
			string filename = ConvertFilename(scriptname);
			try {
				File.WriteAllBytes(filename, content);
				return true;
			} catch (Exception ex) {
				Msg.PrintErrorMod("Failed to save cached script: " + ex.Message, ".cache",Msg.LogLevels.Verbose);
				return false;
			}
		}


		/// <summary>
		/// Converts the given scriptname into a filename for the cache.
		/// </summary>
		/// <param name="scriptname">Script name to be converted</param>
		/// <param name="include">If true, the filename indicates cached include. Script object otherwise.</param>
		/// <returns>The resulting name including cache path</returns>
		internal static string ConvertFilename(string scriptname,bool include = false) {
			// since we want a hash of the scriptname no matter if its invoked
			// as relative path, absolute or just the name, we will use the complete filename
			// as the key for the cache.
			// URLs are used as they come: the key must be the origin itself, no matter from
			// which folder the script is executed, so remote scripts are cached per origin.
			if (!(scriptname.StartsWith("http://") || scriptname.StartsWith("https://")))
				scriptname = PathKey(Path.GetFullPath(scriptname));
			StringBuilder sb = new StringBuilder();
			byte[] GetHash;
			using (HashAlgorithm algorithm = SHA256.Create()) {
				GetHash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(scriptname));
			}
			foreach (byte b in GetHash)
				sb.Append(b.ToString("X2").ToLower());
			string hashedName;
			string filename;
			if (include){
				hashedName = sb + Constants.Ext_IncludeCache;
				filename  = Path.Combine(CacheScripts, hashedName);
			} else {
				hashedName = sb + Constants.Ext_Compiled;
				filename  = Path.Combine(CacheStates, hashedName);
			}
			return Path.GetFullPath(filename);
		}

		/// <summary>
		/// The key of a full path for a cache name: in lower case on Windows, where the file system
		/// ignores the case, so one script named with another casing finds its cache; as it is elsewhere.
		/// </summary>
		/// <param name="full">The full path.</param>
		/// <returns>The key to hash.</returns>
		private static string PathKey(string full) {
			return OperatingSystem.IsWindows() ? full.ToLowerInvariant() : full;
		}

	}
}
