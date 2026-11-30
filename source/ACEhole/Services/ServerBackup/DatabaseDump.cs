using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ACEhole
{
    public static class DatabaseDump
    {
        private const string OptionsPrefix = "acehole-db-";

        private static readonly string[] ToolNames   = { "mysqldump.exe", "mariadb-dump.exe" };
        private static readonly string[] ServerNames = { "mysqld.exe", "mariadbd.exe", "mysqld-nt.exe" };

        private static readonly string[] SystemDatabases = { "information_schema", "performance_schema", "mysql", "sys" };

        public static void Run(string tool, DatabaseTarget target, Stream output, CancellationToken ct)
        {
            if (target.Database.StartsWith("-"))
                throw new BackupException($"The database name {target.Database} is not valid.");

            long written = Execute(tool, target, new[]
            {
                "--no-tablespaces", "--single-transaction", "--quick", "--routines", "--triggers", "--hex-blob",
                "--default-character-set=utf8mb4", "--databases", target.Database
            }, output, $"The dump of {target.Database} failed", ct);

            if (written == 0)
                throw new BackupException($"The dump of {target.Database} failed: nothing was returned");
        }

        public static List<string> ListDatabases(string client, DatabaseTarget login, CancellationToken ct)
        {
            using var output = new MemoryStream();

            Execute(client, login, new[]
            {
                "--batch", "--skip-column-names", "--connect-timeout=10", "--default-character-set=utf8mb4",
                "--execute=SHOW DATABASES"
            }, output, $"The databases on {login.Host} could not be listed", ct);

            return Encoding.UTF8.GetString(output.ToArray())
                .Split('\n')
                .Select(line => line.Trim())
                .Where(name => name.Length > 0 && !IsSystemDatabase(name))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static bool IsSystemDatabase(string name)
            => SystemDatabases.Contains(name, StringComparer.OrdinalIgnoreCase);

        public static string ClientFor(string dumpTool)
        {
            if (string.IsNullOrWhiteSpace(dumpTool)) return null;

            var folder = Path.GetDirectoryName(dumpTool);
            if (string.IsNullOrEmpty(folder)) return null;

            var names = Path.GetFileName(dumpTool).StartsWith("mariadb", StringComparison.OrdinalIgnoreCase)
                ? new[] { "mariadb.exe", "mysql.exe" }
                : new[] { "mysql.exe", "mariadb.exe" };

            return names.Select(name => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
        }

        private static long Execute(string tool, DatabaseTarget login, string[] arguments, Stream output, string failure,
                                    CancellationToken ct)
        {
            var options = Path.Combine(Path.GetTempPath(), $"{OptionsPrefix}{Guid.NewGuid():N}.cnf");

            try
            {
                File.WriteAllText(options, OptionsText(login), new UTF8Encoding(false));

                var start = new ProcessStartInfo
                {
                    FileName               = tool,
                    UseShellExecute        = false,
                    CreateNoWindow         = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError  = true
                };

                start.ArgumentList.Add($"--defaults-extra-file={options}");
                foreach (var argument in arguments)
                    start.ArgumentList.Add(argument);

                var errors = new List<string>();
                using var process = new Process { StartInfo = start };
                process.ErrorDataReceived += (s, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;
                    lock (errors) if (errors.Count < 20) errors.Add(e.Data.Trim());
                };

                try
                {
                    process.Start();
                }
                catch (Win32Exception ex)
                {
                    throw new BackupException($"{Path.GetFileName(tool)} could not be started: {ex.Message}");
                }

                long written = 0;

                using (ct.Register(() => Kill(process)))
                {
                    try
                    {
                        process.BeginErrorReadLine();

                        var buffer = new byte[1 << 16];
                        var source = process.StandardOutput.BaseStream;
                        int read;

                        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, read);
                            written += read;
                        }

                        process.WaitForExit();
                    }
                    finally
                    {
                        Kill(process);
                    }
                }

                ct.ThrowIfCancellationRequested();

                if (process.ExitCode != 0)
                {
                    string reason;
                    lock (errors) reason = string.Join(" ", errors.Where(e => !e.Contains("[Warning]")).Take(3));
                    if (!string.IsNullOrEmpty(login.Password)) reason = reason.Replace(login.Password, "***");
                    if (reason.Length == 0) reason = $"exit code {process.ExitCode}";

                    throw new BackupException($"{failure}: {reason}");
                }

                return written;
            }
            finally
            {
                Delete(options);
            }
        }

        public static string OptionsText(DatabaseTarget target)
        {
            static string Quote(string value)
                => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";

            return "[client]\n" +
                   $"user={Quote(target.User)}\n" +
                   $"password={Quote(target.Password ?? "")}\n" +
                   $"host={Quote(target.Host)}\n" +
                   $"port={target.Port}\n";
        }

        public static void RemoveLeftovers()
        {
            try
            {
                foreach (var file in Directory.GetFiles(Path.GetTempPath(), OptionsPrefix + "*.cnf"))
                    Delete(file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        public static List<string> FindTools()
        {
            var found = new List<string>();

            try
            {
                using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
                if (services == null) return found;

                foreach (var name in services.GetSubKeyNames())
                {
                    try
                    {
                        using var service = services.OpenSubKey(name);
                        var folder = ServerFolderOf(service?.GetValue("ImagePath") as string);
                        if (folder == null) continue;

                        foreach (var tool in ToolNames.Select(t => Path.Combine(folder, t)).Where(File.Exists))
                            if (!found.Contains(tool, StringComparer.OrdinalIgnoreCase))
                                found.Add(tool);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }

            return found;
        }

        public static string ServerFolderOf(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath)) return null;

            var text = Environment.ExpandEnvironmentVariables(imagePath.Trim());
            string exe;

            if (text.StartsWith("\""))
            {
                int end = text.IndexOf('"', 1);
                if (end < 0) return null;
                exe = text.Substring(1, end - 1);
            }
            else
            {
                int end = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (end < 0) return null;
                exe = text.Substring(0, end + 4);
            }

            exe = exe.Replace('/', '\\');

            return ServerNames.Contains(Path.GetFileName(exe), StringComparer.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(exe)
                : null;
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception) { }
        }

        private static void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
