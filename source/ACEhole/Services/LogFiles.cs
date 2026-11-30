using System;
using System.IO;
using System.Text.RegularExpressions;

namespace ACEhole
{
    public static class LogFiles
    {
        public static string Current(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return path;

            try
            {
                var folder = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!Directory.Exists(folder)) return path;

                var name      = Path.GetFileNameWithoutExtension(path);
                var extension = Path.GetExtension(path);
                var numbered  = new Regex($"^{Regex.Escape(name)}_(\\d{{3,9}}){Regex.Escape(extension)}$", RegexOptions.IgnoreCase);

                string latest = null;
                int highest = -1;

                foreach (var file in Directory.GetFiles(folder, $"{name}_*{extension}"))
                {
                    var match = numbered.Match(Path.GetFileName(file));
                    if (!match.Success) continue;

                    int number = int.Parse(match.Groups[1].Value);
                    if (number <= highest) continue;

                    highest = number;
                    latest  = file;
                }

                if (latest == null) return path;
                if (File.Exists(path) && File.GetLastWriteTimeUtc(latest) < File.GetLastWriteTimeUtc(path)) return path;

                return latest;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                return path;
            }
        }
    }
}