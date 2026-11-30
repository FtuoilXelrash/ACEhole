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

        private const string ReadyMarker = "Initializing CommandManager";

        private readonly ShutdownWatch _shutdown = new ShutdownWatch();
        private volatile bool _planned;
        private DateTime      _plannedDue;
        private int           _expectedCancels;
        private bool          _confirmed;
        private int           _countdown;

        public bool ServerReady { get; private set; }

        public TimeSpan ConfirmTimeout { get; set; } = TimeSpan.FromSeconds(30);

        public event EventHandler CountdownChanged;

        public bool      RestartPending    => _planned;
        public bool      ShutdownCounting  => _planned || _shutdown.Counting;
        public DateTime? CountdownDue      => _planned ? _plannedDue : _shutdown.Counting ? _shutdown.Due : null;

        public string BeginCountdownRestart(int seconds, string message)
        {
            if (!IsRunning || State != ServerState.Running) return "The server is not running.";
            if (!ServerReady) return "The server has not reported that it finished starting, so it cannot take a countdown yet.";
            if (ShutdownCounting) return "A shutdown is already counting down.";

            seconds = Math.Clamp(seconds, 0, MaximumCountdownSecs);
            var text = CleanMessage(message);

            _planned = true;
            _confirmed = false;
            _plannedDue = DateTime.Now.AddSeconds(seconds);
            var countdown = ++_countdown;

            OnOutput($"[ACEhole] Restart in {Describe(seconds)}. The server warns players during the countdown.");
            Logger.Info($"Countdown restart: {seconds}s");
            SendCommand($"set-shutdown-interval {seconds}");
            SendCommand(text.Length == 0 ? "shutdown" : $"shutdown {text}");

            CountdownChanged?.Invoke(this, EventArgs.Empty);
            _ = RequireConfirmationAsync(countdown);
            return null;
        }

        private async Task RequireConfirmationAsync(int countdown)
        {
            await Task.Delay(ConfirmTimeout);

            if (countdown != _countdown || !_planned || _confirmed || !IsRunning) return;

            _planned = false;
            SendCancel();
            RestoreInterval();

            var text = $"The server did not confirm the countdown within {Describe((int)Math.Ceiling(ConfirmTimeout.TotalSeconds))}, so the restart was cancelled.";
            OnOutput($"[ACEhole] {text}");
            Logger.Warning(text);
            CountdownChanged?.Invoke(this, EventArgs.Empty);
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
            if (!ServerReady && line.Contains(ReadyMarker) && !line.Contains("[Chat]"))
            {
                ServerReady = true;
                Logger.Info("The server can take commands.");
                CountdownChanged?.Invoke(this, EventArgs.Empty);
            }

            var signal = _shutdown.Observe(line, DateTime.Now);

            if (signal == ShutdownSignal.Started && _planned && !_confirmed)
            {
                _confirmed = true;
                Logger.Info("The server confirmed the countdown.");
            }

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

        private bool TakePlannedExit(int exitCode)
        {
            bool planned = _planned && exitCode == 0 && DateTime.Now >= _plannedDue.AddSeconds(-EarlyExitSecs);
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
            ServerReady = false;
            _confirmed = false;
            _countdown++;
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
