using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ACEhole
{
    public class ModLogEntry
    {
        public string Text      { get; set; }
        public bool   IsProblem { get; set; }
    }

    public static class ModLog
    {
        private const int MaxBytes   = 16 * 1024 * 1024;
        private const int MaxEntries = 300;
        private const int MaxLines   = 60;

        private static readonly Regex Start   = new Regex(@"^\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}", RegexOptions.Compiled);
        private static readonly Regex Problem = new Regex(@"^\S+ \S+ \[[^\]]*\] (WARN|WRN|ERROR|ERR|FATAL|FTL)\b", RegexOptions.Compiled);

        public static List<ModLogEntry> Read(string logPath, string mod, bool problemsOnly)
        {
            logPath = LogFiles.Current(logPath);

            if (string.IsNullOrWhiteSpace(logPath) || !File.Exists(logPath))
                throw new FileNotFoundException("The server log file was not found. Check Log File Path in Settings.");

            var mention = new Regex($@"(?<![A-Za-z0-9_]){Regex.Escape(mod)}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase);
            var found = new Queue<ModLogEntry>();
            var lines = new List<string>();

            void Finish()
            {
                if (lines.Count == 0) return;

                if (lines.Any(l => mention.IsMatch(l)))
                {
                    var problem = Problem.IsMatch(lines[0]) || lines.Any(l => l.Contains("Exception"));
                    if (!problemsOnly || problem)
                    {
                        var shown = lines.Take(MaxLines).ToList();
                        if (lines.Count > MaxLines) shown.Add($"... {lines.Count - MaxLines} more lines");

                        found.Enqueue(new ModLogEntry { Text = string.Join(Environment.NewLine, shown), IsProblem = problem });
                        if (found.Count > MaxEntries) found.Dequeue();
                    }
                }
                lines.Clear();
            }

            using (var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool partial = stream.Length > MaxBytes;
                if (partial) stream.Seek(-MaxBytes, SeekOrigin.End);

                using var reader = new StreamReader(stream, Encoding.UTF8);
                if (partial) reader.ReadLine();

                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (Start.IsMatch(line)) Finish();
                    lines.Add(line);
                }
                Finish();
            }

            return found.ToList();
        }
    }
}
