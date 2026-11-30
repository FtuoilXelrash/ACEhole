using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ACEhole
{
    public class ModPackage
    {
        public string       ZipPath { get; set; }
        public string       Folder  { get; set; }
        public string       Version { get; set; }
        public string       Prefix  { get; set; }
        public List<string> Files   { get; set; } = new List<string>();
    }

    public class ModBackup
    {
        public string   Path    { get; set; }
        public string   Version { get; set; }
        public DateTime Taken   { get; set; }

        public override string ToString() => $"Version {Version}, saved {Taken:yyyy-MM-dd HH:mm:ss}";
    }

    public static class ModPackages
    {
        private const long MaxExpandedBytes = 500L * 1024 * 1024;
        private const int  MaxFiles         = 5000;
        private const string StampFormat    = "yyyyMMdd-HHmmss-fff";

        public static ModPackage Inspect(string zipPath)
        {
            using var zip = ZipFile.OpenRead(zipPath);

            var files = zip.Entries.Where(e => !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\")).ToList();
            if (files.Count == 0) throw new InvalidDataException("The zip is empty.");
            if (files.Count > MaxFiles || files.Sum(e => e.Length) > MaxExpandedBytes)
                throw new InvalidDataException("The zip is too large to be a mod.");

            var names = files.Select(e => e.FullName.Replace('\\', '/')).ToList();
            foreach (var name in names)
            {
                if (name.StartsWith("/") || name.Contains(':') || name.Split('/').Any(part => part == ".." || part == "." || part.Length == 0))
                    throw new InvalidDataException($"The zip contains an unsafe path: {name}");
            }

            var metas = names.Where(n => string.Equals(n.Split('/').Last(), ModCatalog.MetaName, StringComparison.OrdinalIgnoreCase) &&
                                         n.Split('/').Length <= 2).ToList();
            if (metas.Count != 1)
                throw new InvalidDataException("The zip must hold exactly one mod: one Meta.json, at the top or in one folder.");

            var prefix = metas[0].Substring(0, metas[0].Length - ModCatalog.MetaName.Length);
            var inside = names.Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                              .Select(n => n.Substring(prefix.Length)).ToList();

            var entry = files[names.IndexOf(metas[0])];
            Newtonsoft.Json.Linq.JObject meta;
            using (var reader = new StreamReader(entry.Open()))
            {
                try { meta = ModCatalog.ParseJson(reader.ReadToEnd()); }
                catch (Newtonsoft.Json.JsonException ex) { throw new InvalidDataException($"Meta.json in the zip could not be read: {ex.Message}"); }
            }

            var metaName = meta.GetValue("Name", StringComparison.OrdinalIgnoreCase)?.ToString() ?? "";
            var libraries = inside.Where(n => !n.Contains('/') && n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                                  .Select(n => n.Substring(0, n.Length - 4)).ToList();

            var folder = prefix.TrimEnd('/');
            if (folder.Length == 0)
                folder = libraries.FirstOrDefault(l => string.Equals(l, metaName, StringComparison.OrdinalIgnoreCase)) ??
                         (libraries.Count == 1 ? libraries[0] : "");

            if (folder.Length == 0 || folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || folder.EndsWith(".") || folder.EndsWith(" "))
                throw new InvalidDataException("The mod's name could not be worked out from the zip.");

            if (!libraries.Contains(folder, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException($"The zip has no {folder}.dll beside its Meta.json.");

            return new ModPackage
            {
                ZipPath = zipPath,
                Folder  = folder,
                Version = meta.GetValue("Version", StringComparison.OrdinalIgnoreCase)?.ToString() ?? "",
                Prefix  = prefix,
                Files   = inside
            };
        }

        public static void Install(ModPackage package, string modsFolder, string backupRoot)
        {
            if (!Directory.Exists(modsFolder)) throw new DirectoryNotFoundException("The mods folder does not exist.");

            var target = Path.Combine(modsFolder, package.Folder);
            var staging = Staging(backupRoot);

            try
            {
                using (var zip = ZipFile.OpenRead(package.ZipPath))
                {
                    foreach (var entry in zip.Entries)
                    {
                        var name = entry.FullName.Replace('\\', '/');
                        if (name.EndsWith("/") || !name.StartsWith(package.Prefix, StringComparison.OrdinalIgnoreCase)) continue;

                        var destination = Inside(staging, name.Substring(package.Prefix.Length));
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        entry.ExtractToFile(destination, true);
                    }
                }

                var existed = Directory.Exists(target);
                var keepEnabled = existed && File.Exists(Path.Combine(target, ModCatalog.MetaName))
                    ? ModCatalog.Read(target)
                    : null;

                if (existed) Backup(target, backupRoot);

                Replace(staging, target, relative =>
                    !(string.Equals(relative, ModSettings.FileName, StringComparison.OrdinalIgnoreCase) &&
                      File.Exists(Path.Combine(target, relative))));

                if (keepEnabled != null && keepEnabled.Status != ModCatalog.Unreadable)
                    ModCatalog.SetEnabled(target, keepEnabled.Enabled);
            }
            finally
            {
                Remove(staging);
            }
        }

        public static string Backup(string modFolder, string backupRoot)
        {
            var name = Path.GetFileName(modFolder);
            var version = File.Exists(Path.Combine(modFolder, ModCatalog.MetaName)) ? ModCatalog.Read(modFolder).Version : "";
            var safe = new string((string.IsNullOrWhiteSpace(version) ? "unknown" : version)
                .Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '_' ? '-' : c).ToArray());

            var folder = BackupFolder(name, backupRoot);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"{DateTime.Now.ToString(StampFormat, CultureInfo.InvariantCulture)}_{safe}.zip");

            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.GetFiles(modFolder, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(modFolder, file).Replace('\\', '/');

                    using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var destination = zip.CreateEntry(relative, CompressionLevel.Optimal).Open();
                    source.CopyTo(destination);
                }
            }

            return path;
        }

        public static List<ModBackup> Backups(string name, string backupRoot)
        {
            var folder = BackupFolder(name, backupRoot);
            if (!Directory.Exists(folder)) return new List<ModBackup>();

            var result = new List<ModBackup>();
            foreach (var path in Directory.GetFiles(folder, "*.zip"))
            {
                var parts = Path.GetFileNameWithoutExtension(path).Split('_', 2);
                if (parts.Length == 2 && DateTime.TryParseExact(parts[0], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken))
                    result.Add(new ModBackup { Path = path, Version = parts[1], Taken = taken });
            }

            return result.OrderByDescending(b => b.Taken).ToList();
        }

        public static void Restore(ModBackup backup, string modFolder, string backupRoot, bool includeSettingsAndData)
        {
            var staging = Staging(backupRoot);

            try
            {
                ZipFile.ExtractToDirectory(backup.Path, staging, true);

                if (Directory.Exists(modFolder)) Backup(modFolder, backupRoot);

                Replace(staging, modFolder, relative =>
                    includeSettingsAndData || IsProgramFile(relative) || !File.Exists(Path.Combine(modFolder, relative)));
            }
            finally
            {
                Remove(staging);
            }
        }

        private static bool IsProgramFile(string relative)
        {
            var path = relative.Replace('\\', '/');

            return path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
                   path.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("Defaults/", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(path, ModCatalog.MetaName, StringComparison.OrdinalIgnoreCase);
        }

        private static void Replace(string source, string target, Func<string, bool> include)
        {
            var created = !Directory.Exists(target);
            var undo = source + "-undo";
            var replaced = new List<string>();
            var added = new List<string>();

            try
            {
                Directory.CreateDirectory(target);

                var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories)
                    .Select(f => Path.GetRelativePath(source, f))
                    .Where(include)
                    .OrderBy(f => string.Equals(f, ModCatalog.MetaName, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ToList();

                foreach (var relative in files)
                {
                    var from = Path.Combine(source, relative);
                    var to = Inside(target, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));

                    if (File.Exists(to))
                    {
                        if (Same(from, to)) continue;

                        var saved = Path.Combine(undo, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(saved));
                        File.Copy(to, saved, true);
                        replaced.Add(relative);
                    }
                    else
                        added.Add(relative);

                    File.Copy(from, to, true);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                foreach (var relative in replaced)
                    TryQuietly(() => File.Copy(Path.Combine(undo, relative), Path.Combine(target, relative), true));
                foreach (var relative in added)
                    TryQuietly(() => File.Delete(Path.Combine(target, relative)));
                if (created)
                    TryQuietly(() => Directory.Delete(target, true));

                throw new IOException($"The files could not be replaced, so nothing was changed. If the server is running, stop it and try again. ({ex.Message})", ex);
            }
            finally
            {
                Remove(undo);
            }
        }

        private static bool Same(string first, string second)
        {
            var a = new FileInfo(first);
            var b = new FileInfo(second);
            if (a.Length != b.Length) return false;

            try
            {
                using var x = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var y = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var hash = System.Security.Cryptography.SHA256.Create();
                return hash.ComputeHash(x).SequenceEqual(hash.ComputeHash(y));
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static string Inside(string root, string relative)
        {
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Unsafe path: {relative}");
            return full;
        }

        private static string BackupFolder(string name, string backupRoot) => Path.Combine(backupRoot, name, "versions");

        private static string Staging(string backupRoot)
        {
            var path = Path.Combine(backupRoot, "~staging", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void Remove(string folder)
        {
            if (Directory.Exists(folder)) TryQuietly(() => Directory.Delete(folder, true));
        }

        private static void TryQuietly(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Logger.Warning($"Mod file cleanup: {ex.Message}");
            }
        }
    }
}
