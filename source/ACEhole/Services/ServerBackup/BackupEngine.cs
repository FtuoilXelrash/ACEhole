using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace ACEhole
{
    public static class BackupEngine
    {
        private const string StampFormat    = "MM-dd-yyyy_HH-mm-ss";
        private const long   MaxJobLogBytes = 1024 * 1024;

        public static string SafeName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = (name ?? "").Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            var safe = new string(chars).Trim('.', ' ');
            return safe.Length == 0 ? "Backup" : safe;
        }

        public static string JobFolder(BackupJob job) => Path.Combine(job.Destination, SafeName(job.Name));

        public static string JobLog(BackupJob job) => Path.Combine(job.Destination, SafeName(job.Name) + ".log");

        public static string FormatSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double size = bytes;
            int unit = 0;
            while (size >= 1024 && unit < units.Length - 1)
            {
                size /= 1024;
                unit++;
            }
            return unit == 0 ? $"{bytes} B" : $"{size:N1} {units[unit]}";
        }

        public static BackupResult Run(BackupJob job, BackupPlan plan, IProgress<string> progress, CancellationToken ct)
        {
            var watch = Stopwatch.StartNew();
            var result = new BackupResult();
            string temporary = null;

            try
            {
                var safe = SafeName(job.Name);
                var destination = BackupPlan.Normal(job.Destination);
                var jobFolder = Path.Combine(destination, safe);
                Directory.CreateDirectory(jobFolder);
                RemoveUnfinished(jobFolder, safe);

                var final = NextPath(jobFolder, safe);
                temporary = final + ".tmp";
                var excludes = job.Excludes.Where(e => !string.IsNullOrWhiteSpace(e)).Select(Matcher).ToList();

                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var database in plan.Databases)
                    {
                        ct.ThrowIfCancellationRequested();
                        progress?.Report($"Dumping database {database.Database}...");

                        var name = SafeName(database.Database);
                        var unique = name;
                        for (int i = 2; !names.Add(unique); i++) unique = $"{name}_{i}";

                        var entry = archive.CreateEntry($"databases/{unique}.sql", CompressionLevel.Optimal);
                        using (var output = entry.Open())
                            DatabaseDump.Run(plan.DumpTool, database, output, ct);

                        result.Databases++;
                    }

                    foreach (var source in plan.Sources)
                    {
                        progress?.Report($"Copying {source.Folder}...");
                        AddFolder(archive, source, source.UseExcludes ? excludes : new List<Regex>(),
                            new[] { jobFolder, destination }, result, progress, ct);
                    }
                }

                File.Move(temporary, final);
                temporary = null;

                result.ZipPath = final;
                result.Bytes = new FileInfo(final).Length;
                result.Success = true;
                result.Removed = ApplyRetention(job, jobFolder, safe, final);

                var parts = new List<string>();
                if (result.Databases > 0) parts.Add($"{result.Databases} database{(result.Databases == 1 ? "" : "s")}");
                if (plan.Sources.Count > 0) parts.Add($"{result.Files} file{(result.Files == 1 ? "" : "s")}");
                parts.Add(FormatSize(result.Bytes));
                if (result.Skipped > 0) parts.Add($"{result.Skipped} skipped");
                if (result.Removed > 0) parts.Add($"{result.Removed} old removed");
                result.Message = string.Join(", ", parts);
            }
            catch (OperationCanceledException)
            {
                result.Cancelled = true;
                result.Message = "Cancelled";
            }
            catch (BackupException ex)
            {
                result.Message = ex.Message;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                result.Message = ex.Message;
            }
            finally
            {
                if (temporary != null) Delete(temporary);
                result.Duration = watch.Elapsed;
            }

            return result;
        }

        private static void AddFolder(ZipArchive archive, BackupSource source, List<Regex> excludes, string[] backupFolders,
                                      BackupResult result, IProgress<string> progress, CancellationToken ct)
        {
            var root = BackupPlan.Normal(source.Folder);
            var skip = new HashSet<string>(source.SkipFolders.Select(BackupPlan.Normal), StringComparer.OrdinalIgnoreCase);
            foreach (var folder in backupFolders) skip.Add(folder);

            var pending = new Stack<string>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var directory = pending.Pop();
                List<string> folders;
                List<string> files;

                try
                {
                    folders = Directory.EnumerateDirectories(directory).ToList();
                    files = Directory.EnumerateFiles(directory).ToList();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    if (directory == root) throw new BackupException($"{root} could not be read: {ex.Message}");
                    result.Skipped++;
                    result.SkippedFiles.Add(directory + " (folder)");
                    continue;
                }

                if (!source.DatFilesOnly)
                {
                    var relative = Path.GetRelativePath(root, directory).Replace('\\', '/');
                    if (relative != ".") archive.CreateEntry($"{source.Prefix}/{relative}/");

                    foreach (var folder in folders)
                    {
                        if (skip.Contains(BackupPlan.Normal(folder))) continue;
                        if (IsExcluded(excludes, Path.GetFileName(folder), Path.GetRelativePath(root, folder))) continue;
                        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                        pending.Push(folder);
                    }
                }

                bool skipDats = source.SkipDatsIn != null && BackupPlan.Same(directory, source.SkipDatsIn);

                foreach (var file in files)
                {
                    ct.ThrowIfCancellationRequested();
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    bool isDat = file.EndsWith(".dat", StringComparison.OrdinalIgnoreCase);

                    if (source.DatFilesOnly && !isDat) continue;
                    if (skipDats && isDat) continue;
                    if (IsExcluded(excludes, Path.GetFileName(file), relative)) continue;

                    try
                    {
                        using var input = new FileStream(file, FileMode.Open, FileAccess.Read,
                            FileShare.ReadWrite | FileShare.Delete);
                        var entry = archive.CreateEntry($"{source.Prefix}/{relative}",
                            isDat ? CompressionLevel.Fastest : CompressionLevel.Optimal);
                        entry.LastWriteTime = Clamp(File.GetLastWriteTime(file));
                        using var output = entry.Open();
                        Copy(input, output, ct);
                        result.Files++;
                        if (result.Files % 200 == 0) progress?.Report($"Copying {root}: {result.Files} files...");
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        result.Skipped++;
                        result.SkippedFiles.Add(file);
                    }
                }
            }
        }

        private static void Copy(Stream input, Stream output, CancellationToken ct)
        {
            var buffer = new byte[1 << 17];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
            }
        }

        public static void AppendJobLog(BackupJob job, BackupResult result)
        {
            if (string.IsNullOrWhiteSpace(job.Destination) || !Directory.Exists(job.Destination)) return;

            var path = JobLog(job);
            var status = result.Success ? "OK" : result.Cancelled ? "CANCELLED" : "FAILED";
            var detail = result.Success
                ? $"{Path.GetFileName(result.ZipPath)}  {result.Message}, {result.Duration.TotalSeconds:N1} s"
                : result.Message;

            var lines = new List<string> { $"{DateTime.Now:MM-dd-yyyy HH:mm:ss}  {status,-9}  {detail}" };
            lines.AddRange(result.SkippedFiles.Take(20).Select(s => "    skipped: " + s));
            if (result.SkippedFiles.Count > 20) lines.Add($"    ... and {result.SkippedFiles.Count - 20} more skipped");

            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxJobLogBytes)
                {
                    var all = File.ReadAllLines(path);
                    File.WriteAllLines(path, all.Skip(all.Length / 2));
                }
                File.AppendAllLines(path, lines);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        public static int ApplyRetention(BackupJob job, string folder, string safe, string keepPath)
        {
            if (job.KeepDays <= 0 && job.KeepCount <= 0) return 0;

            var stamped = new Regex("^" + Regex.Escape(safe) + @"_(\d{2}-\d{2}-\d{4}_\d{2}-\d{2}-\d{2})\.zip$", RegexOptions.IgnoreCase);
            var backups = new List<(string Path, DateTime Date)>();

            foreach (var file in Directory.EnumerateFiles(folder, "*.zip"))
            {
                var match = stamped.Match(Path.GetFileName(file));
                if (!match.Success) continue;
                if (!DateTime.TryParseExact(match.Groups[1].Value, StampFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date)) continue;
                backups.Add((file, date));
            }

            var ordered = backups.OrderByDescending(b => b.Date).ToList();
            var cutoff = DateTime.Today.AddDays(-job.KeepDays);
            int removed = 0;

            for (int i = 0; i < ordered.Count; i++)
            {
                var backup = ordered[i];
                if (string.Equals(backup.Path, keepPath, StringComparison.OrdinalIgnoreCase)) continue;

                bool tooMany = job.KeepCount > 0 && i >= job.KeepCount;
                bool tooOld = job.KeepDays > 0 && backup.Date.Date <= cutoff;
                if (!tooMany && !tooOld) continue;

                if (Delete(backup.Path)) removed++;
            }

            return removed;
        }

        private static void RemoveUnfinished(string folder, string safe)
        {
            var unfinished = new Regex("^" + Regex.Escape(safe) + @"_\d{2}-\d{2}-\d{4}_\d{2}-\d{2}-\d{2}\.zip\.tmp$", RegexOptions.IgnoreCase);

            foreach (var file in Directory.GetFiles(folder, "*.tmp"))
                if (unfinished.IsMatch(Path.GetFileName(file)))
                    Delete(file);
        }

        private static string NextPath(string folder, string safe)
        {
            var now = DateTime.Now;
            var stamp = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond);

            string path;
            while (File.Exists(path = Path.Combine(folder, $"{safe}_{stamp.ToString(StampFormat, CultureInfo.InvariantCulture)}.zip")))
                stamp = stamp.AddSeconds(1);

            return path;
        }

        private static DateTimeOffset Clamp(DateTime time)
        {
            if (time.Year < 1980) return new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            if (time.Year > 2107) return new DateTimeOffset(2107, 12, 31, 0, 0, 0, TimeSpan.Zero);
            return new DateTimeOffset(time);
        }

        private static Regex Matcher(string pattern)
        {
            var text = pattern.Trim().Replace('\\', '/').Trim('/');
            var regex = "^" + Regex.Escape(text).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
            return new Regex(regex, RegexOptions.IgnoreCase);
        }

        private static bool IsExcluded(List<Regex> matchers, string name, string relative)
        {
            var path = relative.Replace('\\', '/');
            return matchers.Any(m => m.ToString().Contains('/') ? m.IsMatch(path) : m.IsMatch(name));
        }

        private static bool Delete(string path)
        {
            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
