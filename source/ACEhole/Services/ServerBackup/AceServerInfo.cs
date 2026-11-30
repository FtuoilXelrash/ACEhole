using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public class DatabaseTarget
    {
        public string Host     { get; set; }
        public int    Port     { get; set; }
        public string Database { get; set; }
        public string User     { get; set; }
        public string Password { get; set; }

        public DatabaseTarget For(string database)
            => new DatabaseTarget { Host = Host, Port = Port, Database = database, User = User, Password = Password };
    }

    public class AceServerInfo
    {
        public static readonly string[] Sections = { "Authentication", "Shard", "World" };

        private JObject _root;

        public string ServerFolder { get; private set; }
        public string ModsFolder   { get; private set; }
        public string DatFolder    { get; private set; }

        public static AceServerInfo Read(string aceExePath)
        {
            if (string.IsNullOrWhiteSpace(aceExePath))
                throw new BackupException("The ACE server path is not set. Set it in Settings.");

            var folder = Path.GetDirectoryName(Path.GetFullPath(aceExePath));
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                throw new BackupException($"The ACE server folder was not found: {folder}");

            var info = new AceServerInfo
            {
                ServerFolder = folder,
                ModsFolder   = ModCatalog.FindModsFolder(aceExePath)
            };

            var config = Path.Combine(folder, "Config.js");
            if (!File.Exists(config)) return info;

            try
            {
                info._root = ModCatalog.ParseJson(File.ReadAllText(config));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                throw new BackupException($"Config.js could not be read ({ex.GetType().Name}).");
            }

            var dats = Text(Section(info._root, "Server"), "DatFilesDirectory");
            if (!string.IsNullOrWhiteSpace(dats))
                info.DatFolder = Path.GetFullPath(dats, folder);

            return info;
        }

        public List<(string Section, DatabaseTarget Target)> Configured()
        {
            var found = new List<(string, DatabaseTarget)>();
            BackupException problem = null;

            foreach (var section in Sections)
            {
                try
                {
                    found.Add((section, Database(section)));
                }
                catch (BackupException ex)
                {
                    problem = ex;
                }
            }

            if (found.Count == 0) throw problem;
            return found;
        }

        public DatabaseTarget Resolve(BackupDatabase wanted)
        {
            var configured = Configured();

            var own = configured.FirstOrDefault(c => string.Equals(c.Target.Database, wanted.Name, StringComparison.OrdinalIgnoreCase));
            if (own.Target != null) return own.Target;

            var login = configured.FirstOrDefault(c => string.Equals(c.Section, wanted.Login, StringComparison.OrdinalIgnoreCase));
            if (login.Target == null) login = configured.FirstOrDefault(c => c.Section == "Shard");
            if (login.Target == null) login = configured[0];

            return login.Target.For(wanted.Name);
        }

        public DatabaseTarget Database(string section)
        {
            if (_root == null)
                throw new BackupException($"Config.js was not found in {ServerFolder}. It holds the database login.");

            var entry = Section(Section(_root, "MySql"), section);
            var database = Text(entry, "Database");
            var user = Text(entry, "Username");

            if (string.IsNullOrWhiteSpace(database) || string.IsNullOrWhiteSpace(user))
                throw new BackupException($"Config.js has no database name or user for MySql {section}.");

            var host = Text(entry, "Host");

            return new DatabaseTarget
            {
                Host     = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host,
                Port     = int.TryParse(Text(entry, "Port"), out var port) && port > 0 ? port : 3306,
                Database = database,
                User     = user,
                Password = Text(entry, "Password") ?? ""
            };
        }

        private static JObject Section(JObject parent, string name)
            => parent?.GetValue(name, StringComparison.OrdinalIgnoreCase) as JObject;

        private static string Text(JObject parent, string name)
            => parent?.GetValue(name, StringComparison.OrdinalIgnoreCase)?.ToString();
    }
}
