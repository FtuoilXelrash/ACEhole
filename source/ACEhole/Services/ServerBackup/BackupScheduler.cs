using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ACEhole
{
    public class BackupLogEntry
    {
        public DateTime Time    { get; set; }
        public string   Job     { get; set; }
        public string   Text    { get; set; }
        public bool     IsError { get; set; }

        public override string ToString()
            => $"{Time:MM-dd-yyyy HH:mm:ss}  {(string.IsNullOrEmpty(Job) ? "" : Job + ": ")}{Text}";
    }

    public class BackupScheduler
    {
        private readonly BackupStore  _store;
        private readonly BackupRunner _runner;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<Guid, CancellationTokenSource>    _active  = new Dictionary<Guid, CancellationTokenSource>();
        private readonly HashSet<Guid>                                _running = new HashSet<Guid>();
        private readonly Dictionary<Guid, (int Attempt, DateTime Due)> _retries = new Dictionary<Guid, (int, DateTime)>();
        private readonly Dictionary<Guid, Task>                        _done    = new Dictionary<Guid, Task>();
        private bool _shutDown;

        public event EventHandler Changed;
        public event Action<BackupLogEntry> Logged;
        public event Action<BackupJob, BackupResult, bool> Finished;

        public BackupScheduler(BackupStore store, BackupRunner runner)
        {
            _store = store;
            _runner = runner;
        }

        private BackupSettings Settings => _store.Settings;

        public bool   Active        => !_shutDown && _active.Count > 0;
        public bool   HoldingServer => _runner.HoldingServer;
        public string Progress      { get; private set; } = "";

        public bool IsActive(BackupJob job)  => _active.ContainsKey(job.Id);
        public bool IsRunning(BackupJob job) => _running.Contains(job.Id);

        public DateTime? RetryDue(BackupJob job)
            => _retries.TryGetValue(job.Id, out var retry) ? retry.Due : (DateTime?)null;

        public void Start(DateTime now)
        {
            foreach (var job in Settings.Jobs)
                job.Anchor = job.RunMissed ? DateTime.MinValue : now;
        }

        public void Forget(BackupJob job) => _retries.Remove(job.Id);

        public void SetPaused(bool paused)
        {
            Settings.SchedulerPaused = paused;
            Save();
            Log("", paused ? "Scheduled backups paused" : "Scheduled backups resumed");
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Tick(DateTime now)
        {
            if (_shutDown || Settings.SchedulerPaused) return;

            foreach (var job in Settings.Jobs.ToList())
            {
                if (!job.Enabled)
                {
                    _retries.Remove(job.Id);
                    continue;
                }
                if (_active.ContainsKey(job.Id)) continue;

                var next = BackupSchedule.NextRun(job);
                if (next != null && next <= now)
                {
                    bool missed = next < now.AddMinutes(-2);
                    if (missed && !job.RunMissed)
                        job.Anchor = now;
                    else
                    {
                        _ = RunAsync(job, missed ? "scheduled, missed run" : "scheduled", true);
                        continue;
                    }
                }

                if (_retries.TryGetValue(job.Id, out var retry) && retry.Due <= now)
                    _ = RunAsync(job, $"retry {retry.Attempt} of {Math.Max(1, Settings.RetryCount)}", true, retry.Attempt);
            }
        }

        public async Task RunAsync(BackupJob job, string trigger, bool scheduled = false, int attempt = 0)
        {
            if (_shutDown || _active.ContainsKey(job.Id)) return;

            _retries.Remove(job.Id);
            using var cancel = new CancellationTokenSource();
            var finished = new TaskCompletionSource();
            _active[job.Id] = cancel;
            _done[job.Id] = finished.Task;
            Changed?.Invoke(this, EventArgs.Empty);
            bool entered = false;

            try
            {
                await _gate.WaitAsync(cancel.Token);
                entered = true;
                cancel.Token.ThrowIfCancellationRequested();
                if (_shutDown) return;

                _running.Add(job.Id);
                var started = DateTime.Now;
                Log(job.Name, $"Backup started ({trigger})");
                Changed?.Invoke(this, EventArgs.Empty);

                var progress = new Progress<string>(text =>
                {
                    if (!_running.Contains(job.Id)) return;
                    Progress = $"{job.Name}: {text}";
                    Changed?.Invoke(this, EventArgs.Empty);
                });

                var result = await _runner.RunAsync(job, Settings, progress, text => Log(job.Name, text), cancel.Token);

                if (_shutDown) return;

                job.LastRun = started;
                job.LastMessage = result.Message;
                job.LastResult = result.Success ? "Success" : result.Cancelled ? "Cancelled" : "Failed";
                if (result.Success)
                {
                    job.LastSuccess = started;
                    job.LastSizeBytes = result.Bytes;
                }

                Log(job.Name, result.Success
                    ? $"Backup completed in {result.Duration.TotalSeconds:N1} s: {result.Message}"
                    : $"Backup {job.LastResult.ToLowerInvariant()}: {result.Message}", !result.Success && !result.Cancelled);

                foreach (var skipped in result.SkippedFiles.Take(5))
                    Log(job.Name, $"Skipped: {skipped}");

                bool retrying = !result.Success && !result.Cancelled && scheduled && PlanRetry(job, attempt);

                Save();
                Finished?.Invoke(job, result, retrying);
            }
            catch (OperationCanceledException) when (!_running.Contains(job.Id))
            {
                Log(job.Name, "Backup cancelled before it started");
            }
            catch (Exception ex)
            {
                Log(job.Name, $"Backup failed unexpectedly: {ex.Message}", true);
                Logger.Error($"Backup '{job.Name}' failed unexpectedly", ex);
            }
            finally
            {
                _running.Remove(job.Id);
                _active.Remove(job.Id);
                _done.Remove(job.Id);
                if (entered) _gate.Release();
                if (_running.Count == 0) Progress = "";
                finished.SetResult();
                if (!_shutDown) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        public async Task<List<Guid>> RunForServerAsync(bool startingUp, ICollection<Guid> alreadyRun, CancellationToken ct)
        {
            var ran = new List<Guid>();
            var jobs = Settings.Jobs.Where(j => j.Enabled && !j.StopServer &&
                (startingUp ? j.RunBeforeStart : j.RunAfterShutdown) &&
                (alreadyRun == null || !alreadyRun.Contains(j.Id))).ToList();

            foreach (var job in jobs)
            {
                if (_shutDown || ct.IsCancellationRequested) break;

                while (_done.TryGetValue(job.Id, out var earlier))
                    await earlier;

                if (_shutDown || ct.IsCancellationRequested) break;

                using (ct.Register(() => Cancel(job)))
                    await RunAsync(job, startingUp ? "before server start-up" : "after server shutdown");

                ran.Add(job.Id);
            }

            return ran;
        }

        public void CancelAll()
        {
            foreach (var source in _active.Values.ToArray())
                source.Cancel();
        }

        public void Cancel(BackupJob job)
        {
            if (_active.TryGetValue(job.Id, out var source))
                source.Cancel();
        }

        public void Shutdown()
        {
            if (_shutDown) return;
            _shutDown = true;

            if (_active.Count == 0) return;

            Log("", "ACEhole is closing, so the running backup was cancelled", true);
            _runner.Abandon(_active.Values.ToArray());
        }

        private bool PlanRetry(BackupJob job, int attempt)
        {
            if (!Settings.RetryFailed) return false;

            int maximum = Math.Max(1, Settings.RetryCount);
            if (attempt >= maximum)
            {
                Log(job.Name, $"Giving up after {maximum} retries. The next scheduled run will try again.", true);
                return false;
            }

            int delay = Math.Max(1, Settings.RetryDelayMinutes);
            _retries[job.Id] = (attempt + 1, DateTime.Now.AddMinutes(delay));
            Log(job.Name, $"Will retry in {delay} min (retry {attempt + 1} of {maximum})");
            return true;
        }

        private void Save()
        {
            try
            {
                _store.Save();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log("", $"Backup settings could not be saved: {ex.Message}", true);
            }
        }

        private void Log(string job, string text, bool isError = false)
            => Logged?.Invoke(new BackupLogEntry { Time = DateTime.Now, Job = job, Text = text, IsError = isError });
    }
}
