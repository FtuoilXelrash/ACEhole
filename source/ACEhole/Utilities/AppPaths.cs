using System;
using System.IO;

namespace ACEhole
{
    public static class AppPaths
    {
        public static readonly string Root;
        public static readonly string DataDirectory;
        public static readonly string LogsDirectory;
        public static readonly string StartupNote;

        static AppPaths()
        {
            Root            = AppDomain.CurrentDomain.BaseDirectory;
            DataDirectory   = Path.Combine(Root, "data");
            LogsDirectory   = Path.Combine(Root, "logs");

            var earlier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ACEhole", "data");
            StartupNote = CopyEarlierData(earlier, DataDirectory);
        }

        public static string GetConsoleLogDirectory()
            => Path.Combine(LogsDirectory, "Console");

        public static string CopyEarlierData(string from, string to)
        {
            if (Directory.Exists(to) || !Directory.Exists(from)) return null;

            var temporary = to + ".copying";
            try
            {
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
                CopyFolder(from, temporary);
                Directory.Move(temporary, to);
                return $"Settings were copied from {from}. The originals were left in place.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                try
                {
                    if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
                }
                catch (Exception cleanup) when (cleanup is IOException || cleanup is UnauthorizedAccessException) { }

                return $"Settings in {from} could not be copied: {ex.Message}";
            }
        }

        private static void CopyFolder(string from, string to)
        {
            Directory.CreateDirectory(to);

            foreach (var file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));

            foreach (var folder in Directory.GetDirectories(from))
                CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
