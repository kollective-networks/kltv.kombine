/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

using Kltv.Kombine.Types;
using System.IO;
using SharpCompress.Common;
using SharpCompress.Common.Tar;
using SharpCompress.Writers.Tar;
using SharpCompress.Writers;
using SharpCompress.Readers;


namespace Kltv.Kombine.Api {

	public static partial class Compress{

		/// <summary>
		/// Tar compression methods.
		/// Failures are reported through the return value and LastError; nothing is printed at normal level.
		/// Every operation shows its progress through Compress.Progress unless silenced.
		/// </summary>
		public static class Tar {

			/// <summary>
			/// Tar compression types
			/// </summary>
			public enum TarCompressionType {
				/// <summary>
				/// No compression, just tar file
				/// </summary>
				None,
				/// <summary>
				/// .tar.gz extension
				/// </summary>
				Gzip,
				/// <summary>
				/// .tar.bz2 extension
				/// </summary>
				Bzip2,
				/// <summary>
				/// .tar.lz extension
				/// </summary>
				Lzma,
				/// <summary>
				/// .tar.xz extension. Extraction only: compressing with it fails with NotSupported.
				/// </summary>
				Lzma2,
			}

			/// <summary>
			/// Last failure of a Tar call. Reset at the start of every call, set when it fails.
			/// </summary>
			public static ApiError LastError { get; private set; } = ApiError.None;

			/// <summary>
			/// Records a failure and logs it at verbose level.
			/// </summary>
			private static bool Fail(ErrorCode code, string message, string source) {
				return Fail(new ApiError(code, message, source));
			}

			/// <summary>
			/// Records a failure from an exception and logs it at verbose level.
			/// </summary>
			private static bool Fail(Exception ex, string source) {
				return Fail(ApiError.From(ex, source));
			}

			/// <summary>
			/// Records a failure and logs it at verbose level.
			/// </summary>
			private static bool Fail(ApiError error) {
				LastError = error;
				Msg.PrintWarningMod(LastError.ToString(), ".compress.tar", Msg.LogLevels.Verbose);
				return false;
			}

			/// <summary>
			/// Removes a partially written archive after a failure, so nothing misleading is left behind.
			/// </summary>
			private static void RemovePartial(string outputFile) {
				try {
					if (File.Exists(outputFile))
						File.Delete(outputFile);
				} catch (Exception ex) {
					Msg.PrintWarningMod("Could not remove the partial archive: " + outputFile + " " + ex.Message, ".compress.tar", Msg.LogLevels.Verbose);
				}
			}

			/// <summary>
			/// Checks the output file against the overwrite option, deleting it when allowed.
			/// </summary>
			private static bool PrepareOutput(string outputFile, bool overwrite) {
				if (!Files.Exists(outputFile))
					return true;
				if (!overwrite)
					return Fail(ErrorCode.AlreadyExists, "The output file already exists and overwrite is disabled", outputFile);
				Msg.PrintMod("Overwriting file: " + outputFile, ".compress.tar", Msg.LogLevels.Verbose);
				if (!Files.Delete(outputFile))
					return Fail(ErrorCode.AccessDenied, "The existing output file could not be replaced: " + Files.LastError.Message, outputFile);
				return true;
			}

			/// <summary>
			/// Maps the compression type to the writer one. Lzma2 (xz) is extraction only.
			/// </summary>
			private static bool MapCompression(TarCompressionType compressionType, string outputFile, out CompressionType compType) {
				compType = CompressionType.None;
				switch (compressionType) {
					case TarCompressionType.None:
						compType = CompressionType.None;
						return true;
					case TarCompressionType.Gzip:
						compType = CompressionType.GZip;
						return true;
					case TarCompressionType.Bzip2:
						compType = CompressionType.BZip2;
						return true;
					case TarCompressionType.Lzma:
						compType = CompressionType.LZip;
						return true;
					default:
						return Fail(ErrorCode.NotSupported, "Lzma2 (.tar.xz) compression is not supported, only its extraction", outputFile);
				}
			}

			/// <summary>
			/// Compress a single folder into a tar file.
			/// </summary>
			/// <param name="folderPath">Folder to be compressed</param>
			/// <param name="outputFile">Output tar file</param>
			/// <param name="overwrite">If archive should be overwritten, default true</param>
			/// <param name="includeFolder">If true, include the folder in the tar file.</param>
			/// <param name="compressionType">Compression type, default gzip</param>
			/// <param name="showprogress">If the progress line should be shown. Null takes Compress.ShowProgress.</param>
			/// <returns>True if fine, false otherwise (see LastError).</returns>
			public static bool CompressFolder(string folderPath, string outputFile, bool overwrite = true, bool includeFolder = true, TarCompressionType compressionType = TarCompressionType.Gzip, bool? showprogress = null) {
				return CompressFolders(new string[] { folderPath }, outputFile, overwrite, includeFolder, compressionType, showprogress);
			}

			/// <summary>
			/// Compress a list of folders into a tar file.
			/// </summary>
			/// <param name="folderPaths">Folders to be compressed</param>
			/// <param name="outputFile">Output tar file</param>
			/// <param name="overwrite">If archive should be overwritten, default true</param>
			/// <param name="includeFolder">If true, include the given folders in the tar file and not only the folder contents an descentants.</param>
			/// <param name="compressionType">Compression type, default gzip</param>
			/// <param name="showprogress">If the progress line should be shown. Null takes Compress.ShowProgress.</param>
			/// <returns>True if fine, false otherwise (see LastError).</returns>
			public static bool CompressFolders(string[] folderPaths, string outputFile, bool overwrite = true, bool includeFolder = true, TarCompressionType compressionType = TarCompressionType.Gzip, bool? showprogress = null) {
				LastError = ApiError.None;
				Msg.PrintMod("Compressing folders: " + string.Join(", ", folderPaths), ".compress.tar", Msg.LogLevels.Verbose);
				// Validate everything before touching the output, so a failure leaves nothing behind
				foreach (string folderPath in folderPaths) {
					if (!Directory.Exists(folderPath))
						return Fail(ErrorCode.NotFound, "The folder to compress does not exist", folderPath);
				}
				if (!MapCompression(compressionType, outputFile, out CompressionType compType))
					return false;
				// The files are collected first: the totals feed the progress line
				List<ArchiveFile>? files = CollectFiles(folderPaths, includeFolder, out long totalBytes, out ApiError error);
				if (files == null)
					return Fail(error);
				if (!PrepareOutput(outputFile, overwrite))
					return false;
				ArchiveProgress progress = new ArchiveProgress(Reporter(showprogress), "file", "files");
				progress.Start("Compressing", outputFile, totalBytes, files.Count);
				try {
					using (var fs = new FileStream(outputFile, FileMode.Create)) {
						using (var tar = new TarWriter(fs, new TarWriterOptions(compType, true))) {
							foreach (ArchiveFile file in files) {
								Msg.PrintMod("Compressing file: " + file.Entry, ".compress.tar", Msg.LogLevels.Verbose);
								if (file.Entry.EndsWith('/'))
									tar.WriteDirectory(file.Entry, Directory.GetLastWriteTimeUtc(file.Path));
								else
									tar.Write(file.Entry, file.Path);
								progress.Entry(file.Size);
							}
						}
					}
					progress.Done();
					return true;
				} catch (System.Exception ex) {
					progress.Failed();
					RemovePartial(outputFile);
					return Fail(ex, outputFile);
				}
			}

			/// <summary>
			/// Compress a single file into a tar file.
			/// </summary>
			/// <param name="filePath">File to be compressed</param>
			/// <param name="outputFile">Output tar file</param>
			/// <param name="overwrite">If archive should be overwriten, default true</param>
			///	<param name="compressionType">Compression type, default gzip</param>
			/// <param name="showprogress">If the progress line should be shown. Null takes Compress.ShowProgress.</param>
			/// <returns>True if fine, false otherwise (see LastError).</returns>
			public static bool CompressFile(string filePath, string outputFile, bool overwrite = true, TarCompressionType compressionType = TarCompressionType.Gzip, bool? showprogress = null) {
				LastError = ApiError.None;
				Msg.PrintMod("Compressing file: " + filePath, ".compress.tar", Msg.LogLevels.Verbose);
				if (!Files.Exists(filePath))
					return Fail(ErrorCode.NotFound, "The file to compress does not exist", filePath);
				if (!MapCompression(compressionType, outputFile, out CompressionType compType))
					return false;
				if (!PrepareOutput(outputFile, overwrite))
					return false;
				long size = FileSize(filePath);
				ArchiveProgress progress = new ArchiveProgress(Reporter(showprogress), "file", "files");
				progress.Start("Compressing", outputFile, size, 1);
				try {
					using (var fs = new FileStream(outputFile, FileMode.Create)) {
						using (var tar = new TarWriter(fs, new TarWriterOptions(compType, true))) {
							tar.Write(Path.GetFileName(filePath), filePath);
							progress.Entry(size);
						}
					}
					progress.Done();
					return true;
				} catch (System.Exception ex) {
					progress.Failed();
					RemovePartial(outputFile);
					return Fail(ex, outputFile);
				}
			}

			/// <summary>
			/// Decompress a tar file into a folder. The folder is created if needed.
			/// Outside Windows the permissions of every file are restored from the archive (the executable
			/// bit of a tool). Symbolic links are created as links; on Windows, where a link needs a privilege
			/// (developer mode or elevation), as a copy of their target when the process may not create them.
			/// Hard links are extracted as copies. A link whose target leaves the destination folder is
			/// refused like any traversal entry.
			/// Entries that try to escape the destination folder (path traversal) are refused, a file that
			/// exists when overwrite is disabled is skipped, and the remaining entries are still extracted.
			/// Any skipped entry makes the call return false: AlreadyExists when only existing files were
			/// skipped, Failed otherwise.
			/// </summary>
			/// <param name="tarPath">Tar file to decompress</param>
			/// <param name="outputFolder">Output folder</param>
			/// <param name="overwrite">If existing files should be overwritten, default true</param>
			/// <param name="showprogress">If the progress line should be shown. Null takes Compress.ShowProgress.</param>
			/// <returns>True if every entry was extracted, false otherwise (see LastError).</returns>
			public static bool Decompress(string tarPath, string outputFolder, bool overwrite = true, bool? showprogress = null) {
				LastError = ApiError.None;
				Msg.PrintMod("Decompressing file: " + tarPath, ".compress.tar", Msg.LogLevels.Verbose);
				if (!Files.Exists(tarPath))
					return Fail(ErrorCode.NotFound, "The archive to decompress does not exist", tarPath);
				// The extraction library needs the destination folder to exist
				if (!Folders.Create(outputFolder))
					return Fail(ErrorCode.IoError, "The destination folder could not be created: " + Folders.LastError.Message, outputFolder);
				int failed = 0;
				int refused = 0;
				int existing = 0;
				// The reader is forward only and the archive may be compressed, so the number of entries is
				// unknown up front: the progress follows the position in the archive being read
				ArchiveProgress progress = new ArchiveProgress(Reporter(showprogress), "entry", "entries");
				try {
					using (var fs = new FileStream(tarPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
						progress.Start("Decompressing", tarPath, fs.Length, 0);
						ReaderOptions r = new SharpCompress.Readers.ReaderOptions();
						using (var tar = ReaderFactory.OpenReader(fs,r)) {
							ExtractionOptions exOp = new ExtractionOptions() { ExtractFullPath = true, Overwrite = overwrite };
							// The library hands the links over instead of writing them: created here, per platform
							exOp.SymbolicLinkHandler = (string destination, string linkTarget) => {
								switch (WriteLink(outputFolder, destination, linkTarget, overwrite)) {
									case LinkOutcome.Existing: existing++; break;
									case LinkOutcome.Refused: refused++; break;
									case LinkOutcome.Failed: failed++; break;
								}
							};
							string nextFileName = string.Empty;
							while (tar.MoveToNextEntry()) {
								// Skip pax global header
								if  ( (tar.Entry == null) || (tar.Entry.Key == null))
									continue;
								if (tar.Entry.Key.Contains("pax_global_header"))
									continue;
								// @PaxHeader contains attributes and also the filename is its bigger than 100 chars
								// It may contain multiple file names just to create empty folders
								if (tar.Entry.Key.Contains("@PaxHeader")) {
									// Stream the file to memory stream
									using (MemoryStream ms = new MemoryStream()) {
										tar.WriteEntryTo(ms);
										ms.Position = 0;
										// Read the memory stream
										using (StreamReader? sr = new StreamReader(ms)) {
											string? line;
											while ((line = sr.ReadLine()) != null) {
												if (line.Contains("path=")) {
													nextFileName = line.Substring(line.IndexOf("path=") + 5);
													if (nextFileName.EndsWith("/")) {
														// Is a empty folder. Create it
														string? folder = Path.GetDirectoryName(outputFolder + Path.DirectorySeparatorChar + nextFileName);
														if (folder != null)
															Folders.Create(folder);
														nextFileName = string.Empty;
													}
												}
											}
											sr.Close();
										}
										ms.Close();
									}
									continue;
								}
								progress.Position(fs.Position, fs.Length);
								try {
									if (!tar.Entry.IsDirectory) {
										// Beware, check the existence of a defined filename but also if it matches the entry
										if ( (nextFileName != string.Empty) && (nextFileName.StartsWith(tar.Entry.Key) ) ) {
											string longTarget = outputFolder + Path.DirectorySeparatorChar + nextFileName;
											// Safe-extract: refuse an entry whose (long) name escapes the destination folder (path traversal / zip-slip).
											if (!IsInsideOutputFolder(outputFolder, longTarget)) {
												Msg.PrintWarningMod("Refusing entry outside destination (path traversal): " + nextFileName, ".compress.tar", Msg.LogLevels.Verbose);
												refused++;
												nextFileName = string.Empty;
												continue;
											}
											string? folder = Path.GetDirectoryName(longTarget);
											if (folder != null)
												Folders.Create(folder);
											if (!overwrite && File.Exists(longTarget)) {
												Msg.PrintMod("Entry already exists, overwrite is disabled: " + nextFileName, ".compress.tar", Msg.LogLevels.Verbose);
												existing++;
											} else {
												Msg.PrintMod("Unpacking file (long): " + nextFileName, ".compress.tar", Msg.LogLevels.Verbose);
												tar.WriteEntryToFile(longTarget, exOp);
												if (tar.Entry.LinkTarget == null && !ApplyMode(longTarget, tar.Entry))
													failed++;
											}
											nextFileName = string.Empty;
										} else {
											string target = Path.Combine(outputFolder, tar.Entry.Key);
											if (!overwrite && File.Exists(target)) {
												Msg.PrintMod("Entry already exists, overwrite is disabled: " + tar.Entry.Key, ".compress.tar", Msg.LogLevels.Verbose);
												existing++;
											} else {
												Msg.PrintMod("Unpacking file: " + tar.Entry.Key, ".compress.tar", Msg.LogLevels.Verbose);
												tar.WriteEntryToDirectory(outputFolder, exOp);
												if (tar.Entry.LinkTarget == null && !ApplyMode(target, tar.Entry))
													failed++;
											}
										}
									} else {
										// If its a folder, just create it
										string dirTarget = outputFolder + Path.DirectorySeparatorChar + tar.Entry.Key;
										// Safe-extract: refuse a directory entry that escapes the destination folder.
										if (!IsInsideOutputFolder(outputFolder, dirTarget)) {
											Msg.PrintWarningMod("Refusing directory entry outside destination (path traversal): " + tar.Entry.Key, ".compress.tar", Msg.LogLevels.Verbose);
											refused++;
											continue;
										}
										Directory.CreateDirectory(dirTarget);
									}
								} catch (System.Exception ex) {
									// The library refuses traversal entries on its own path as well
									Msg.PrintWarningMod("Entry not extracted: " + tar.Entry.Key + " " + ex.Message, ".compress.tar", Msg.LogLevels.Verbose);
									failed++;
								}
							}
						}
					}
				} catch (System.Exception ex) {
					progress.Failed();
					return Fail(ex, tarPath);
				}
				if (refused > 0 || failed > 0 || existing > 0) {
					progress.Failed();
					return Fail(ExtractionError(refused, failed, existing, tarPath));
				}
				progress.Done();
				return true;
			}

			/// <summary>
			/// Restores the permissions of an extracted file from its entry, outside Windows, where the
			/// archive carries them (the executable bit of a tool). Nothing to do on Windows.
			/// </summary>
			/// <param name="path">The file written.</param>
			/// <param name="entry">Its entry.</param>
			/// <returns>True when set or not needed, false when the mode could not be set.</returns>
			private static bool ApplyMode(string path, IEntry entry) {
				if (!OperatingSystem.IsWindows()) {
					long mode = (entry as TarEntry)?.Mode ?? 0;
					if (mode == 0)
						return true;
					try {
						File.SetUnixFileMode(path, (UnixFileMode)(int)(mode & 0xFFF));
					} catch (Exception ex) {
						Msg.PrintWarningMod("Permissions not set: " + path + " " + ex.Message, ".compress.tar", Msg.LogLevels.Verbose);
						return false;
					}
				}
				return true;
			}

			/// <summary>The outcome of a link entry.</summary>
			private enum LinkOutcome { Written, Existing, Refused, Failed }

			/// <summary>
			/// Creates the link of an entry. A symbolic link names its target from its own folder and is
			/// created as a link; on Windows, where a link needs a privilege the process may not have, as
			/// a copy of its target when that exists. A hard link names its target from the root of the
			/// archive, an entry already extracted, and is created as a copy of it. The library does not
			/// tell the two apart: a target that exists from the root and not from the link folder is a
			/// hard link. A target that leaves the destination folder is refused.
			/// </summary>
			/// <param name="outputFolder">The destination folder of the extraction.</param>
			/// <param name="destination">The path of the link.</param>
			/// <param name="linkTarget">The target as the archive gives it.</param>
			/// <param name="overwrite">If something at the place of the link may be replaced.</param>
			/// <returns>What happened.</returns>
			private static LinkOutcome WriteLink(string outputFolder, string destination, string linkTarget, bool overwrite) {
				string linkFolder = Path.GetDirectoryName(destination) ?? outputFolder;
				string fromRoot = Path.GetFullPath(Path.Combine(outputFolder, linkTarget));
				string fromLink = Path.GetFullPath(Path.Combine(linkFolder, linkTarget));
				bool hard = !Path.IsPathRooted(linkTarget) && fromRoot != fromLink && File.Exists(fromRoot) && !File.Exists(fromLink);
				string resolved = hard ? fromRoot : fromLink;
				if (Path.IsPathRooted(linkTarget) || !IsInsideOutputFolder(outputFolder, resolved)) {
					Msg.PrintWarningMod("Refusing link outside destination (path traversal): " + destination + " -> " + linkTarget, ".compress.tar", Msg.LogLevels.Verbose);
					return LinkOutcome.Refused;
				}
				try {
					FileInfo place = new FileInfo(destination);
					if (place.Exists || Directory.Exists(destination) || place.LinkTarget != null) {
						if (!overwrite) {
							Msg.PrintMod("Entry already exists, overwrite is disabled: " + destination, ".compress.tar", Msg.LogLevels.Verbose);
							return LinkOutcome.Existing;
						}
						if (!RemoveLinkPlace(destination)) {
							Msg.PrintWarningMod("Link not created, a folder is in the way: " + destination, ".compress.tar", Msg.LogLevels.Verbose);
							return LinkOutcome.Failed;
						}
					}
					Directory.CreateDirectory(linkFolder);
					if (hard) {
						File.Copy(fromRoot, destination, true);
						Msg.PrintMod("Hard link extracted as a copy: " + destination + " -> " + linkTarget, ".compress.tar", Msg.LogLevels.Verbose);
						return LinkOutcome.Written;
					}
					try {
						// The target stays as the archive gives it, relative to the link, so the tree can move
						string target = OperatingSystem.IsWindows() ? linkTarget.Replace('/', '\\') : linkTarget;
						if (Directory.Exists(resolved))
							Directory.CreateSymbolicLink(destination, target);
						else
							File.CreateSymbolicLink(destination, target);
						Msg.PrintMod("Symbolic link created: " + destination + " -> " + linkTarget, ".compress.tar", Msg.LogLevels.Verbose);
						return LinkOutcome.Written;
					} catch (Exception ex) when (OperatingSystem.IsWindows() && File.Exists(resolved)) {
						// Without the privilege (developer mode or elevation) Windows refuses the link: a copy of the target serves instead
						File.Copy(resolved, destination, true);
						Msg.PrintMod("Symbolic link extracted as a copy, a link needs a privilege on Windows (" + ex.Message.Trim() + "): " + destination + " -> " + linkTarget, ".compress.tar", Msg.LogLevels.Verbose);
						return LinkOutcome.Written;
					}
				} catch (Exception ex) {
					Msg.PrintWarningMod("Link not created: " + destination + " -> " + linkTarget + " " + ex.Message, ".compress.tar", Msg.LogLevels.Verbose);
					return LinkOutcome.Failed;
				}
			}

			/// <summary>
			/// Removes what is at the place of a link: a file, or a link whatever it points to. A real
			/// folder is left alone.
			/// </summary>
			/// <returns>True when the place is free, false when a folder is in the way.</returns>
			private static bool RemoveLinkPlace(string destination) {
				FileInfo place = new FileInfo(destination);
				if (place.LinkTarget != null) {
					if (Directory.Exists(destination))
						Directory.Delete(destination);
					else
						File.Delete(destination);
					return true;
				}
				if (Directory.Exists(destination))
					return false;
				File.Delete(destination);
				return true;
			}
		}
	}
}
