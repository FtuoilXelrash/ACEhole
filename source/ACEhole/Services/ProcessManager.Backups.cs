using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ACEhole
{
    public interface IServerBackups
    {
        Task<List<Guid>> AfterShutdownAsync();
        Task             BeforeStartAsync(ICollection<Guid> alreadyRun, CancellationToken ct);
    }

    public partial class ProcessManager
    {
        private bool          _preparing;
        private volatile bool _closing;

        public IServerBackups Backups { get; set; }

        public bool WaitingForBackups { get; private set; }

        public event EventHandler WaitingChanged;

        public void PrepareToClose() => _closing = true;

        private async Task BackUpBeforeStartAsync(ICollection<Guid> alreadyRun, CancellationToken ct)
        {
            if (Backups == null) return;

            _preparing = true;
            try
            {
                var work = Backups.BeforeStartAsync(alreadyRun ?? new List<Guid>(), ct);

                if (!work.IsCompleted)
                {
                    SetState(ServerState.Starting);
                    OnOutput("[ACEhole] Backing up before the server starts. Cancel it on the Backups tab to start sooner, or press Stop to call off the start.");
                }

                await work;
            }
            catch (Exception ex)
            {
                ReportBackupProblem(ex);
            }
            finally
            {
                _preparing = false;
            }
        }

        private async Task<List<Guid>> BackUpAfterShutdownAsync()
        {
            if (Backups == null || _closing) return new List<Guid>();

            try
            {
                var work = Backups.AfterShutdownAsync();

                if (!work.IsCompleted)
                {
                    SetWaiting(true);
                    OnOutput("[ACEhole] Backing up after shutdown. Cancel it on the Backups tab to skip it.");
                }

                return await work;
            }
            catch (Exception ex)
            {
                ReportBackupProblem(ex);
                return new List<Guid>();
            }
            finally
            {
                SetWaiting(false);
            }
        }

        private void ReportBackupProblem(Exception ex)
        {
            OnOutput($"[ACEhole] The backup could not run: {ex.Message}");
            Logger.Error("A server backup could not run", ex);
        }

        private void SetWaiting(bool waiting)
        {
            if (WaitingForBackups == waiting) return;

            WaitingForBackups = waiting;
            WaitingChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
