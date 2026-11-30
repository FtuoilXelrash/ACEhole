using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace ACEhole
{
    public enum ConfigValueKind { Text, Number, Boolean, Null, Empty }

    public class ConfigSetting
    {
        public string          Section     { get; set; }
        public string          Name        { get; set; }
        public string          Path        { get; set; }
        public ConfigValueKind Kind        { get; set; }
        public string          Value       { get; set; }
        public string          Description { get; set; }
        public int             Start       { get; set; }
        public int             Length      { get; set; }

        public bool Editable => Kind != ConfigValueKind.Empty;

        public bool Secret
        {
            get
            {
                var name = Name ?? "";
                return new[] { "password", "secret", "token", "apikey", "webhook", "webhookurl" }
                    .Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    public class ServerConfigFile
    {
        public const string FileName = "Config.js";

        private const int  BackupsKept          = 20;
        private const int  DefaultShutdownDelay = 60;
        private const char ByteOrderMark        = '﻿';

        public string              Path     { get; private set; }
        public string              Text     { get; private set; }
        public DateTime            Modified { get; private set; }
        public List<ConfigSetting> Settings { get; private set; }

        public static string PathFor(string aceExePath)
        {
            if (string.IsNullOrWhiteSpace(aceExePath)) return "";

            var folder = System.IO.Path.GetDirectoryName(aceExePath);
            return string.IsNullOrEmpty(folder) ? "" : System.IO.Path.Combine(folder, FileName);
        }

        public static ServerConfigFile Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException(string.IsNullOrWhiteSpace(path)
                    ? "The ACE server path is not set. Set it in Settings."
                    : $"{path} was not found.");

            var modified = File.GetLastWriteTime(path);
            var text = ReadText(path);

            return new ServerConfigFile
            {
                Path     = path,
                Text     = text,
                Modified = modified,
                Settings = Parse(text)
            };
        }

        public static int ShutdownDelay(string aceExePath)
        {
            try
            {
                var setting = Load(PathFor(aceExePath)).Settings.FirstOrDefault(s =>
                    string.Equals(s.Path, "Server.ShutdownInterval", StringComparison.OrdinalIgnoreCase));

                return setting != null && int.TryParse(setting.Value, out var seconds) && seconds >= 0
                    ? seconds
                    : DefaultShutdownDelay;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                return DefaultShutdownDelay;
            }
        }

        public static string Encode(ConfigSetting setting, string value, out string problem)
        {
            problem = null;
            value ??= "";
            var trimmed = value.Trim();

            switch (setting.Kind)
            {
                case ConfigValueKind.Boolean:
                    if (bool.TryParse(trimmed, out var flag)) return flag ? "true" : "false";
                    problem = "enter true or false.";
                    return null;

                case ConfigValueKind.Number:
                    bool whole = setting.Value.IndexOfAny(new[] { '.', 'e', 'E' }) < 0;
                    if (!IsNumber(trimmed)) problem = "enter a number, using a period for decimals.";
                    else if (whole && trimmed.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0) problem = "enter a whole number.";
                    return problem == null ? trimmed : null;

                case ConfigValueKind.Text:
                    if (IsNumber(setting.Value) && !IsNumber(trimmed))
                    {
                        problem = "this setting holds a number. Enter a number.";
                        return null;
                    }
                    return JsonConvert.ToString(IsNumber(setting.Value) ? trimmed : value);

                case ConfigValueKind.Null:
                    if (trimmed.Length == 0 || trimmed == "null") return "null";
                    if (trimmed == "true" || trimmed == "false" || IsNumber(trimmed)) return trimmed;
                    return JsonConvert.ToString(value);

                default:
                    problem = "this setting cannot be edited here.";
                    return null;
            }
        }

        public string Apply(IDictionary<string, string> edits, List<string> errors)
        {
            var changes = new List<(ConfigSetting Setting, string Encoded)>();

            foreach (var edit in edits)
            {
                var setting = Settings.FirstOrDefault(s => s.Path == edit.Key);
                if (setting == null)
                {
                    errors.Add($"{edit.Key}: this setting no longer exists.");
                    continue;
                }

                var encoded = Encode(setting, edit.Value, out var problem);
                if (problem != null) errors.Add($"{edit.Key}: {problem}");
                else changes.Add((setting, encoded));
            }

            if (errors.Count > 0) return null;

            var text = new StringBuilder(Text);
            foreach (var change in changes.OrderByDescending(c => c.Setting.Start))
            {
                text.Remove(change.Setting.Start, change.Setting.Length);
                text.Insert(change.Setting.Start, change.Encoded);
            }

            var result = text.ToString();
            Parse(result);
            return result;
        }

        public void Save(IDictionary<string, string> edits, string backupFolder)
        {
            var errors = new List<string>();
            var result = Apply(edits, errors);
            if (result == null) throw new FormatException(string.Join(Environment.NewLine, errors));

            if (ReadText(Path) != Text)
                throw new IOException("Config.js was changed by something else after it was read. Use Refresh, then make the change again.");

            Directory.CreateDirectory(backupFolder);
            File.Copy(Path, System.IO.Path.Combine(backupFolder, $"Config_{Stamp()}.js"), false);

            foreach (var old in Backups(backupFolder).Skip(BackupsKept))
                File.Delete(old);

            Replace(Path, Encoding.UTF8.GetBytes(result));
        }

        public static List<string> Backups(string backupFolder)
            => Directory.Exists(backupFolder)
                ? Directory.GetFiles(backupFolder, "Config_*.js")
                    .Where(f => !f.EndsWith(".replaced.js", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal)
                    .ToList()
                : new List<string>();

        public static bool Undo(string path, string backupFolder)
        {
            var latest = Backups(backupFolder).FirstOrDefault();
            if (latest == null) return false;

            if (File.Exists(path))
                File.Copy(path, System.IO.Path.Combine(backupFolder, $"Config_{Stamp()}.replaced.js"), false);

            Replace(path, File.ReadAllBytes(latest));
            File.Delete(latest);
            return true;
        }

        public static List<ConfigSetting> Parse(string text)
        {
            var reader = new Scanner(text);
            var settings = new List<ConfigSetting>();

            reader.Skip();
            if (reader.Peek != '{') throw reader.Fail("The file must start with {");
            ReadValue(reader, settings, "", "", "", "");
            reader.Skip();
            if (!reader.End) throw reader.Fail("Unexpected text after the settings");

            return settings;
        }

        private static void ReadValue(Scanner reader, List<ConfigSetting> settings, string path, string section, string name,
                                      string description)
        {
            reader.Skip();
            int start = reader.Position;
            char next = reader.Peek;

            if (next == '{' || next == '[')
            {
                bool isObject = next == '{';
                char close = isObject ? '}' : ']';
                reader.Take();
                reader.Comments();
                int count = 0;

                while (true)
                {
                    reader.Skip();
                    if (reader.Peek == close) break;

                    var own = reader.Comments();
                    var childName = name;
                    var childPath = path;
                    var childSection = section;

                    if (isObject)
                    {
                        childName = reader.ReadString();
                        reader.Skip();
                        reader.Expect(':');
                        childPath = path.Length == 0 ? childName : $"{path}.{childName}";
                        childSection = path;
                    }
                    else
                    {
                        childPath = $"{path}[{count}]";
                        childName = $"{name}[{count}]";
                    }

                    int before = settings.Count;
                    ReadValue(reader, settings, childPath, childSection, childName, own.Length > 0 ? own : description);
                    count++;

                    reader.Skip();
                    if (reader.Peek == ',') reader.Take();
                    else if (reader.Peek != close) throw reader.Fail($"Expected a comma or {close}");

                    var trailing = reader.TrailingComment();
                    if (trailing.Length > 0 && settings.Count == before + 1 && own.Length == 0)
                        settings[before].Description = trailing;
                }

                reader.Take();

                if (count == 0 && path.Length > 0)
                    settings.Add(new ConfigSetting
                    {
                        Section = section, Name = name, Path = path, Kind = ConfigValueKind.Empty,
                        Value = isObject ? "(empty group)" : "(empty list)", Description = description,
                        Start = start, Length = reader.Position - start
                    });
                return;
            }

            ConfigValueKind kind;
            string value;

            if (next == '"')
            {
                value = reader.ReadString();
                kind = ConfigValueKind.Text;
            }
            else
            {
                value = reader.ReadWord();
                if (value == "true" || value == "false") kind = ConfigValueKind.Boolean;
                else if (value == "null") kind = ConfigValueKind.Null;
                else if (IsNumber(value)) kind = ConfigValueKind.Number;
                else throw reader.Fail($"Unexpected value '{value}'");
            }

            settings.Add(new ConfigSetting
            {
                Section = section, Name = name, Path = path, Kind = kind, Value = value, Description = description,
                Start = start, Length = reader.Position - start
            });
        }

        private static bool IsNumber(string text)
            => !string.IsNullOrEmpty(text) && (text[0] == '-' || char.IsDigit(text[0])) && char.IsDigit(text[text.Length - 1]) &&
               double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                   CultureInfo.InvariantCulture, out var number) && double.IsFinite(number);

        private static string ReadText(string path)
        {
            var bytes = File.ReadAllBytes(path);

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw new FormatException("Config.js is not saved as UTF-8, so it cannot be shown or edited safely.");
            }
        }

        private static void Replace(string path, byte[] content)
        {
            var temporary = path + ".new";
            File.WriteAllBytes(temporary, content);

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

        private static string Stamp() => DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);

        private class Scanner
        {
            private readonly string _text;
            private readonly List<string> _comments = new List<string>();

            public Scanner(string text)
            {
                _text = text;
                if (_text.Length > 0 && _text[0] == ByteOrderMark) Position = 1;
            }

            public int  Position { get; private set; }
            public bool End      => Position >= _text.Length;
            public char Peek     => End ? '\0' : _text[Position];

            public void Take() => Position++;

            public FormatException Fail(string message)
            {
                int line = 1;
                for (int i = 0; i < Math.Min(Position, _text.Length); i++)
                    if (_text[i] == '\n') line++;
                return new FormatException($"{message}, line {line}.");
            }

            public void Expect(char wanted)
            {
                if (Peek != wanted) throw Fail($"Expected {wanted}");
                Take();
            }

            public void Skip()
            {
                int newlines = 0;

                while (!End)
                {
                    if (char.IsWhiteSpace(Peek))
                    {
                        if (Peek == '\n' && ++newlines > 1) _comments.Clear();
                        Take();
                    }
                    else if (Starts("//"))
                    {
                        _comments.Add(ReadLineComment());
                        newlines = 0;
                    }
                    else if (Starts("/*"))
                    {
                        int end = _text.IndexOf("*/", Position + 2, StringComparison.Ordinal);
                        if (end < 0) throw Fail("A comment is not closed");
                        _comments.Add(_text.Substring(Position + 2, end - Position - 2).Trim());
                        Position = end + 2;
                        newlines = 0;
                    }
                    else return;
                }
            }

            public string Comments()
            {
                var result = string.Join(Environment.NewLine, _comments.Where(c => c.Length > 0));
                _comments.Clear();
                return result;
            }

            public string TrailingComment()
            {
                int position = Position;
                while (position < _text.Length && (_text[position] == ' ' || _text[position] == '\t')) position++;
                if (position + 1 >= _text.Length || _text[position] != '/' || _text[position + 1] != '/') return "";

                Position = position;
                return ReadLineComment();
            }

            public string ReadString()
            {
                if (Peek != '"') throw Fail("Expected a name or text in quotes");
                int start = Position;
                Take();

                while (!End && Peek != '"')
                {
                    if (Peek == '\n') throw Fail("Text is missing its closing quote");
                    if (Peek == '\\') Take();
                    Take();
                }

                if (End) throw Fail("Text is missing its closing quote");
                Take();

                try
                {
                    return JsonConvert.DeserializeObject<string>(_text.Substring(start, Position - start),
                        new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
                }
                catch (JsonException)
                {
                    throw Fail("Text holds a backslash that is not doubled");
                }
            }

            public string ReadWord()
            {
                int start = Position;
                while (!End && (char.IsLetterOrDigit(Peek) || Peek == '-' || Peek == '+' || Peek == '.')) Take();
                if (Position == start) throw Fail("A value is missing");
                return _text.Substring(start, Position - start);
            }

            private bool Starts(string marker) => string.CompareOrdinal(_text, Position, marker, 0, marker.Length) == 0;

            private string ReadLineComment()
            {
                int end = _text.IndexOf('\n', Position);
                if (end < 0) end = _text.Length;
                var comment = _text.Substring(Position + 2, end - Position - 2).Trim();
                Position = end;
                return comment;
            }
        }
    }
}
