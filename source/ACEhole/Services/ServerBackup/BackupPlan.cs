using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ACEhole
{
    public class BackupSource
    {
        public string       Folder       { get; set; }
        public string       Prefix       { get; set; }
        public bool         DatFilesOnly { get; set; }
        public bool         UseExcludes  { get; set; } = true;
        public List<string> SkipFolders  { get; } = new List<string>();
        public string       SkipDatsIn   { get; set; }
    }

    public class BackupPlan
    {
        public string               DumpTool  { get; set; }
        public List<DatabaseTarget> Databases { get; } = new List<DatabaseTarget>();
        public List<BackupSource>   Sources   { get; } = new List<BackupSource>();

        public static BackupPlan Create(BackupJob job, BackupSettings settings, string aceExePath)
        {
            if (string.IsNullOrWhiteSpace(job.Destination))
                throw new BackupException("No backup folder is set.");

            if (!Path.IsPathFullyQualified(job.Destination))
                throw new BackupException($"The backup folder must be a full path: {job.Destination}");

            var plan = new BackupPlan();
            bool needsServer = job.Databases.Count > 0 || job.ServerFolder || job.ModsFolder || job.DatFiles;
            var info = needsServer ? AceServerInfo.Read(aceExePath) : null;

            if (job.Databases.Count > 0)
            {
                if (string.IsNullOrWhiteSpace(settings.DumpToolPath))
                    throw new BackupException("The database dump tool is not set. Use Backup Settings.");

                if (!File.Exists(settings.DumpToolPath))
                    throw new BackupException($"The database dump tool was not found: {settings.DumpToolPath}");

                plan.DumpTool = settings.DumpToolPath;

                foreach (var wanted in job.Databases)
                {
                    var target = info.Resolve(wanted);
                    bool listed = plan.Databases.Any(d => d.Port == target.Port &&
                        string.Equals(d.Host, target.Host, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(d.Database, target.Database, StringComparison.OrdinalIgnoreCase));
                    if (!listed) plan.Databases.Add(target);
                }
            }

            if (job.ServerFolder)
            {
                var server = new BackupSource { Folder = info.ServerFolder, Prefix = "server" };

                if (!string.IsNullOrEmpty(info.ModsFolder))
                    server.SkipFolders.Add(info.ModsFolder);

                if (!string.IsNullOrEmpty(info.DatFolder))
                {
                    if (Same(info.DatFolder, info.ServerFolder))
                        server.SkipDatsIn = info.DatFolder;
                    else
                        server.SkipFolders.Add(info.DatFolder);
                }

                plan.Sources.Add(server);
            }

            if (job.ModsFolder)
                plan.Add(info.ModsFolder, "mods", "The mods folder");

            if (job.DatFiles)
            {
                if (string.IsNullOrEmpty(info.DatFolder))
                    throw new BackupException("Config.js does not say where the DAT files are.");

                plan.Add(info.DatFolder, "dat", "The DAT files folder");
                var dats = plan.Sources[plan.Sources.Count - 1];
                dats.DatFilesOnly = true;
                dats.UseExcludes = false;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var folder in job.ExtraFolders.Select(f => f?.Trim()).Where(f => !string.IsNullOrEmpty(f)))
            {
                if (!Path.IsPathFullyQualified(folder))
                    throw new BackupException($"Extra folders must be full paths: {folder}");

                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
                if (string.IsNullOrEmpty(name)) name = "root";

                var unique = name;
                for (int i = 2; !names.Add(unique); i++) unique = $"{name}_{i}";

                plan.Add(folder, "folders/" + unique, "The extra folder");
            }

            if (plan.Databases.Count == 0 && plan.Sources.Count == 0)
                throw new BackupException("Nothing is selected to back up.");

            return plan;
        }

        private void Add(string folder, string prefix, string what)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                throw new BackupException($"{what} was not found: {folder}");

            Sources.Add(new BackupSource { Folder = folder, Prefix = prefix });
        }

        public static bool Same(string first, string second)
            => string.Equals(Normal(first), Normal(second), StringComparison.OrdinalIgnoreCase);

        public static string Normal(string path)
            => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
