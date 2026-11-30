using System;
using System.Text.RegularExpressions;

namespace ACEhole
{
    public enum ShutdownSignal { None, Started, Cancelled }

    public class ShutdownWatch
    {
        private static readonly Regex _remaining =
            new Regex(@"The server will shut down in (\d+) (second|minute)", RegexOptions.Compiled);

        public bool      Counting { get; private set; }
        public DateTime? Due      { get; private set; }

        public ShutdownSignal Observe(string line, DateTime now)
        {
            if (string.IsNullOrEmpty(line) || line.Contains("[Chat]")) return ShutdownSignal.None;

            if (line.Contains("initiated a complete server shutdown @ "))
            {
                Counting = true;
                Due = null;
                return ShutdownSignal.Started;
            }

            if (line.Contains("The server shut down has been cancelled @ "))
            {
                Reset();
                return ShutdownSignal.Cancelled;
            }

            if (Counting)
            {
                var match = _remaining.Match(line);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var amount))
                    Due = now.AddSeconds(match.Groups[2].Value == "minute" ? amount * 60.0 : amount);
            }

            return ShutdownSignal.None;
        }

        public void Reset()
        {
            Counting = false;
            Due = null;
        }
    }
}
