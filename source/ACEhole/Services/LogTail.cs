using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ACEhole
{
    public sealed class LogTail : IDisposable
    {
        private const int MaxLinesPerRead = 500;
        private static readonly TimeSpan NewFileCheck = TimeSpan.FromSeconds(1);

        private readonly string        _path;
        private readonly string        _startFile;
        private readonly long          _startLength;
        private readonly StringBuilder _partial = new StringBuilder();
        private readonly byte[]        _bytes   = new byte[4096];
        private readonly char[]        _buffer  = new char[4100];

        private FileStream   _stream;
        private Decoder      _decoder;
        private DateTime     _checked = DateTime.UtcNow;
        private long         _resume;
        private int          _next;
        private int          _count;

        public string CurrentFile { get; private set; }

        public LogTail(string path)
        {
            _path        = path;
            _startFile   = LogFiles.Current(path);
            _startLength = Length(_startFile);
        }

        public List<string> Read()
        {
            var lines = new List<string>();
            if (_stream == null && !Open(LogFiles.Current(_path))) return lines;

            try
            {
                Collect(lines);
                if (lines.Count > 0 || DateTime.UtcNow - _checked < NewFileCheck) return lines;

                _checked = DateTime.UtcNow;
                var latest = LogFiles.Current(_path);

                if (!string.Equals(latest, CurrentFile, StringComparison.OrdinalIgnoreCase) && File.Exists(latest))
                {
                    Collect(lines);
                    FlushPartial(lines);
                    Close();
                    if (Open(latest)) Collect(lines);
                }
                else if (_stream.Length < _stream.Position)
                {
                    _stream.Seek(0, SeekOrigin.Begin);
                    _decoder.Reset();
                    _partial.Clear();
                    _next = _count = 0;
                }
            }
            catch (IOException)
            {
                _resume = _stream?.Position ?? 0;
                Close();
            }

            return lines;
        }

        public List<string> Finish()
        {
            var lines = new List<string>();
            List<string> more;

            while ((more = Read()).Count > 0)
                lines.AddRange(more);

            FlushPartial(lines);
            return lines;
        }

        public void Dispose() => Close();

        private bool Open(string file)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) return false;

            try
            {
                _stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

                long start = 0;
                if (CurrentFile == null && string.Equals(file, _startFile, StringComparison.OrdinalIgnoreCase))
                    start = _startLength;
                else if (string.Equals(file, CurrentFile, StringComparison.OrdinalIgnoreCase))
                    start = _resume;
                if (start > _stream.Length) start = 0;

                _stream.Seek(start, SeekOrigin.Begin);
                _decoder = Encoding.UTF8.GetDecoder();
                CurrentFile = file;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Close();
                return false;
            }
        }

        private void Collect(List<string> lines)
        {
            while (lines.Count < MaxLinesPerRead)
            {
                if (_next >= _count)
                {
                    int read = _stream.Read(_bytes, 0, _bytes.Length);
                    if (read == 0) return;

                    _count = _decoder.GetChars(_bytes, 0, read, _buffer, 0, false);
                    _next  = 0;
                    continue;
                }

                char c = _buffer[_next++];

                if (c == '\n')
                {
                    lines.Add(_partial.ToString().TrimEnd('\r'));
                    _partial.Clear();
                }
                else if (c != '\uFEFF')
                    _partial.Append(c);
            }
        }

        private void FlushPartial(List<string> lines)
        {
            if (_partial.Length == 0) return;

            lines.Add(_partial.ToString().TrimEnd('\r'));
            _partial.Clear();
        }

        private void Close()
        {
            _stream?.Dispose();
            _stream = null;
            _next = _count = 0;
        }

        private static long Length(string file)
        {
            try
            {
                return File.Exists(file) ? new FileInfo(file).Length : 0;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }
}