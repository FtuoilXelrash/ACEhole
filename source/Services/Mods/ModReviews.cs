using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace ACEhole
{
    public class ModReviews
    {
        private readonly string _path;
        private readonly Dictionary<string, string> _items = new Dictionary<string, string>(StringComparer.Ordinal);

        public string Error { get; private set; }

        public ModReviews(string path)
        {
            _path = path;

            try
            {
                if (!File.Exists(path)) return;

                var saved = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path));
                if (saved == null) return;

                foreach (var item in saved)
                    _items[item.Key] = item.Value;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Error = $"Reviewed functions could not be read: {ex.Message}";
            }
        }

        public bool Matches(string target, string signature)
            => _items.TryGetValue(target, out var saved) && saved == signature;

        public void Set(IEnumerable<SharedTarget> targets, bool reviewed)
        {
            if (Error != null) throw new IOException(Error);

            foreach (var target in targets)
            {
                if (reviewed) _items[target.Target] = target.Signature;
                else _items.Remove(target.Target);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            ModCatalog.Write(_path, JsonConvert.SerializeObject(_items, Formatting.Indented));
        }
    }
}