using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public static class ModCatalog
    {
        public const string OwnMod      = "ACEholeMod";
        public const string MetaName    = "Meta.json";
        public const string Enabled     = "Enabled";
        public const string Disabled    = "Disabled";
        public const string Incomplete  = "Incomplete";
        public const string Unreadable  = "Unreadable";
        public const string NotScanned  = "Not scanned";

        public static string FindModsFolder(string aceExePath)
        {
            if (string.IsNullOrWhiteSpace(aceExePath)) return "";

            var serverFolder = Path.GetDirectoryName(aceExePath);
            if (string.IsNullOrEmpty(serverFolder)) return "";

            var configured = "";
            var config = Path.Combine(serverFolder, "Config.js");

            try
            {
                if (File.Exists(config))
                {
                    var root = ParseJson(File.ReadAllText(config));
                    var server = root.GetValue("Server", StringComparison.OrdinalIgnoreCase) as JObject;
                    configured = (string)server?.GetValue("ModsDirectory", StringComparison.OrdinalIgnoreCase) ?? "";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Logger.Warning($"The mods folder could not be read from Config.js: {ex.GetType().Name}");
            }

            if (string.IsNullOrWhiteSpace(configured))
                return Path.Combine(serverFolder, "Mods");

            return Path.GetFullPath(configured, Path.GetFullPath(serverFolder));
        }

        public static JObject ParseJson(string text)
        {
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            return JObject.Load(reader);
        }

        public static List<ModEntry> Scan(string modsFolder)
        {
            var mods = new List<ModEntry>();
            if (string.IsNullOrWhiteSpace(modsFolder) || !Directory.Exists(modsFolder)) return mods;

            foreach (var directory in Directory.GetDirectories(modsFolder))
            {
                if (File.Exists(Path.Combine(directory, MetaName)))
                    mods.Add(Read(directory));
            }

            return mods.OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static ModEntry Read(string directory)
        {
            var folder = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var entry = new ModEntry
            {
                Folder = folder,
                Name   = folder,
                Locked = string.Equals(folder, OwnMod, StringComparison.OrdinalIgnoreCase)
            };

            try
            {
                var meta = ParseJson(File.ReadAllText(Path.Combine(directory, MetaName)));

                entry.Name        = Text(meta, "Name", folder);
                entry.Version     = Text(meta, "Version", "");
                entry.Author      = Text(meta, "Author", "");
                entry.Description = Text(meta, "Description", "");
                entry.Enabled     = Flag(meta, "Enabled", true);
                entry.HotReload   = Flag(meta, "HotReload", true);
                entry.Status      = entry.Enabled ? Enabled : Disabled;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is FormatException || ex is ArgumentException)
            {
                entry.Status  = Unreadable;
                entry.Problem = $"Meta.json could not be read: {ex.Message}";
            }

            if (!File.Exists(Path.Combine(directory, folder + ".dll")))
            {
                entry.Status  = Incomplete;
                entry.Problem = $"{folder}.dll is missing. A folder like this stops ACE from loading any mod.";
            }

            return entry;
        }

        public static List<ModEntry> Merge(List<ModEntry> files, List<ModEntry> live)
        {
            if (live == null) return files;

            var result = new List<ModEntry>(live);

            foreach (var file in files)
            {
                var match = result.FirstOrDefault(m => string.Equals(m.Folder, file.Folder, StringComparison.OrdinalIgnoreCase));

                if (match == null)
                {
                    if (file.Status == Enabled || file.Status == Disabled)
                    {
                        file.Status  = NotScanned;
                        file.Problem = "The server has not loaded this folder. Use Rescan.";
                    }
                    result.Add(file);
                }
                else if (file.Status == Incomplete)
                    match.Problem = file.Problem;
            }

            return result.OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static void SetEnabled(string directory, bool enabled)
        {
            var path = Path.Combine(directory, MetaName);
            var text = File.ReadAllText(path);
            var value = enabled ? "true" : "false";

            ParseJson(text);

            var lineStarts = new List<int> { 0 };
            for (int i = 0; i < text.Length; i++)
                if (text[i] == '\n') lineStarts.Add(i + 1);

            using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None })
            {
                while (reader.Read())
                {
                    if (reader.TokenType != JsonToken.PropertyName || reader.Depth != 1 ||
                        !string.Equals((string)reader.Value, "Enabled", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!reader.Read() || reader.TokenType != JsonToken.Boolean)
                        throw new FormatException("Enabled in Meta.json is not true or false.");

                    int end = lineStarts[reader.LineNumber - 1] + reader.LinePosition;
                    int length = (bool)reader.Value ? 4 : 5;
                    Write(path, text.Substring(0, end - length) + value + text.Substring(end));
                    return;
                }
            }

            int open = text.IndexOf('{');
            var rest = text.Substring(open + 1);
            var comma = rest.TrimStart().StartsWith("}") ? "" : ",";
            Write(path, text.Substring(0, open + 1) + $"{Environment.NewLine}    \"Enabled\": {value}{comma}" + rest);
        }

        public static void Write(string path, string text)
        {
            var temporary = path + ".new";
            File.WriteAllText(temporary, text, new UTF8Encoding(false));

            try
            {
                File.Move(temporary, path, true);
            }
            catch
            {
                File.Delete(temporary);
                throw;
            }
        }

        private static string Text(JObject meta, string name, string fallback)
        {
            var value = meta.GetValue(name, StringComparison.OrdinalIgnoreCase);
            return value == null || value.Type == JTokenType.Null ? fallback : value.ToString();
        }

        private static bool Flag(JObject meta, string name, bool fallback)
        {
            var value = meta.GetValue(name, StringComparison.OrdinalIgnoreCase);
            return value == null || value.Type == JTokenType.Null ? fallback : value.Value<bool>();
        }
    }
}
