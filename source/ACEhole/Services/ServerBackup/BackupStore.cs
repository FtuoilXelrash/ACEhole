using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace ACEhole
{
    public class BackupStore
    {
        private readonly string _path;

        public BackupSettings Settings { get; private set; } = new BackupSettings();

        public string Error { get; private set; }

        public BackupStore(string path)
        {
            _path = path;

            try
            {
                if (File.Exists(path))
                    Settings = JsonConvert.DeserializeObject<BackupSettings>(File.ReadAllText(path),
                        new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace }) ?? new BackupSettings();

                Settings.Jobs ??= new List<BackupJob>();
                Settings.Jobs.RemoveAll(job => job == null);
                Settings.DumpToolPath ??= "";

                foreach (var job in Settings.Jobs)
                {
                    job.Databases    ??= new List<BackupDatabase>();
                    job.Databases.RemoveAll(d => d == null || string.IsNullOrWhiteSpace(d.Name));
                    job.ExtraFolders ??= new List<string>();
                    job.Excludes     ??= new List<string>();
                    job.Days         ??= new List<DayOfWeek>();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Settings = new BackupSettings();
                Error = $"Backup settings could not be read: {ex.Message}";
            }
        }

        public void Save()
        {
            if (Error != null) throw new IOException(Error);

            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            ModCatalog.Write(_path, JsonConvert.SerializeObject(Settings, Formatting.Indented, new StringEnumConverter()));
        }
    }
}
