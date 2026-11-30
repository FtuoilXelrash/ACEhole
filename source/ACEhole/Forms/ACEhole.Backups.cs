using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class Main_Win : IBackupServer, IServerBackups
    {
        private BackupScheduler               _backups;
        private BackupsPanel                  _backupsPanel;
        private System.Windows.Forms.Timer    _backupTimer;
        private bool                          _backupHoldsServer;
        private readonly string               _backupLogPath = Path.Combine(AppPaths.LogsDirectory, "Backups", "Backups.log");

        string      IBackupServer.AceExePath  => _config.Server.AceExePath;
        ServerState IBackupServer.State       => _processManager.State;
        bool        IBackupServer.AutoRestart => _config.Server.AutoRestartOnCrash;

        Task IBackupServer.StopAsync()  => _processManager.StopAsync(false);
        Task IBackupServer.StartAsync() => _processManager.StartAsync(false, null);

        Task<List<Guid>> IServerBackups.AfterShutdownAsync()
            => _backups.RunForServerAsync(false, null, CancellationToken.None);

        Task IServerBackups.BeforeStartAsync(ICollection<Guid> alreadyRun, CancellationToken ct)
            => _backups.RunForServerAsync(true, alreadyRun, ct);

        private bool ServerHeld => _backupHoldsServer || (_processManager != null && _processManager.WaitingForBackups);

        void IBackupServer.Hold(bool held)
        {
            _backupHoldsServer = held;
            UpdateToolbarButtons(_processManager.State);
        }

        bool IBackupServer.OtherServerRunning()
        {
            var path = _config.Server.AceExePath;
            if (string.IsNullOrWhiteSpace(path)) return false;

            bool found = false;

            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            {
                using (process)
                {
                    if (process.Id == _processManager.Pid) continue;

                    try
                    {
                        found |= string.Equals(process.MainModule?.FileName, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
                    {
                        found = true;
                    }
                }
            }

            return found;
        }

        async Task IBackupServer.AnnounceAsync(string message)
        {
            if (!_processManager.IsRunning) return;

            if (_modClient.IsConnected && message.Length <= ModClient.MaxBroadcastLength)
            {
                var reply = await _modClient.RequestAsync("broadcast", text: message);
                if (reply.Ok)
                {
                    AppendConsole($"> [Global] {message}", Color.FromArgb(100, 220, 160));
                    return;
                }
            }

            _processManager.SendCommand($"gamecast {message}");
            AppendConsole($"> gamecast {message}", Color.FromArgb(100, 220, 160));
        }

        private void SetupBackupsTab()
        {
            var font = new Font("Segoe UI", 9f);
            var tab = new TabPage { Text = "Backups", Name = "tab_Backups", Font = font };

            DatabaseDump.RemoveLeftovers();

            var store = new BackupStore(Path.Combine(AppPaths.DataDirectory, "backups.json"));
            if (store.Error != null) Logger.Warning(store.Error);

            _backups = new BackupScheduler(store, new BackupRunner(this));
            _backups.Logged += RecordBackupActivity;
            _backups.Finished += ReportBackup;
            _backups.Start(DateTime.Now);

            _backupsPanel = new BackupsPanel(store, _backups, _backupLogPath,
                () => _processManager != null && _processManager.IsRunning, () => _config.Server.AceExePath);
            tab.Controls.Add(_backupsPanel);
            Main_Tabs.TabPages.Add(tab);

            _backupTimer = new System.Windows.Forms.Timer { Interval = 10000 };
            _backupTimer.Tick += (s, e) =>
            {
                _backups.Tick(DateTime.Now);
                _backupsPanel.RefreshJobs();
            };
            Shown += (s, e) => _backupTimer.Start();

            var _ = tab.Handle;
        }

        private void RecordBackupActivity(BackupLogEntry entry)
        {
            if (entry.IsError) Logger.Warning($"Backups: {entry.Job} {entry.Text}");
            else Logger.Info($"Backups: {entry.Job} {entry.Text}");

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_backupLogPath));

                var file = new FileInfo(_backupLogPath);
                if (file.Exists && file.Length > 1024 * 1024)
                {
                    var lines = File.ReadAllLines(_backupLogPath);
                    File.WriteAllLines(_backupLogPath, lines.Skip(lines.Length / 2));
                }

                File.AppendAllText(_backupLogPath, entry + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Logger.Warning($"The backup log could not be written: {ex.Message}");
            }
        }

        private void ReportBackup(BackupJob job, BackupResult result, bool retrying)
        {
            var text = result.Success
                ? $"Backup '{job.Name}' completed: {result.Message}"
                : $"Backup '{job.Name}' {(result.Cancelled ? "was cancelled" : $"failed: {result.Message}")}";

            AppendConsole($"[ACEhole] {text}",
                result.Success ? Color.FromArgb(171, 71, 188) : Color.FromArgb(239, 83, 80));

            if (result.Cancelled || retrying) return;
            if (result.Success ? !job.AlertOnSuccess : !job.AlertOnFailure) return;

            notifyIcon1.ShowBalloonTip(5000, "ACEhole", text, result.Success ? ToolTipIcon.Info : ToolTipIcon.Error);
        }

        private bool ConfirmBackupExit()
        {
            if (_backups == null || !_backups.Active) return true;

            var stopped = _backups.HoldingServer
                ? "\r\n\r\nThe server is stopped for this backup and will stay stopped."
                : "";

            if (MessageBox.Show($"A backup is in progress. Cancel it and close ACEhole?{stopped}", "Backup Running",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return false;

            _processManager.PrepareToClose();
            _backups.Shutdown();
            return true;
        }

        private bool ConfirmBackupCancel()
        {
            if (_backups == null || !_backups.Active) return true;

            if (MessageBox.Show("A backup is in progress. Cancel it and stop the server?", "Backup Running",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return false;

            _backups.CancelAll();
            return true;
        }
    }
}
