using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace ACEhole
{
    public class ModProfile
    {
        public string                   Name { get; set; } = "";
        public Dictionary<string, bool> Mods { get; set; } = new Dictionary<string, bool>();
    }

    public class ModChange
    {
        public string Folder { get; set; }
        public bool   Enable { get; set; }
    }

    public class ModProfiles
    {
        private readonly string _path;

        public List<ModProfile> Items { get; private set; } = new List<ModProfile>();

        public string Error { get; private set; }

        public ModProfiles(string path)
        {
            _path = path;

            try
            {
                if (File.Exists(path))
                    Items = JsonConvert.DeserializeObject<List<ModProfile>>(File.ReadAllText(path)) ?? new List<ModProfile>();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Error = $"Profiles could not be read: {ex.Message}";
            }
        }

        public ModProfile Find(string name)
            => Items.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        public void Capture(string name, IEnumerable<ModEntry> mods)
        {
            if (Error != null) throw new IOException(Error);

            var profile = new ModProfile
            {
                Name = name.Trim(),
                Mods = mods.Where(m => !m.Locked && m.Status != ModCatalog.Unreadable && m.Status != ModCatalog.Incomplete)
                           .ToDictionary(m => m.Folder, m => m.Enabled)
            };

            Items.RemoveAll(p => string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
            Items.Add(profile);
            Items = Items.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Save();
        }

        public void Delete(string name)
        {
            if (Error != null) throw new IOException(Error);

            Items.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            Save();
        }

        public static List<ModChange> Changes(ModProfile profile, IEnumerable<ModEntry> mods)
        {
            var wanted = new Dictionary<string, bool>(profile.Mods, StringComparer.OrdinalIgnoreCase);

            return mods.Where(m => !m.Locked && m.Status != ModCatalog.Unreadable && m.Status != ModCatalog.Incomplete)
                       .Where(m => wanted.TryGetValue(m.Folder, out var enabled) && enabled != m.Enabled)
                       .Select(m => new ModChange { Folder = m.Folder, Enable = wanted[m.Folder] })
                       .OrderBy(c => c.Enable)
                       .ThenBy(c => c.Folder, StringComparer.OrdinalIgnoreCase)
                       .ToList();
        }

        private void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            ModCatalog.Write(_path, JsonConvert.SerializeObject(Items, Formatting.Indented));
        }
    }
}
