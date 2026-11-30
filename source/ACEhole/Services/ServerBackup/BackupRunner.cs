using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ACEhole
{
    public interface IBackupServer
    {
        string      AceExePath            { get; }
        ServerState State                 { get; }
        bool        AutoRestart           { get; }
        bool        OtherServerRunning();
        Task        AnnounceAsync(string message);
        Task        StopAsync();
        Task        StartAsync();
        void        Hold(bool held);
    }

    public class BackupRunner
    {
        private static readonly int[] WarningPoints = { 30, 15, 10, 5, 2, 1 };

        private readonly IBackupServer _server;
        private volatile bool          _abandoned;
        private Task                   _work = Task.CompletedTask;

        public BackupRunner(IBackupServer server) => _server = server;

        public Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

        public bool HoldingServer { get; private set; }

        public static List<int> Warnings(int minutes)
            => minutes <= 0
                ? new List<int>()
                : new[] { minutes }.Concat(WarningPoints.Where(p => p < minutes)).ToList();

        public void Abandon(CancellationTokenSource[] running)
        {
            _abandoned = true;

            foreach (var source in running)
                source.Cancel();

            _work.Wait(TimeSpan.FromSeconds(10));
        }

        public async Task<BackupResult> RunAsync(BackupJob job, BackupSettings settings, IProgress<string> progress,
                                                 Action<string> log, CancellationToken ct)
        {
            var snapshot = job.Clone();
            var watch = Stopwatch.StartNew();
            BackupResult result;

            try
            {
                var plan = BackupPlan.Create(snapshot, settings, _server.AceExePath);

                result = snapshot.StopServer
                    ? await RunStoppedAsync(snapshot, plan, progress, log, ct)
                    : await CopyAsync(snapshot, plan, progress, ct);
            }
            catch (OperationCanceledException)
            {
                result = new BackupResult { Cancelled = true, Message = "Cancelled", Duration = watch.Elapsed };
            }
            catch (BackupException ex)
            {
                result = new BackupResult { Message = ex.Message, Duration = watch.Elapsed };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                result = new BackupResult { Message = ex.Message, Duration = watch.Elapsed };
            }

            BackupEngine.AppendJobLog(snapshot, result);
            return result;
        }

        private async Task<BackupResult> CopyAsync(BackupJob job, BackupPlan plan, IProgress<string> progress, CancellationToken ct)
        {
            var work = Task.Run(() => BackupEngine.Run(job, plan, progress, ct));
            _work = work;
            return await work;
        }

        private async Task<BackupResult> RunStoppedAsync(BackupJob job, BackupPlan plan, IProgress<string> progress,
                                                         Action<string> log, CancellationToken ct)
        {
            CheckServer();

            var warnings = _server.State == ServerState.Running ? Warnings(job.WarnMinutes) : new List<int>();

            for (int i = 0; i < warnings.Count && _server.State == ServerState.Running; i++)
            {
                int left = warnings[i];
                var message = $"The server will go down for a backup in {left} minute{(left == 1 ? "" : "s")}.";
                log($"Players warned: {left} minute{(left == 1 ? "" : "s")}");
                progress?.Report($"Waiting {left} min before stopping the server...");

                try
                {
                    await _server.AnnounceAsync(message);
                    int next = i + 1 < warnings.Count ? warnings[i + 1] : 0;
                    await Delay(TimeSpan.FromMinutes(left - next), ct);
                }
                catch (OperationCanceledException)
                {
                    if (!_abandoned && _server.State == ServerState.Running)
                        await _server.AnnounceAsync("The server backup was cancelled.");
                    throw;
                }
            }

            ct.ThrowIfCancellationRequested();
            CheckServer();

            bool restart = _server.State == ServerState.Running ||
                           (_server.State == ServerState.Crashed && _server.AutoRestart);
            BackupResult result;

            HoldingServer = true;
            _server.Hold(true);

            try
            {
                if (restart)
                {
                    log("Stopping the server");
                    progress?.Report("Stopping the server...");
                    await _server.StopAsync();

                    var stopping = Stopwatch.StartNew();
                    while (_server.State != ServerState.Stopped && stopping.Elapsed.TotalSeconds < 30)
                        await Task.Delay(250);

                    if (_server.State != ServerState.Stopped)
                        throw new BackupException("The server did not stop, so nothing was backed up.");
                }

                ct.ThrowIfCancellationRequested();
                result = await CopyAsync(job, plan, progress, ct);
            }
            finally
            {
                HoldingServer = false;
                _server.Hold(false);

                if (restart && !_abandoned && _server.State == ServerState.Stopped)
                {
                    log("Starting the server again");
                    await _server.StartAsync();
                }
            }

            if (restart && !_abandoned && _server.State == ServerState.Stopped)
            {
                result.Success = false;
                result.Message = $"The server did not start again. Backup: {result.Message}";
            }

            return result;
        }

        private void CheckServer()
        {
            if (_server.State == ServerState.Starting || _server.State == ServerState.Stopping ||
                _server.State == ServerState.Restarting)
                throw new BackupException("The server is starting or stopping, so the backup did not run.");

            if (_server.State != ServerState.Running && _server.OtherServerRunning())
                throw new BackupException("ACE is running but was not started by ACEhole, so it cannot be stopped for the backup.");
        }
    }
}
