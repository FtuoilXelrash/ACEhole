using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class BackupsPanel : UserControl
    {
        private const int MaxActivityLines = 500;

        private readonly BackupStore     _store;
        private readonly BackupScheduler _scheduler;
        private readonly string          _logPath;
        private readonly DataGridView    _grid;
        private readonly TextBox         _activity;
        private readonly Label           _note;
        private readonly Button          _add;
        private readonly Button          _edit;
        private readonly Button          _delete;
        private readonly Button          _run;
        private readonly Button          _cancel;
        private readonly Button          _open;
        private readonly Button          _jobLog;
        private readonly Button          _pause;
        private readonly Button          _settings;
        private readonly Func<bool>      _serverRunning;
        private readonly Func<string>    _aceExePath;

        public BackupsPanel(BackupStore store, BackupScheduler scheduler, string logPath, Func<bool> serverRunning,
                            Func<string> aceExePath)
        {
            _aceExePath = aceExePath;
            _store = store;
            _scheduler = scheduler;
            _logPath = logPath;
            _serverRunning = serverRunning;
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            _add      = UiKit.Button("Add Job...",          (s, e) => AddJob());
            _edit     = UiKit.Button("Edit...",             (s, e) => EditJob());
            _delete   = UiKit.Button("Delete",              (s, e) => DeleteJob());
            _run      = UiKit.Button("Run Now",             (s, e) => RunJob());
            _cancel   = UiKit.Button("Cancel",              (s, e) => CancelJob());
            _open     = UiKit.Button("Open Folder",         (s, e) => OpenFolder());
            _jobLog   = UiKit.Button("Job Log",             (s, e) => OpenJobLog());
            _pause    = UiKit.Button("Pause Schedules",     (s, e) => _scheduler.SetPaused(!_store.Settings.SchedulerPaused));
            _settings = UiKit.Button("Backup Settings...",  (s, e) => ShowSettings());
            _note     = UiKit.Note("");

            _grid = UiKit.Grid(("Job", 18), ("Backs up", 30), ("Schedule", 18), ("Next run", 15), ("Last run", 15), ("Result", 30));
            foreach (DataGridViewColumn column in _grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.SelectionChanged += (s, e) => UpdateButtons();
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditJob(); };

            _activity = new TextBox
            {
                Dock        = DockStyle.Fill,
                Multiline   = true,
                ReadOnly    = true,
                ScrollBars  = ScrollBars.Vertical,
                WordWrap    = true,
                Font        = new Font("Consolas", 9f),
                BorderStyle = BorderStyle.None
            };

            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Size = new Size(1000, 500), SplitterWidth = 6 };
            split.Panel1.Controls.Add(_grid);
            split.Panel2.Controls.Add(_activity);
            split.SplitterDistance = 280;

            var help = UiKit.Note("Scheduled backups run only while ACEhole is open. Backups that include the server folder or " +
                                  "databases hold passwords or player data, so keep the backup folder private.");
            help.MaximumSize = new Size(1000, 0);

            Controls.Add(split);
            Controls.Add(UiKit.Bar(help));
            Controls.Add(UiKit.Bar(_add, _edit, _delete, _run, _cancel, _open, _jobLog, _pause, _settings, _note));

            ReadActivity();

            _scheduler.Changed += (s, e) => RefreshJobs();
            _scheduler.Logged += AddActivity;
            RefreshJobs();
        }

        private BackupJob Selected => _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as BackupJob : null;

        public void RefreshJobs()
        {
            if (IsDisposed) return;

            var jobs = _store.Settings.Jobs;
            var keep = Selected?.Id;

            bool same = _grid.Rows.Count == jobs.Count &&
                        _grid.Rows.Cast<DataGridViewRow>().Select(r => r.Tag).SequenceEqual(jobs.Cast<object>());

            if (!same)
            {
                _grid.Rows.Clear();
                foreach (var job in jobs)
                {
                    int index = _grid.Rows.Add();
                    _grid.Rows[index].Tag = job;
                }

                var row = _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => ((BackupJob)r.Tag).Id == keep)
                          ?? _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault();
                _grid.ClearSelection();
                if (row != null)
                {
                    _grid.CurrentCell = row.Cells[0];
                    row.Selected = true;
                }
            }

            foreach (DataGridViewRow row in _grid.Rows)
                Show(row, (BackupJob)row.Tag);

            UpdateButtons();

            var state = _store.Error ?? _scheduler.Progress;
            if (string.IsNullOrEmpty(state) && _store.Settings.SchedulerPaused) state = "Schedules are paused.";
            if (string.IsNullOrEmpty(state) && jobs.Count == 0) state = "No backup jobs yet. Use Add Job.";
            _note.Text = state;
        }

        private void Show(DataGridViewRow row, BackupJob job)
        {
            var retry = _scheduler.RetryDue(job);
            string next;

            if (_scheduler.IsRunning(job)) next = "Running";
            else if (_scheduler.IsActive(job)) next = "Waiting";
            else if (!job.Enabled) next = "Disabled";
            else if (_store.Settings.SchedulerPaused) next = "Paused";
            else if (retry != null) next = $"Retry {Time(retry)}";
            else if (job.Schedule == BackupScheduleType.Manual && (job.RunBeforeStart || job.RunAfterShutdown)) next = "With the server";
            else next = Time(BackupSchedule.NextRun(job));

            var outcome = job.LastResult;
            if (!string.IsNullOrEmpty(job.LastMessage) && job.LastResult != "Cancelled")
                outcome = $"{job.LastResult}: {job.LastMessage}";

            var values = new object[]
            {
                job.Name,
                BackupSchedule.Contents(job) + (job.StopServer ? " (stops server)" : ""),
                BackupSchedule.When(job),
                next,
                Time(job.LastRun),
                outcome
            };

            for (int i = 0; i < values.Length; i++)
            {
                var cell = row.Cells[i];
                if (Equals(cell.Value, values[i])) continue;
                cell.Value = values[i];
                cell.ToolTipText = values[i]?.ToString();
            }

            var result = row.Cells[5];
            var color = job.LastResult == "Success" ? StatusPanel.Good : job.LastResult == "Failed" ? StatusPanel.Warn : Color.Empty;
            result.Style.ForeColor = color;
            result.Style.SelectionForeColor = color;
        }

        private static string Time(DateTime? time) => time.HasValue ? time.Value.ToString("MM-dd HH:mm") : "--";

        private void UpdateButtons()
        {
            var job = Selected;
            bool active = job != null && _scheduler.IsActive(job);
            bool usable = _store.Error == null;

            _add.Enabled      = usable;
            _edit.Enabled     = usable && job != null && !active;
            _delete.Enabled   = usable && job != null && !active;
            _run.Enabled      = usable && job != null && !active;
            _cancel.Enabled   = active;
            _open.Enabled     = job != null;
            _jobLog.Enabled   = job != null;
            _pause.Enabled    = usable;
            _settings.Enabled = usable;
            _pause.Text       = _store.Settings.SchedulerPaused ? "Resume Schedules" : "Pause Schedules";
        }

        private void AddJob()
        {
            var job = new BackupJob { Excludes = new List<string> { "Logs" } };
            var names = _store.Settings.Jobs.Select(j => j.Name).ToList();
            for (int i = 2; names.Contains(job.Name, StringComparer.OrdinalIgnoreCase); i++) job.Name = $"Nightly Backup {i}";

            var last = _store.Settings.Jobs.LastOrDefault();
            if (last != null) job.Destination = last.Destination;

            job.Databases = ConfiguredDatabases();

            using var dialog = new BackupJobDialog(job, _store.Settings.Jobs, ChooseDatabases);
            if (Display(dialog) != DialogResult.OK) return;

            job.CreatedAt = DateTime.Now;
            job.Anchor = DateTime.Now;
            _store.Settings.Jobs.Add(job);
            SaveAndRefresh();

            if (job.Databases.Count > 0 && string.IsNullOrEmpty(_store.Settings.DumpToolPath))
            {
                MessageBox.Show(this, "This job backs up databases. Choose the database dump tool next.",
                    "Backup Settings", MessageBoxButtons.OK, MessageBoxIcon.Information);
                ShowSettings();
            }
        }

        private void EditJob()
        {
            var job = Selected;
            if (job == null || _scheduler.IsActive(job) || _store.Error != null) return;

            var copy = job.Clone();
            using var dialog = new BackupJobDialog(copy, _store.Settings.Jobs, ChooseDatabases);
            if (Display(dialog) != DialogResult.OK || _scheduler.IsActive(job)) return;

            int index = _store.Settings.Jobs.IndexOf(job);
            if (index < 0) return;

            copy.Anchor = DateTime.Now;
            _store.Settings.Jobs[index] = copy;
            _scheduler.Forget(copy);
            SaveAndRefresh();
        }

        private List<BackupDatabase> ConfiguredDatabases()
        {
            try
            {
                return AceServerInfo.Read(_aceExePath()).Configured()
                    .GroupBy(c => c.Target.Database, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new BackupDatabase { Name = g.Key, Login = g.First().Section })
                    .ToList();
            }
            catch (Exception ex) when (ex is BackupException || ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                return new List<BackupDatabase>();
            }
        }

        private List<BackupDatabase> ChooseDatabases(Form owner, List<BackupDatabase> selected)
        {
            if (DatabaseDump.ClientFor(_store.Settings.DumpToolPath) == null)
            {
                MessageBox.Show(owner,
                    "Listing the databases needs your database server's tools.\r\n\r\nChoose the dump tool in the next window. " +
                    "The mysql.exe or mariadb.exe beside it is used to read the list.",
                    "Choose Databases", MessageBoxButtons.OK, MessageBoxIcon.Information);
                ShowSettings(owner);

                if (string.IsNullOrEmpty(_store.Settings.DumpToolPath)) return null;
            }

            using var picker = new BackupDatabaseDialog(selected,
                ct => DatabaseCatalog.Read(_aceExePath(), _store.Settings.DumpToolPath, ct));
            return Display(picker, owner) == DialogResult.OK ? picker.Selected : null;
        }

        private void DeleteJob()
        {
            var job = Selected;
            if (job == null || _scheduler.IsActive(job)) return;

            if (MessageBox.Show(this, $"Delete the job '{job.Name}'?\r\n\r\nBackup files already made are kept.", "Delete Job",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes ||
                _scheduler.IsActive(job))
                return;

            _store.Settings.Jobs.Remove(job);
            _scheduler.Forget(job);
            SaveAndRefresh();
        }

        private void RunJob()
        {
            var job = Selected;
            if (job == null) return;

            if (job.StopServer && _serverRunning())
            {
                var wait = job.WarnMinutes > 0 ? $" after warning players for {job.WarnMinutes} minute(s)" : " at once";
                if (MessageBox.Show(this, $"This job stops the server{wait}, then starts it again.\r\n\r\nRun it now?", "Run Backup",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }

            _ = _scheduler.RunAsync(job, "run now");
        }

        private void CancelJob()
        {
            var job = Selected;
            if (job != null) _scheduler.Cancel(job);
        }

        private void OpenFolder()
        {
            var job = Selected;
            if (job == null) return;

            var folder = BackupEngine.JobFolder(job);
            if (!Directory.Exists(folder)) folder = job.Destination;
            Open(folder, Directory.Exists(folder), "The backup folder does not exist yet.");
        }

        private void OpenJobLog()
        {
            var job = Selected;
            if (job == null) return;

            var log = BackupEngine.JobLog(job);
            Open(log, File.Exists(log), "This job has no log yet.");
        }

        private void Open(string path, bool exists, string missing)
        {
            if (!exists)
            {
                MessageBox.Show(this, missing, "Backups", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is IOException)
            {
                MessageBox.Show(this, ex.Message, "Backups", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ShowSettings(IWin32Window owner = null)
        {
            using var dialog = new BackupSettingsDialog(_store.Settings);
            if (Display(dialog, owner) == DialogResult.OK) SaveAndRefresh();
        }

        private DialogResult Display(Form dialog, IWin32Window owner = null)
        {
            var parent = FindForm();
            if (parent != null)
            {
                ThemeManager.ApplyTheme(dialog, parent.BackColor.GetBrightness() < 0.5f);
                dialog.TopMost = parent.TopMost;
            }
            return dialog.ShowDialog(owner ?? this);
        }

        private void SaveAndRefresh()
        {
            try
            {
                _store.Save();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"The backup settings could not be saved: {ex.Message}", "Backups",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            RefreshJobs();
        }

        private void ReadActivity()
        {
            try
            {
                if (File.Exists(_logPath))
                    _activity.Lines = File.ReadLines(_logPath).TakeLast(MaxActivityLines).ToArray();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _activity.Text = $"The backup log could not be read: {ex.Message}";
            }

            ScrollToEnd();
        }

        private void AddActivity(BackupLogEntry entry)
        {
            if (IsDisposed) return;

            if (_activity.Lines.Length > MaxActivityLines + 100)
                _activity.Lines = _activity.Lines.TakeLast(MaxActivityLines).ToArray();

            var separator = _activity.TextLength == 0 || _activity.Text.EndsWith("\n") ? "" : Environment.NewLine;
            _activity.AppendText(separator + entry);
            ScrollToEnd();
        }

        private void ScrollToEnd()
        {
            _activity.SelectionStart = _activity.TextLength;
            _activity.SelectionLength = 0;
            _activity.ScrollToCaret();
        }
    }
}
