using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public class SettingRow
    {
        public string     Path     { get; set; }
        public JTokenType Type     { get; set; }
        public string     Value    { get; set; }
        public bool       Editable { get; set; }
    }

    public class ModSettings
    {
        public const string FileName = "Settings.json";

        private const int BackupsKept = 50;

        public string Mod         { get; private set; }
        public string Path        { get; private set; }
        public string Text        { get; private set; }
        public bool   HasComments { get; private set; }
        public string Error       { get; private set; }

        private JToken _root;

        public static ModSettings Load(string modFolder)
        {
            var settings = new ModSettings
            {
                Mod  = System.IO.Path.GetFileName(modFolder),
                Path = System.IO.Path.Combine(modFolder, FileName)
            };

            if (!File.Exists(settings.Path)) return null;

            settings.Text = File.ReadAllText(settings.Path);

            try
            {
                settings._root       = Parse(settings.Text);
                settings.HasComments = ContainsComments(settings.Text);
            }
            catch (JsonException ex)
            {
                settings.Error = ex.Message;
            }

            return settings;
        }

        public static string Check(string text)
        {
            try
            {
                if (Parse(text).Type != JTokenType.Object)
                    return "Settings must be a JSON object that starts with {.";
                return null;
            }
            catch (JsonException ex)
            {
                return ex.Message;
            }
        }

        public List<SettingRow> Rows()
        {
            var rows = new List<SettingRow>();
            if (_root != null) Collect(_root, rows);
            return rows;
        }

        public string Apply(IDictionary<string, string> edits, List<string> errors)
        {
            var copy = _root.DeepClone();

            foreach (var edit in edits)
            {
                var token = copy.SelectToken(edit.Key) as JValue;
                if (token == null)
                {
                    errors.Add($"{edit.Key}: this setting no longer exists.");
                    continue;
                }

                var value = Convert(token.Type, edit.Value ?? "", out var problem);
                if (problem != null)
                {
                    errors.Add($"{edit.Key}: {problem}");
                    continue;
                }

                if (token == copy) copy = value;
                else token.Replace(value);
            }

            return errors.Count == 0 ? copy.ToString(Formatting.Indented) : null;
        }

        public static void Save(string modFolder, string text, string backupRoot)
        {
            var problem = Check(text);
            if (problem != null) throw new FormatException(problem);

            var path = System.IO.Path.Combine(modFolder, FileName);

            if (File.Exists(path))
            {
                var folder = BackupFolder(modFolder, backupRoot);
                Directory.CreateDirectory(folder);
                File.Copy(path, System.IO.Path.Combine(folder, Stamp() + ".json"), false);

                foreach (var old in Backups(modFolder, backupRoot).Skip(BackupsKept))
                    File.Delete(old);
            }

            ModCatalog.Write(path, text);
        }

        public static List<string> Backups(string modFolder, string backupRoot)
        {
            var folder = BackupFolder(modFolder, backupRoot);
            if (!Directory.Exists(folder)) return new List<string>();

            return Directory.GetFiles(folder, "*.json")
                .Where(f => !f.EndsWith(".replaced.json", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal)
                .ToList();
        }

        public static bool Undo(string modFolder, string backupRoot)
        {
            var latest = Backups(modFolder, backupRoot).FirstOrDefault();
            if (latest == null) return false;

            var path = System.IO.Path.Combine(modFolder, FileName);
            if (File.Exists(path))
                File.Copy(path, System.IO.Path.Combine(BackupFolder(modFolder, backupRoot), Stamp() + ".replaced.json"), false);

            ModCatalog.Write(path, File.ReadAllText(latest));
            File.Delete(latest);
            return true;
        }

        private static string BackupFolder(string modFolder, string backupRoot)
            => System.IO.Path.Combine(backupRoot, System.IO.Path.GetFileName(modFolder), "settings");

        private static string Stamp() => DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);

        private static JToken Parse(string text)
        {
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            var token = JToken.ReadFrom(reader);

            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment)
                    throw new JsonReaderException($"Unexpected text after the settings, line {reader.LineNumber}.");

            return token;
        }

        private static bool ContainsComments(string text)
        {
            using var reader = new JsonTextReader(new StringReader(text));
            while (reader.Read())
                if (reader.TokenType == JsonToken.Comment) return true;
            return false;
        }

        private static void Collect(JToken token, List<SettingRow> rows)
        {
            if (token is JObject group && group.HasValues)
            {
                foreach (var property in group.Properties()) Collect(property.Value, rows);
            }
            else if (token is JArray list && list.Count > 0)
            {
                foreach (var item in list) Collect(item, rows);
            }
            else if (token is JValue value && value.Type != JTokenType.Comment)
            {
                rows.Add(new SettingRow
                {
                    Path     = value.Path,
                    Type     = value.Type,
                    Value    = Show(value),
                    Editable = true
                });
            }
            else if (token is JContainer empty)
            {
                rows.Add(new SettingRow
                {
                    Path     = empty.Path,
                    Type     = empty.Type,
                    Value    = empty is JArray ? "(empty list)" : "(empty group)",
                    Editable = false
                });
            }
        }

        private static string Show(JValue value)
        {
            switch (value.Type)
            {
                case JTokenType.Null:    return "null";
                case JTokenType.Boolean: return (bool)value.Value ? "true" : "false";
                case JTokenType.String:  return (string)value.Value;
                default:                 return value.ToString(Formatting.None);
            }
        }

        private static JToken Convert(JTokenType type, string text, out string problem)
        {
            problem = null;
            var trimmed = text.Trim();

            switch (type)
            {
                case JTokenType.Boolean:
                    if (bool.TryParse(trimmed, out var flag)) return new JValue(flag);
                    problem = "enter true or false.";
                    return null;

                case JTokenType.Integer:
                    if (long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole)) return new JValue(whole);
                    if (BigInteger.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var large)) return new JValue(large);
                    problem = "enter a whole number.";
                    return null;

                case JTokenType.Float:
                    if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)) return new JValue(number);
                    problem = "enter a number, using a period for decimals.";
                    return null;

                case JTokenType.Null:
                    if (trimmed.Length == 0 || trimmed == "null") return JValue.CreateNull();
                    try { var parsed = Parse(trimmed); if (parsed is JValue) return parsed; }
                    catch (JsonException) { }
                    return new JValue(text);

                default:
                    return new JValue(text);
            }
        }
    }
}
