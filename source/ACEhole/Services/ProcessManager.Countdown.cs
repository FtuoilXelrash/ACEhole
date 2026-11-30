using System;
using System.Linq;
using System.Threading.Tasks;

namespace ACEhole
{
    public partial class ProcessManager
    {
        public const int MaximumCountdownSecs = 86400;

        private const int EarlyExitSecs  = 15;
        private const int CancelSettleMs = 1500;

        private readonly ShutdownWatch _shutdown = new ShutdownWatch();
        private volatile bool _planned;
        private DateTime      _plannedDue;
        private int           _expectedCancels;

        public event EventHandler CountdownChanged;

        public bool      RestartPending    => _planned;
        public bool      ShutdownCounting  => _planned || _shutdown.Counting;
        public DateTime? CountdownDue      => _planned ? _plannedDue : _shutdown.Counting ? _shutdown.Due : null;

        public string BeginCountdownRestart(int seconds, string message)
        {
            if (!IsRunning || State != ServerState.Running) return "The server is not running.";
            if (ShutdownCounting) return "A shutdown is already counting down.";

            seconds = Math.Clamp(seconds, 0, MaximumCountdownSecs);
            var text = CleanMessage(message);

            _planned = true;
            _plannedDue = DateTime.Now.AddSeconds(seconds);

            OnOutput($"[ACEhole] Restart in {Describe(seconds)}. The server warns players during the countdown.");
            Logger.Info($"Countdown restart: {seconds}s");
            SendCommand($"set-shutdown-interval {seconds}");
            SendCommand(text.Length == 0 ? "shutdown" : $"shutdown {text}");

            CountdownChanged?.Invoke(this, EventArgs.Empty);
            return null;
        }

        public string CancelCountdownRestart()
        {
            if (!_planned) return "No restart is counting down.";
            if (DateTime.Now >= _plannedDue.AddSeconds(-1)) return "The countdown has ended, so the restart is already under way.";

            _planned = false;
            SendCancel();
            RestoreInterval();
            OnOutput("[ACEhole] Restart cancelled.");
            Logger.Info("Countdown restart cancelled.");

            CountdownChanged?.Invoke(this, EventArgs.Empty);
            return null;
        }

        public static string CleanMessage(string message)
        {
            var text = new string((message ?? "").Select(c => char.IsControl(c) || c == '"' ? ' ' : c).ToArray());
            return string.Join(" ", text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        public static string Describe(int seconds)
        {
            if (seconds < 60) return $"{seconds} second{(seconds == 1 ? "" : "s")}";

            var time = TimeSpan.FromSeconds(seconds);
            var minutes = (int)time.TotalMinutes;
            var text = $"{minutes} minute{(minutes == 1 ? "" : "s")}";
            return time.Seconds == 0 ? text : $"{text} {time.Seconds} s";
        }

        private void WatchShutdown(string line)
        {
            var signal = _shutdown.Observe(line, DateTime.Now);

            if (signal == ShutdownSignal.Cancelled)
            {
                if (_expectedCancels > 0)
                    _expectedCancels--;
                else if (_planned)
                {
                    _planned = false;
                    RestoreInterval();
                    OnOutput("[ACEhole] The shutdown was cancelled on the server, so the planned restart is off.");
                    Logger.Info("Countdown restart cancelled on the server.");
                }
            }

            if (signal != ShutdownSignal.None)
                CountdownChanged?.Invoke(this, EventArgs.Empty);
        }

        private async Task<bool> EndCountdownAsync()
        {
            bool planned = _planned;
            _planned = false;

            if (!planned && !_shutdown.Counting) return true;

            var due = planned ? _plannedDue : _shutdown.Due;
            if (due != null && DateTime.Now >= due.Value.AddMilliseconds(-CancelSettleMs)) return false;

            OnOutput("[ACEhole] Ending the countdown first.");
            SendCancel();
            await Task.Delay(CancelSettleMs);
            _shutdown.Reset();
            return true;
        }

        private bool TakePlannedExit()
        {
            bool planned = _planned && DateTime.Now >= _plannedDue.AddSeconds(-EarlyExitSecs);
            _planned = false;
            _shutdown.Reset();
            return planned;
        }

        private async Task CompleteRestartAsync()
        {
            var run = _cts;

            SetState(ServerState.Stopped);
            var ran = await BackUpAfterShutdownAsync();
            if (_closing || _cts != run) return;

            SetState(ServerState.Restarting);
            await Task.Delay(_config.Server.RestartDelaySecs * 1000);

            if (_closing || _cts != run || State != ServerState.Restarting) return;

            run?.Cancel();
            await StartAsync(true, ran);
        }

        private void ResetCountdown()
        {
            _planned = false;
            _expectedCancels = 0;
            _shutdown.Reset();
        }

        private void SendCancel()
        {
            _expectedCancels++;
            SendCommand("cancel-shutdown");
        }

        private void RestoreInterval()
            => SendCommand($"set-shutdown-interval {ServerConfigFile.ShutdownDelay(_config.Server.AceExePath)}");
    }
}
