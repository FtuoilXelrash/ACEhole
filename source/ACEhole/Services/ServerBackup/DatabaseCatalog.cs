using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ACEhole
{
    public class DatabaseChoice
    {
        public string Name  { get; set; }
        public string Login { get; set; }
        public string Role  { get; set; } = "";
    }

    public class DatabaseCatalog
    {
        public List<DatabaseChoice> Databases { get; } = new List<DatabaseChoice>();
        public List<string>         Problems  { get; } = new List<string>();

        public static DatabaseCatalog Read(string aceExePath, string dumpTool, CancellationToken ct)
        {
            var client = DatabaseDump.ClientFor(dumpTool);
            if (client == null)
                throw new BackupException("mysql.exe or mariadb.exe was not found beside the dump tool.");

            var configured = AceServerInfo.Read(aceExePath).Configured();
            var catalog = new DatabaseCatalog();
            var logins = configured.GroupBy(c => (c.Target.Host.ToLowerInvariant(), c.Target.Port, c.Target.User, c.Target.Password))
                                   .Select(g => g.First())
                                   .ToList();

            foreach (var (section, login) in logins)
            {
                try
                {
                    foreach (var name in DatabaseDump.ListDatabases(client, login, ct))
                        if (!catalog.Databases.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
                            catalog.Databases.Add(new DatabaseChoice { Name = name, Login = section });
                }
                catch (BackupException ex)
                {
                    catalog.Problems.Add(ex.Message);
                }
            }

            if (catalog.Databases.Count == 0 && catalog.Problems.Count > 0)
                throw new BackupException(catalog.Problems[0]);

            foreach (var database in catalog.Databases)
            {
                var roles = configured.Where(c => string.Equals(c.Target.Database, database.Name, StringComparison.OrdinalIgnoreCase))
                                      .Select(c => c.Section)
                                      .ToList();
                if (roles.Count == 0) continue;

                database.Role = string.Join(", ", roles);
                database.Login = roles[0];
            }

            var sorted = catalog.Databases.OrderBy(d => d.Role.Length == 0)
                                          .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                                          .ToList();
            catalog.Databases.Clear();
            catalog.Databases.AddRange(sorted);

            return catalog;
        }
    }
}
