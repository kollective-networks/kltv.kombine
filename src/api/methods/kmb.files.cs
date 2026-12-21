/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using Kltv.Kombine.Types;

namespace Kltv.Kombine.Api {
	/// <summary>
	/// All the file related functionality.
	/// Failures are reported through the return value and LastError; nothing is printed at normal level.
	/// </summary>
	public static class Files {

		/// <summary>
		/// Last failure of a Files call. Reset at the start of every call, set when it fails.
		/// Exists never sets it: false is the answer.
		/// </summary>
		public static ApiError LastError { get; private set; } = ApiError.None;

		/// <summary>
		/// Records a failure and logs it at verbose level.
		/// </summary>
		private static bool Fail(ErrorCode code, string message, string source) {
			LastError = new ApiError(code, message, source);
			Msg.PrintWarningMod(LastError.ToString(), ".files", Msg.LogLevels.Verbose);
			return false;
		}

		/// <summary>
		/// Records a failure from an exception and logs it at verbose level.
		/// </summary>
		private static bool Fail(Exception ex, string source) {
			LastError = ApiError.From(ex, source);
			Msg.PrintWarningMod(LastError.ToString(), ".files", Msg.LogLevels.Verbose);
			return false;
		}

		/// <summary>
		/// Check if the file exists
		/// </summary>
		/// <param name="Filename">Filename to check</param>
		/// <returns>True if exists, false otherwise</returns>
		static public bool Exists(KValue Filename) {
			if (FSAPI.FileExists(Filename))
				return true;
			return false;
		}

		/// <summary>
		/// Read a text file into a single KValue
		/// </summary>
		/// <param name="Filename">Filename to be fetched</param>
		/// <param name="ExitIfError">If the script should exit if the file is missing / trigers error. Default false</param>
		/// <returns>A KValue with the file contents, or empty on failure (see LastError).</returns>
		static public KValue ReadTextFile(KValue Filename,bool ExitIfError = false) {
			LastError = ApiError.None;
			if (string.IsNullOrEmpty(Filename)) {
				if (ExitIfError) {
					Msg.PrintAndAbortMod("The requested filename to read is invalid: "+Filename, ".files");
				}
				Fail(ErrorCode.InvalidArgument, "The filename to read is empty", Filename);
				return string.Empty;
			}
			string content = FSAPI.ReadTextFile(Filename, ExitIfError);
			if (FSAPI.LastError.IsError)
				LastError = FSAPI.LastError;
			return content;
		}

		/// <summary>
		/// Writes a text file with the given content
		/// </summary>
		/// <param name="Filename">Filename to use</param>
		/// <param name="Contents">Contents to be written</param>
		/// <param name="ExitIfError">If it should automaticallty quit on error, default false.</param>
		/// <returns>Returns true if okey, false otherwise (see LastError).</returns>
		static public bool WriteTextFile(KValue Filename, KValue Contents,bool ExitIfError = false) {
			LastError = ApiError.None;
			if (string.IsNullOrEmpty(Filename)) {
				if (ExitIfError) {
					Msg.PrintAndAbortMod("The requested filename to write is invalid: "+Filename, ".files");
				}
				return Fail(ErrorCode.InvalidArgument, "The filename to write is empty", Filename);
			}
			if (FSAPI.WriteTextFile(Filename, Contents, ExitIfError))
				return true;
			LastError = FSAPI.LastError;
			return false;
		}


		/// <summary>
		/// Returns the modification time of the given file
		/// </summary>
		/// <param name="Filename">File to inspect</param>
		/// <returns>The modified time in UTC zone in seconds, or 0 for a missing file (see LastError).</returns>
		static public long GetModifiedTime(KValue Filename) {
			LastError = ApiError.None;
			long time = FSAPI.GetModifiedTimeUTC(Filename);
			if (FSAPI.LastError.IsError)
				LastError = FSAPI.LastError;
			return time;
		}

		/// <summary>
		/// Renames a file.
		/// With overwrite, an existing destination is replaced in one step: on the same volume a reader
		/// sees either the old file or the new one, never a part of it. That is how a file is written
		/// safely: write a temporary file next to it, then rename it over the file. A read-only
		/// destination is cleared first, and a destination still in use is retried for about two seconds.
		/// </summary>
		/// <param name="oldFilename">The current name of the file.</param>
		/// <param name="newFilename">The new name for the file.</param>
		/// <param name="overwrite">Replace the destination when it exists, default false.</param>
		/// <returns>True if the file was successfully renamed, false otherwise (see LastError).</returns>
		static public bool Rename(KValue oldFilename, KValue newFilename, bool overwrite = false) {
			LastError = ApiError.None;
			if (!FSAPI.FileExists(oldFilename))
				return Fail(ErrorCode.NotFound, "The file to rename does not exist", oldFilename);
			bool exists = FSAPI.FileExists(newFilename);
			if (exists && !overwrite)
				return Fail(ErrorCode.AlreadyExists, "The destination file already exists", newFilename);
			try {
				if (exists) {
					FileInfo destination = new FileInfo(newFilename);
					if (!Folders.IsLink(destination))
						Folders.ClearReadOnly(destination);
				}
				Folders.Retry(() => File.Move(oldFilename, newFilename, overwrite), new Folders.RetryBudget(), false);
				return true;
			} catch (Exception ex) {
				return Fail(ex, oldFilename);
			}
		}

		/// <summary>
		/// Move a file from one location to another.
		/// With overwrite, an existing destination is replaced in one step (see Rename).
		/// </summary>
		/// <param name="oldFilename">Current filename.</param>
		/// <param name="newFilename">New filename and location.</param>
		/// <param name="overwrite">Replace the destination when it exists, default false.</param>
		/// <returns>True if okey, false othewise (see LastError).</returns>
		static public bool Move(KValue oldFilename, KValue newFilename, bool overwrite = false) {
			return Rename(oldFilename, newFilename, overwrite);
		}

		/// <summary>
		/// Deletes a file. A read-only file is cleared first, and a file still in use is retried for about
		/// two seconds. A symbolic link is deleted as a link: its target stays.
		/// </summary>
		/// <param name="Filename">File to be deleted.</param>
		/// <returns>True if okey, false otherwise (see LastError).</returns>
		static public bool Delete(KValue Filename) {
			LastError = ApiError.None;
			if (!FSAPI.FileExists(Filename))
				return Fail(ErrorCode.NotFound, "The file to delete does not exist", Filename);
			try {
				FileInfo file = new FileInfo(Filename);
				if (!Folders.IsLink(file))
					Folders.ClearReadOnly(file);
				Folders.Retry(() => File.Delete(file.FullName), new Folders.RetryBudget());
				return true;
			} catch (Exception ex) {
				return Fail(ex, Filename);
			}
		}

		/// <summary>
		/// Returns the size of a given file.
		/// </summary>
		/// <param name="Filename">Filename.</param>
		/// <returns>The filesize or -1 if invalid (see LastError).</returns>
		static public long GetFileSize(KValue Filename) {
			LastError = ApiError.None;
			long size = FSAPI.GetFileSize(Filename);
			if (FSAPI.LastError.IsError)
				LastError = FSAPI.LastError;
			return size;
		}

		/// <summary>
		/// Sets or clears the executable bits of a file (user, group and others): what a downloaded or
		/// copied tool needs to run on Linux and macOS. Nothing to do on Windows, where it returns true.
		/// </summary>
		/// <param name="Filename">File to change.</param>
		/// <param name="executable">True, the default, sets the bits; false clears them.</param>
		/// <returns>True if okey or nothing to do, false otherwise (see LastError).</returns>
		static public bool SetExecutable(KValue Filename, bool executable = true) {
			LastError = ApiError.None;
			if (!FSAPI.FileExists(Filename))
				return Fail(ErrorCode.NotFound, "The file to make executable does not exist", Filename);
			if (!OperatingSystem.IsWindows()) {
				try {
					UnixFileMode mode = File.GetUnixFileMode(Filename);
					UnixFileMode bits = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
					File.SetUnixFileMode(Filename, executable ? mode | bits : mode & ~bits);
				} catch (Exception ex) {
					return Fail(ex, Filename);
				}
			}
			return true;
		}

		/// <summary>
		/// Copy a file.
		/// </summary>
		/// <param name="source">Source file.</param>
		/// <param name="destination">Destination file.</param>
		/// <param name="newerOnly">Copy only if source is newer, default true.</param>
		/// <returns>true if the copy was okey or the file on destination is newer, false otherwise (see LastError).</returns>
		static public bool Copy(KValue source, KValue destination,bool newerOnly = true) {
			LastError = ApiError.None;
			if (!FSAPI.FileExists(source))
				return Fail(ErrorCode.NotFound, "The file to copy does not exist", source);
			try {
				if (newerOnly) {
					if (FSAPI.FileExists(destination)) {
						if (FSAPI.GetModifiedTimeUTC(source) <= FSAPI.GetModifiedTimeUTC(destination)) {
							Msg.PrintMod("The file to copy is older than the destination: " + source, ".files", Msg.LogLevels.Verbose);
							return true;
						}
					}
				}
				// Overwrite the destination: incremental copies must be able to update older files
				File.Copy(source, destination, true);
				return true;
			} catch (Exception ex) {
				return Fail(ex, source);
			}
		}

		/// <summary>
		/// The algorithms of Hash and Verify. Sha1 and Md5 only match old published checksums: they are
		/// no security check, a file can be made to match them.
		/// </summary>
		public enum HashAlgorithm {
			/// <summary>SHA-256, the default.</summary>
			Sha256,
			/// <summary>SHA-512.</summary>
			Sha512,
			/// <summary>SHA-1: old checksums only, no security check.</summary>
			Sha1,
			/// <summary>MD5: old checksums only, no security check.</summary>
			Md5
		}

		/// <summary>
		/// The hash of a file, read in blocks, as lower case hex.
		/// </summary>
		/// <param name="Filename">File to hash.</param>
		/// <param name="Algorithm">Algorithm, SHA-256 by default.</param>
		/// <returns>The hash, or empty on failure (see LastError: NotFound, IoError, AccessDenied).</returns>
		static public string Hash(KValue Filename, HashAlgorithm Algorithm = HashAlgorithm.Sha256) {
			LastError = ApiError.None;
			string file = Filename.ToString();
			if (string.IsNullOrEmpty(file)) {
				Fail(ErrorCode.InvalidArgument, "The filename to hash is empty", file);
				return string.Empty;
			}
			if (!FSAPI.FileExists(file)) {
				Fail(ErrorCode.NotFound, "The file to hash does not exist", file);
				return string.Empty;
			}
			try {
				using FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
				byte[] digest = Algorithm switch {
					HashAlgorithm.Sha512 => System.Security.Cryptography.SHA512.HashData(stream),
					HashAlgorithm.Sha1 => System.Security.Cryptography.SHA1.HashData(stream),
					HashAlgorithm.Md5 => System.Security.Cryptography.MD5.HashData(stream),
					_ => System.Security.Cryptography.SHA256.HashData(stream)
				};
				return Convert.ToHexString(digest).ToLowerInvariant();
			} catch (Exception ex) {
				Fail(ex, file);
				return string.Empty;
			}
		}

		/// <summary>
		/// Checks a file against the hash expected of it, a pinned download for instance. The expected
		/// value is hex, in any case, with blanks around it ignored; it may carry the name of the
		/// algorithm as a prefix ("sha256:...") or be a line of a checksum file ("hash  name": the first
		/// word is taken). An empty value, or one that is not hex of the length of the algorithm, is an
		/// invalid argument: a missing pin is refused, and a mistyped one is not taken for a file that
		/// changed. The file is kept on a mismatch unless DeleteIfDifferent is given.
		/// </summary>
		/// <param name="Filename">File to check.</param>
		/// <param name="Expected">The hash expected.</param>
		/// <param name="Algorithm">Algorithm, SHA-256 by default.</param>
		/// <param name="DeleteIfDifferent">Delete the file when its hash is not the expected one, so no file that failed is left behind.</param>
		/// <param name="ExitIfError">Abort the script with the reason when the check does not pass.</param>
		/// <returns>True when the hash is the expected one. False otherwise (see LastError: Different with both hashes, InvalidArgument, NotFound).</returns>
		static public bool Verify(KValue Filename, string Expected, HashAlgorithm Algorithm = HashAlgorithm.Sha256, bool DeleteIfDifferent = false, bool ExitIfError = false) {
			LastError = ApiError.None;
			string file = Filename.ToString();
			string expected = ExpectedHash(Expected, Algorithm);
			if (expected.Length == 0) {
				Fail(ErrorCode.InvalidArgument, "The expected " + HashName(Algorithm) + " is empty or not " + HashLength(Algorithm) + " hex digits: \"" + (Expected ?? string.Empty).Trim() + "\"", file);
			} else {
				string actual = Hash(file, Algorithm);
				if (actual.Length > 0) {
					if (actual == expected)
						return true;
					Fail(ErrorCode.Different, "The " + HashName(Algorithm) + " differs: expected " + expected + ", got " + actual, file);
					if (DeleteIfDifferent) {
						ApiError mismatch = LastError;
						bool deleted = Delete(file);
						LastError = deleted ? mismatch : new ApiError(ErrorCode.Different, mismatch.Message + "; the file could not be deleted: " + LastError.Message, file);
					}
				}
			}
			if (ExitIfError)
				Msg.PrintAndAbortMod(LastError.ToString(), ".files");
			return false;
		}

		/// <summary>
		/// The expected hash reduced to lower case hex, or empty when it is not a hash of the algorithm.
		/// </summary>
		private static string ExpectedHash(string? value, HashAlgorithm algorithm) {
			string text = (value ?? string.Empty).Trim();
			// A line of a checksum file: the hash is the first word
			int blank = text.IndexOfAny(new[] { ' ', '\t' });
			if (blank > 0)
				text = text.Substring(0, blank);
			// The name of the algorithm as a prefix
			string prefix = algorithm.ToString() + ":";
			if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				text = text.Substring(prefix.Length);
			text = text.ToLowerInvariant();
			if (text.Length != HashLength(algorithm) || !text.All(Uri.IsHexDigit))
				return string.Empty;
			return text;
		}

		/// <summary>The length in hex digits of a hash of the algorithm.</summary>
		private static int HashLength(HashAlgorithm algorithm) {
			return algorithm switch {
				HashAlgorithm.Sha512 => 128,
				HashAlgorithm.Sha1 => 40,
				HashAlgorithm.Md5 => 32,
				_ => 64
			};
		}

		/// <summary>The name of the algorithm in the messages.</summary>
		private static string HashName(HashAlgorithm algorithm) {
			return algorithm switch {
				HashAlgorithm.Sha512 => "SHA-512",
				HashAlgorithm.Sha1 => "SHA-1",
				HashAlgorithm.Md5 => "MD5",
				_ => "SHA-256"
			};
		}

		/// <summary>
		/// File Comparing Options
		/// </summary>
		public enum CompareOptions  {
			CompareSize = 0x00000000,
			CompareTime = 0x00000001,
			CompareContents = 0x00000002
		}

		/// <summary>
		/// Compare two files using the comparisson specified in Options.
		/// When the files differ, LastError says what differed (Different); when one of them is
		/// missing, LastError says which one (NotFound).
		/// </summary>
		/// <param name="first">First file to compare</param>
		/// <param name="second">Second file to compare</param>
		/// <param name="Options">Comparing options. By default is compared by size.</param>
		/// <returns>True if both files are equal. False otherwise (see LastError)</returns>
		static public bool Compare(KValue first,KValue second,CompareOptions Options = CompareOptions.CompareSize) {
			LastError = ApiError.None;
			if (!FSAPI.FileExists(first))
				return Fail(ErrorCode.NotFound, "The file to compare does not exist", first);
			if (!FSAPI.FileExists(second))
				return Fail(ErrorCode.NotFound, "The file to compare does not exist", second);
			try {
				//
				// Size comparisson (always executed)
				FileInfo fsource = new FileInfo(first);
				FileInfo fdest = new FileInfo(second);
				if (fsource.Length != fdest.Length)
					return Fail(ErrorCode.Different, "The sizes differ (" + fsource.Length + " and " + fdest.Length + " bytes)", first + " | " + second);
				//
				// Modified time comparisson.
				if (Options.HasFlag(CompareOptions.CompareTime)) {
					if (fsource.LastWriteTime.Equals(fdest.LastWriteTime) == false)
						return Fail(ErrorCode.Different, "The modified times differ", first + " | " + second);
				}
				//
				// Content comparisson.
				if (Options.HasFlag(CompareOptions.CompareContents)) {
					const int BYTES_TO_READ = sizeof(Int64);
					int iterations = (int)Math.Ceiling((double)fsource.Length / BYTES_TO_READ);
					using (FileStream fs1 = fsource.OpenRead())
					using (FileStream fs2 = fdest.OpenRead()) {
						byte[] one = new byte[BYTES_TO_READ];
						byte[] two = new byte[BYTES_TO_READ];

						for (int i = 0; i < iterations; i++) {
							// ReadAtLeast returns the real byte count (a stream read may return fewer bytes
							// than requested); compare only the bytes actually read so a final short block
							// cannot match on stale buffer contents.
							int read1 = fs1.ReadAtLeast(one, BYTES_TO_READ, throwOnEndOfStream: false);
							int read2 = fs2.ReadAtLeast(two, BYTES_TO_READ, throwOnEndOfStream: false);
							if (read1 != read2 || !one.AsSpan(0, read1).SequenceEqual(two.AsSpan(0, read2)))
								return Fail(ErrorCode.Different, "The contents differ", first + " | " + second);
						}
					}
				}
				return true;
			} catch (Exception ex) {
				return Fail(ex, first + " | " + second);
			}
		}

	}
}
