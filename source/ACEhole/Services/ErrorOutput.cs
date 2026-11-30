using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ACEhole
{
    public class ErrorOutput
    {
        public const int ShownPerWindow = 40;
        public const int SavedLines     = 2000;

        private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan Notice = TimeSpan.FromSeconds(5);

        private readonly string _folder;
        private readonly object _lock = new object();

        private StreamWriter _writer;
        private bool         _unwritable;
        private DateTime     _windowStart = DateTime.MinValue;
        private DateTime     _noticed     = DateTime.MinValue;
        private int          _shown;
        private int          _hidden;

        public ErrorOutput(string folder) => _folder = folder;

        public int    Total     { get; private set; }
        public string SavedFile { get; private set; }

        public List<string> Add(string line, DateTime now)
        {
            lock (_lock)
            {
                var show = new List<string>();
                Total++;
                Save(line, now);

                if (now - _windowStart >= Window)
                {
                    Summarise(show);
                    _windowStart = now;
                    _shown = 0;
                }

                if (_shown < ShownPerWindow)
                {
                    _shown++;
                    show.Add($"[STDERR] {line}");
                }
                else
                {
                    if (++_hidden == 1)
                    {
                        _noticed = now;
                        show.Add($"[ACEhole] The server is writing many error lines, so not all are shown.{Where()}");
                    }
                    else if (now - _noticed >= Notice)
                    {
                        _noticed = now;
                        show.Add($"[ACEhole] Still receiving errors: {Total:N0} lines so far.");
                    }
                }

                return show;
            }
        }

        public List<string> Finish()
        {
            lock (_lock)
            {
                var show = new List<string>();
                Summarise(show);

                _writer?.Dispose();
                _writer = null;
                _unwritable = true;

                return show;
            }
        }

        private void Summarise(List<string> show)
        {
            if (_hidden == 0) return;

            show.Add($"[ACEhole] {_hidden:N0} error line{(_hidden == 1 ? " was" : "s were")} not shown.{Where()}");
            _hidden = 0;
        }

        private string Where()
            => SavedFile == null ? "" : $" The first {SavedLines:N0} are saved in {SavedFile}";

        private void Save(string line, DateTime now)
        {
            if (_unwritable || Total > SavedLines) return;

            try
            {
                if (_writer == null)
                {
                    Directory.CreateDirectory(_folder);
                    var path = Path.Combine(_folder, $"ServerError_{now:yyyy-MM-dd_HH-mm-ss-fff}.log");
                    _writer = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false))
                    {
                        AutoFlush = true
                    };
                    SavedFile = path;
                }

                _writer.WriteLine(line);

                if (Total == SavedLines)
                {
                    _writer.Dispose();
                    _writer = null;
                    _unwritable = true;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _unwritable = true;
                SavedFile = null;
            }
        }
    }
}
