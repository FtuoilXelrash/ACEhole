using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ACEhole
{
    public enum ServerState
    {
        Stopped,
        Starting,
        Running,
        Stopping,
        Crashed,
        Restarting
    }

    public class ProcessSample
    {
        public int      Pid           { get; set; }
        public long     WorkingSet    { get; set; }
        public long     PrivateMemory { get; set; }
        public int      Threads       { get; set; }
        public TimeSpan CpuTime       { get; set; }
    }

    public partial class ProcessManager : IDisposable
    {
        private const string StopCommand            = "stop-now";
        private const int    StopNoticeSecs         = 10;
        private const int    MinimumStopTimeoutSecs = 30;
        private const int    LogNoticeSecs          = 120;

        public ServerState State     { get; private set; } = ServerState.Stopped;
        public bool IsRunning        => _process != null && !_process.HasExited;
        public int  Pid              => (_process != null && !_process.HasExited) ? _process.Id : 0;

        public string ControlKey      { get; private set; } = "";

        public event EventHandler<ServerState> StateChanged;
        public event EventHandler<string>      OutputReceived;
        public event EventHandler<int>         ServerExited;
        public event EventHandler              ServerStarted;

        private Process   _process;
        private AppConfig _config;
        private CancellationTokenSource _cts;
        private bool _intentionalStop = false;
        private bool _disposed        = false;
        private readonly SynchronizationContext _context = SynchronizationContext.Current;

        // Strip ANSI/VT escape sequences
        private static readonly Regex _ansiRegex =
            new Regex(@"\x1B\[[\d;]*[A-Za-z]|\x1B.", RegexOptions.Compiled);

        public ProcessManager(AppConfig config) { _config = config; }
        public void UpdateConfig(AppConfig config) { _config = config; }

        // ── Public API ─────────────────────────────────────────────────

        public Task StartServerAsync() => StartAsync(true, null);

        public async Task StartAsync(bool runBackups, ICollection<Guid> alreadyRun)
        {
            if (IsRunning) { Logger.Warning("StartAsync: already running."); return; }
            if (_closing || _preparing || WaitingForBackups) { Logger.Warning("StartAsync: waiting for a backup."); return; }

            _intentionalStop = false;
            var run = _cts = new CancellationTokenSource();

            Logger.Info("=== Server start sequence ===");
            Logger.Debug($"  Exe:     {_config.Server.AceExePath}");
            Logger.Debug($"  LogFile: {_config.Server.LogFilePath}");

            try
            {
                if (runBackups)
                {
                    await BackUpBeforeStartAsync(alreadyRun, run.Token);
                    if (run.IsCancellationRequested || _closing || IsRunning) return;
                }

                LaunchServer();
            }
            catch (OperationCanceledException)
            {
                Logger.Info("Start sequence cancelled.");
                SetState(ServerState.Stopped);
            }
            catch (Exception ex)
            {
                OnOutput($"[ACEhole] ERROR starting server: {ex.Message}");
                Logger.Error("StartServerAsync failed", ex);
                SetState(ServerState.Stopped);
            }
        }

        public Task StopServerAsync() => StopAsync(true);

        public async Task<List<Guid>> StopAsync(bool runBackups)
        {
            Logger.Info($"StopAsync — IsRunning={IsRunning}");
            if (State == ServerState.Stopping) return new List<Guid>();

            _intentionalStop = true;

            if (!IsRunning) { _cts?.Cancel(); SetState(ServerState.Stopped); return new List<Guid>(); }

            SetState(ServerState.Stopping);

            if (await EndCountdownAsync())
            {
                OnOutput($"[ACEhole] Sending '{StopCommand}' to server. Waiting for it to save and exit...");
                SendCommand(StopCommand);
            }
            else
                OnOutput("[ACEhole] The server is already shutting down. Waiting for it to save and exit...");

            int timeout = Math.Max(MinimumStopTimeoutSecs, _config.Server.StopTimeoutSecs);
            var watch = Stopwatch.StartNew();
            int nextNotice = StopNoticeSecs;

            while (IsRunning && watch.Elapsed.TotalSeconds < timeout)
            {
                await Task.Delay(500);

                if (IsRunning && watch.Elapsed.TotalSeconds >= nextNotice)
                {
                    OnOutput($"[ACEhole] Server is still shutting down ({nextNotice}s of {timeout}s)...");
                    nextNotice += StopNoticeSecs;
                }
            }

            if (IsRunning)
            {
                OnOutput($"[ACEhole] Server did not exit within {timeout}s. Force-killing the process.");
                Logger.Warning($"Force-killing server after {timeout}s wait.");
                try { _process.Kill(); } catch (Exception ex) { Logger.Warning($"Kill failed: {ex.Message}"); }
            }

            _cts?.Cancel();
            Logger.Info("Server stopped.");
            SetState(ServerState.Stopped);

            return runBackups ? await BackUpAfterShutdownAsync() : new List<Guid>();
        }

        public void ForceStop()
        {
            if (!IsRunning) return;

            _intentionalStop = true;
            _planned = false;
            OnOutput("[ACEhole] Force stop: ending the server process. Anything not saved is lost.");
            Logger.Warning("Force stop requested.");
            try { _process.Kill(); } catch (Exception ex) { Logger.Warning($"Kill failed: {ex.Message}"); }
        }

        public async Task RestartServerAsync()
        {
            Logger.Info("Restart requested.");
            SetState(ServerState.Restarting);
            var ran = await StopAsync(true);
            if (_closing) return;
            await Task.Delay(_config.Server.RestartDelaySecs * 1000);
            await StartAsync(true, ran);
        }

        public void SendCommand(string command)
        {
            if (!IsRunning || _process.StandardInput == null)
            {
                Logger.Warning($"SendCommand ignored — server not running: {command}");
                return;
            }
            try
            {
                _process.StandardInput.WriteLine(command);
                Logger.Debug($"stdin > {command}");
            }
            catch (Exception ex) { Logger.Warning($"SendCommand failed: {ex.Message}"); }
        }

        public ProcessSample Sample()
        {
            if (!IsRunning) return null;
            try
            {
                _process.Refresh();
                return new ProcessSample
                {
                    Pid           = _process.Id,
                    WorkingSet    = _process.WorkingSet64,
                    PrivateMemory = _process.PrivateMemorySize64,
                    Threads       = _process.Threads.Count,
                    CpuTime       = _process.TotalProcessorTime
                };
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        public long GetWorkingSetBytes()
        {
            if (!IsRunning) return 0;
            try { _process.Refresh(); return _process.WorkingSet64; }
            catch { return 0; }
        }

        public TimeSpan GetTotalProcessorTime()
        {
            if (!IsRunning) return TimeSpan.Zero;
            try { _process.Refresh(); return _process.TotalProcessorTime; }
            catch { return TimeSpan.Zero; }
        }

        // ── Launch ─────────────────────────────────────────────────────

        private void LaunchServer()
        {
            SetState(ServerState.Starting);
            ResetCountdown();

            string aceDir = Path.GetDirectoryName(_config.Server.AceExePath);

            OnOutput("[ACEhole] ─────────────────────────────────────────────");
            OnOutput($"[ACEhole] Exe:     {_config.Server.AceExePath}");
            OnOutput($"[ACEhole] WorkDir: {aceDir}");
            OnOutput($"[ACEhole] Tailing: {_config.Server.LogFilePath}");
            OnOutput("[ACEhole] ─────────────────────────────────────────────");

            Logger.Info("Launching ACE.Server.exe");
            Logger.Debug($"WorkDir: {aceDir}");

            var psi = new ProcessStartInfo
            {
                FileName               = _config.Server.AceExePath,
                Arguments              = "",
                WorkingDirectory       = aceDir,   // CRITICAL: ACE loads config files from working dir
                UseShellExecute        = false,
                CreateNoWindow         = true,
                WindowStyle            = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = false,    // tailing log file instead
                RedirectStandardError  = true,
                RedirectStandardInput  = true
            };

            ControlKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            psi.Environment["ACEHOLE_KEY"] = ControlKey;

            _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _process.ErrorDataReceived += Process_Error;
            _process.Exited            += Process_Exited;

            var tail = new LogTail(_config.Server.LogFilePath);

            _process.Start();
            _process.BeginErrorReadLine();

            Logger.StartConsoleLog();
            Logger.Info($"Process started — PID {_process.Id}");

            SetState(ServerState.Running);
            ServerStarted?.Invoke(this, EventArgs.Empty);

            // Tail the ACE log file for all console output
            _ = TailLogFileAsync(tail, _config.Server.LogFilePath, _cts.Token);
        }

        // ── Log file tailer ────────────────────────────────────────────
        // Primary console source — immune to CLS/stdout-stall issues.

        private async Task TailLogFileAsync(LogTail tail, string logPath, CancellationToken ct)
        {
            OnOutput($"[ACEhole] Waiting for log file: {logPath}");
            Logger.Debug($"Log tailer waiting for: {logPath}");

            void Show(string raw)
            {
                var line = _ansiRegex.Replace(raw, "");
                if (string.IsNullOrEmpty(line)) return;

                OnOutput(line);
                Logger.LogConsole(line);
                WatchShutdown(line);
            }

            string reading = null;
            bool noticed = false;
            var waiting = Stopwatch.StartNew();

            void ShowAll(List<string> lines)
            {
                if (lines.Count > 0 && tail.CurrentFile != reading)
                {
                    OnOutput(reading == null ? "[ACEhole] Log file active." : $"[ACEhole] The server moved to a new log file: {tail.CurrentFile}");
                    Logger.Info($"Log tailer reading: {tail.CurrentFile}");
                    reading = tail.CurrentFile;
                }

                foreach (var line in lines)
                    Show(line);
            }

            try
            {
                while (IsRunning && !ct.IsCancellationRequested)
                {
                    var lines = tail.Read();
                    ShowAll(lines);
                    if (lines.Count > 0) continue;

                    if (reading == null && !noticed && waiting.Elapsed.TotalSeconds >= LogNoticeSecs)
                    {
                        noticed = true;
                        OnOutput("[ACEhole] The server has written nothing to its log after 2 minutes. It may be stalled, or the log file path in Settings may be wrong.");
                        Logger.Warning($"Nothing written to the log: {logPath}");
                    }

                    await Task.Delay(80, CancellationToken.None);
                }

                ShowAll(tail.Finish());
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Logger.Warning($"Log tailer error: {ex.Message}");
            }
            finally
            {
                tail.Dispose();
            }

            Logger.Debug("Log tailer stopped.");
        }

        // ── Process events ─────────────────────────────────────────────

        private void Process_Error(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = $"[STDERR] {e.Data}";
            OnOutput(line);
            Logger.Debug(line);
        }

        private void Process_Exited(object sender, EventArgs e)
        {
            int code = 0;
            try { code = _process?.ExitCode ?? 0; } catch { }
            Logger.Info($"Server exited. Code={code}  Intentional={_intentionalStop}");
            ServerExited?.Invoke(this, code);

            bool planned = TakePlannedExit();
            CountdownChanged?.Invoke(this, EventArgs.Empty);

            if (!_intentionalStop && planned)
            {
                OnOutput("[ACEhole] The server shut down as planned. Starting it again...");
                if (_context != null) _context.Post(_ => { _ = CompleteRestartAsync(); }, null);
                else _ = CompleteRestartAsync();
            }
            else if (!_intentionalStop && _config.Server.AutoRestartOnCrash)
            {
                SetState(ServerState.Crashed);
                int delay = _config.Server.RestartDelaySecs;
                OnOutput($"[ACEhole] Server crashed (exit {code}) — auto-restarting in {delay}s...");
                Logger.Warning($"Crash detected (code {code}). Restart in {delay}s.");
                _ = Task.Run(async () =>
                {
                    await Task.Delay(delay * 1000);
                    if (!_intentionalStop) { Logger.Info("Auto-restart."); await StartAsync(false, null); }
                });
            }
            else if (!_intentionalStop)
            {
                SetState(ServerState.Crashed);
            }
        }

        private void OnOutput(string line) => OutputReceived?.Invoke(this, line);

        private void SetState(ServerState state)
        {
            var prev = State;
            State = state;
            Logger.Info($"State: {prev} → {state}");
            StateChanged?.Invoke(this, state);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _closing = true;
            _cts?.Cancel();
            try { if (IsRunning) _process?.Kill(); } catch { }
            _process?.Dispose();
            Logger.Debug("ProcessManager disposed.");
        }
    }
}
