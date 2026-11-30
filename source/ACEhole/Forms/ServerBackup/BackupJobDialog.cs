using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class BackupJobDialog : Form
    {
        private static readonly DayOfWeek[] WeekOrder =
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
            DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
        };

        private readonly BackupJob              _job;
        private readonly List<BackupJob>        _others;
        private readonly TextBox                _name;
        private readonly CheckBox               _enabled;
        private readonly TextBox                _destination;
        private readonly TextBox                _databaseList;
        private List<BackupDatabase>            _databases;
        private readonly CheckBox               _server;
        private readonly CheckBox               _mods;
        private readonly CheckBox               _dats;
        private readonly TextBox                _extra;
        private readonly TextBox                _excludes;
        private readonly ComboBox               _schedule;
        private readonly NumericUpDown          _interval;
        private readonly NumericUpDown          _minute;
        private readonly TextBox                _time;
        private readonly List<CheckBox>         _days = new List<CheckBox>();
        private readonly CheckBox               _missed;
        private readonly NumericUpDown          _keepDays;
        private readonly NumericUpDown          _keepCount;
        private readonly CheckBox               _stop;
        private readonly NumericUpDown          _warn;
        private readonly CheckBox               _beforeStart;
        private readonly CheckBox               _afterShutdown;
        private readonly CheckBox               _alertSuccess;
        private readonly CheckBox               _alertFailure;

        public BackupJobDialog(BackupJob job, List<BackupJob> others,
                               Func<Form, List<BackupDatabase>, List<BackupDatabase>> chooseDatabases)
        {
            _job = job;
            _others = others;
            _databases = job.Databases.ToList();

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode       = AutoScaleMode.Dpi;
            Text                = "Backup Job";
            ClientSize          = new Size(580, 566);
            FormBorderStyle     = FormBorderStyle.FixedDialog;
            MaximizeBox         = false;
            MinimizeBox         = false;
            ShowInTaskbar       = false;
            StartPosition       = FormStartPosition.CenterParent;
            Font                = new Font("Segoe UI", 9f);

            Label(this, "Job name", 16, 17);
            _name = Box(this, 120, 14, 330, job.Name);
            _name.MaxLength = 60;
            _enabled = Check(this, "Enabled", 470, 15, job.Enabled);

            Label(this, "Backup folder", 16, 49);
            _destination = Box(this, 120, 46, 360, job.Destination);
            Controls.Add(Button("Browse...", 488, 45, 76, (s, e) => Browse(_destination)));

            var tabs = new TabControl { Location = new Point(12, 82), Size = new Size(556, 428) };
            var what = new TabPage("What to back up");
            var when = new TabPage("Schedule and retention");
            var server = new TabPage("Server and alerts");
            tabs.TabPages.AddRange(new[] { what, when, server });
            Controls.Add(tabs);

            Label(what, "Databases", 14, 14);
            _databaseList = Lines(what, 120, 12, 300, 76, new List<string>());
            _databaseList.ReadOnly = true;
            _databaseList.ScrollBars = ScrollBars.Vertical;
            what.Controls.Add(Button("Choose...", 428, 11, 110, (s, e) =>
            {
                var chosen = chooseDatabases(this, _databases);
                if (chosen == null) return;
                _databases = chosen;
                ShowDatabases();
            }));
            ShowDatabases();

            Label(what, "Server files", 14, 100);
            _server = Check(what, "Server folder, including Config.js (not Mods or DAT files)", 120, 98, job.ServerFolder);
            _mods   = Check(what, "Mods folder", 120, 122, job.ModsFolder);
            _dats   = Check(what, "DAT files (large, and they rarely change)", 120, 146, job.DatFiles);

            Label(what, "Extra folders", 14, 178);
            _extra = Lines(what, 120, 176, 418, 72, job.ExtraFolders);
            what.Controls.Add(Button("Add Folder...", 120, 252, 110, (s, e) => AddExtra()));
            Label(what, "One full path per line", 240, 257);

            Label(what, "Leave out", 14, 290);
            _excludes = Lines(what, 120, 288, 418, 72, job.Excludes);
            Label(what, "One name or pattern per line, such as Logs or *.bak", 120, 366);

            Label(when, "Run", 14, 17);
            _schedule = new ComboBox { Location = new Point(120, 14), Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
            _schedule.Items.AddRange(new object[] { "Only when I choose", "Every few minutes", "Hourly", "Daily", "Weekly" });
            when.Controls.Add(_schedule);

            Label(when, "Every (minutes)", 14, 50);
            _interval = Number(when, 120, 48, 5, 10080, job.IntervalMinutes);
            Label(when, "Minute past hour", 14, 82);
            _minute = Number(when, 120, 80, 0, 59, job.MinutePastHour);
            Label(when, "Time (24 hour)", 14, 114);
            _time = Box(when, 120, 112, 70, job.TimeOfDay);

            Label(when, "Days", 14, 148);
            for (int i = 0; i < WeekOrder.Length; i++)
            {
                var box = Check(when, WeekOrder[i].ToString().Substring(0, 3), 120 + i * 60, 146, job.Days.Contains(WeekOrder[i]));
                box.Tag = WeekOrder[i];
                _days.Add(box);
            }

            _missed = Check(when, "If a run was missed because ACEhole was closed, run it at the next start", 120, 182, job.RunMissed);

            Label(when, "Keep (days)", 14, 232);
            _keepDays = Number(when, 120, 230, 0, 3650, job.KeepDays);
            Label(when, "Keep (newest)", 14, 264);
            _keepCount = Number(when, 120, 262, 0, 1000, job.KeepCount);
            Label(when, "0 means no limit. Old backups are removed only after a new one succeeds.", 120, 296);

            _stop = Check(server, "Stop the server for this backup, then start it again", 14, 14, job.StopServer);
            Label(server, "Warn players first (minutes)", 34, 46);
            _warn = Number(server, 220, 44, 0, 60, job.WarnMinutes);
            Label(server, "Without this, the backup runs while the server is up. The databases hold what the\r\n" +
                          "server has saved so far.", 34, 78);

            _beforeStart   = Check(server, "Run this job before server start-up", 14, 134, job.RunBeforeStart);
            _afterShutdown = Check(server, "Run this job after server shutdown", 14, 160, job.RunAfterShutdown);
            Label(server, "For starts and stops made in ACEhole, not crash restarts.\r\n" +
                          "The server waits for the backup, and still starts if it fails.\r\n" +
                          "A restart runs a job once. These cannot be used with stopping the server.", 34, 188);

            _alertSuccess = Check(server, "Tray alert when this backup succeeds", 14, 258, job.AlertOnSuccess);
            _alertFailure = Check(server, "Tray alert when this backup fails", 14, 286, job.AlertOnFailure);

            _schedule.SelectedIndexChanged += (s, e) => UpdateEnabled();
            _stop.CheckedChanged += (s, e) => UpdateEnabled();
            _beforeStart.CheckedChanged += (s, e) => UpdateEnabled();
            _afterShutdown.CheckedChanged += (s, e) => UpdateEnabled();
            _schedule.SelectedIndex = (int)job.Schedule;
            UpdateEnabled();

            var ok = Button("OK", 392, 522, 82, (s, e) => Accept());
            var cancel = Button("Cancel", 482, 522, 82, null);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = null;
            CancelButton = cancel;

            ResumeLayout(false);
            PerformLayout();
        }

        private void ShowDatabases()
            => _databaseList.Lines = _databases.Count == 0
                ? new[] { "None selected" }
                : _databases.Select(d => d.Name).ToArray();

        private void UpdateEnabled()
        {
            var type = (BackupScheduleType)Math.Max(0, _schedule.SelectedIndex);

            _interval.Enabled = type == BackupScheduleType.Minutes;
            _minute.Enabled   = type == BackupScheduleType.Hourly;
            _time.Enabled     = type == BackupScheduleType.Daily || type == BackupScheduleType.Weekly;
            _missed.Enabled   = type != BackupScheduleType.Manual;
            _warn.Enabled     = _stop.Checked;

            bool withServer = _beforeStart.Checked || _afterShutdown.Checked;
            _stop.Enabled = !withServer || _stop.Checked;
            _beforeStart.Enabled = !_stop.Checked || _beforeStart.Checked;
            _afterShutdown.Enabled = !_stop.Checked || _afterShutdown.Checked;
            foreach (var day in _days) day.Enabled = type == BackupScheduleType.Weekly;
        }

        private void Accept()
        {
            var edited = _job.Clone();
            Read(edited);

            var problem = BackupSchedule.Validate(edited, _others);
            if (problem != null)
            {
                MessageBox.Show(this, problem, "Backup Job", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Read(_job);
            DialogResult = DialogResult.OK;
        }

        private void Read(BackupJob job)
        {
            job.Name            = _name.Text.Trim();
            job.Enabled         = _enabled.Checked;
            job.Destination     = _destination.Text.Trim();
            job.Databases       = _databases.ToList();
            job.ServerFolder    = _server.Checked;
            job.ModsFolder      = _mods.Checked;
            job.DatFiles        = _dats.Checked;
            job.ExtraFolders    = Split(_extra);
            job.Excludes        = Split(_excludes);
            job.Schedule        = (BackupScheduleType)Math.Max(0, _schedule.SelectedIndex);
            job.IntervalMinutes = (int)_interval.Value;
            job.MinutePastHour  = (int)_minute.Value;
            job.TimeOfDay       = _time.Text.Trim();
            job.Days            = _days.Where(d => d.Checked).Select(d => (DayOfWeek)d.Tag).ToList();
            job.RunMissed       = _missed.Checked;
            job.KeepDays        = (int)_keepDays.Value;
            job.KeepCount       = (int)_keepCount.Value;
            job.StopServer      = _stop.Checked;
            job.WarnMinutes     = (int)_warn.Value;
            job.RunBeforeStart  = _beforeStart.Checked;
            job.RunAfterShutdown = _afterShutdown.Checked;
            job.AlertOnSuccess  = _alertSuccess.Checked;
            job.AlertOnFailure  = _alertFailure.Checked;
        }

        private static List<string> Split(TextBox box)
            => box.Lines.Select(l => l.Trim().Trim('"')).Where(l => l.Length > 0).ToList();

        private void Browse(TextBox box)
        {
            using var picker = new FolderBrowserDialog { SelectedPath = box.Text };
            if (picker.ShowDialog(this) == DialogResult.OK) box.Text = picker.SelectedPath;
        }

        private void AddExtra()
        {
            using var picker = new FolderBrowserDialog();
            if (picker.ShowDialog(this) != DialogResult.OK) return;

            var lines = Split(_extra);
            lines.Add(picker.SelectedPath);
            _extra.Lines = lines.ToArray();
        }

        private static void Label(Control parent, string text, int x, int y)
            => parent.Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true });

        private static TextBox Box(Control parent, int x, int y, int width, string text)
        {
            var box = new TextBox { Location = new Point(x, y), Width = width, Text = text };
            parent.Controls.Add(box);
            return box;
        }

        private static TextBox Lines(Control parent, int x, int y, int width, int height, List<string> lines)
        {
            var box = new TextBox
            {
                Location      = new Point(x, y),
                Size          = new Size(width, height),
                Multiline     = true,
                AcceptsReturn = true,
                WordWrap      = false,
                ScrollBars    = ScrollBars.Both,
                Lines         = lines.ToArray()
            };
            parent.Controls.Add(box);
            return box;
        }

        private static CheckBox Check(Control parent, string text, int x, int y, bool value)
        {
            var box = new CheckBox { Text = text, Location = new Point(x, y), AutoSize = true, Checked = value };
            parent.Controls.Add(box);
            return box;
        }

        private static NumericUpDown Number(Control parent, int x, int y, int minimum, int maximum, int value)
        {
            var box = new NumericUpDown
            {
                Location = new Point(x, y),
                Width    = 70,
                Minimum  = minimum,
                Maximum  = maximum,
                Value    = Math.Clamp(value, minimum, maximum)
            };
            parent.Controls.Add(box);
            return box;
        }

        private static Button Button(string text, int x, int y, int width, EventHandler click)
        {
            var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 27) };
            if (click != null) button.Click += click;
            return button;
        }
    }
}
