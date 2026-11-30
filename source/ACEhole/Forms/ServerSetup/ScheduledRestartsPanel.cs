using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class ScheduledRestartsPanel : UserControl
    {
        private readonly RestartStore         _store;
        private readonly Func<ProcessManager> _server;
        private readonly DataGridView         _grid;
        private readonly Button               _add;
        private readonly Button               _edit;
        private readonly Button               _delete;
        private readonly Button               _cancel;
        private readonly Label                _note;

        public ScheduledRestartsPanel(RestartStore store, Func<ProcessManager> server)
        {
            _store = store;
            _server = server;
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            _add    = UiKit.Button("Add...",         (s, e) => Add());
            _edit   = UiKit.Button("Edit...",        (s, e) => Edit());
            _delete = UiKit.Button("Delete",         (s, e) => Delete());
            _cancel = UiKit.Button("Cancel Restart", (s, e) => Cancel());
            _note   = UiKit.Note("");

            _grid = UiKit.Grid(("On", 7), ("Days", 28), ("Restart at", 12), ("Warning", 12), ("Next", 18), ("Message", 33));
            foreach (DataGridViewColumn column in _grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.SelectionChanged += (s, e) => UpdateState();
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Edit(); };

            var help = UiKit.Note("The server restarts at the time shown, with the warning counting down before it. Restarts happen only " +
                                  "while ACEhole is open and the server is running. A missed restart is not made up.");
            help.MaximumSize = new Size(1000, 0);

            Controls.Add(_grid);
            Controls.Add(UiKit.Bar(help));
            Controls.Add(UiKit.Bar(_add, _edit, _delete, _cancel, _note));

            RefreshList();
        }

        private RestartSchedule Selected => _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as RestartSchedule : null;

        public void RefreshList()
        {
            if (IsDisposed) return;

            var keep = Selected?.Id;
            bool same = _grid.Rows.Count == _store.Items.Count &&
                        _grid.Rows.Cast<DataGridViewRow>().Select(r => r.Tag).SequenceEqual(_store.Items.Cast<object>());

            if (!same)
            {
                _grid.Rows.Clear();
                foreach (var item in _store.Items)
                    _grid.Rows[_grid.Rows.Add()].Tag = item;

                var row = _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => ((RestartSchedule)r.Tag).Id == keep)
                          ?? _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault();
                _grid.ClearSelection();
                if (row != null)
                {
                    _grid.CurrentCell = row.Cells[0];
                    row.Selected = true;
                }
            }

            foreach (DataGridViewRow row in _grid.Rows)
            {
                var item = (RestartSchedule)row.Tag;
                var next = RestartScheduler.Next(item, DateTime.Now);
                var values = new object[]
                {
                    item.Enabled ? "Yes" : "No",
                    DaysText(item.Days),
                    item.TimeOfDay,
                    item.WarnMinutes == 0 ? "None" : $"{item.WarnMinutes} min",
                    next == null ? "--" : next.Value.ToString("ddd MM-dd HH:mm"),
                    item.Message
                };

                for (int i = 0; i < values.Length; i++)
                    if (!Equals(row.Cells[i].Value, values[i]))
                        row.Cells[i].Value = values[i];
            }

            UpdateState();
        }

        public static string DaysText(ICollection<DayOfWeek> days)
        {
            if (days.Count == 7) return "Every day";

            var order = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
            return string.Join(", ", order.Where(days.Contains).Select(d => d.ToString().Substring(0, 3)));
        }

        private void UpdateState()
        {
            var server = _server();
            bool usable = _store.Error == null;

            _add.Enabled = usable;
            _edit.Enabled = _delete.Enabled = usable && Selected != null;
            _cancel.Enabled = server != null && server.RestartPending && (server.CountdownDue ?? DateTime.MinValue) > DateTime.Now.AddSeconds(1);

            if (_store.Error != null) _note.Text = _store.Error;
            else if (server != null && server.RestartPending && server.CountdownDue != null)
            {
                var left = (int)Math.Ceiling((server.CountdownDue.Value - DateTime.Now).TotalSeconds);
                _note.Text = left > 0 ? $"Restart in {ProcessManager.Describe(left)}" : "Shutting down...";
            }
            else _note.Text = _store.Items.Count == 0 ? "No scheduled restarts. Use Add." : "";
        }

        private void Add()
        {
            var schedule = new RestartSchedule { Days = RestartSchedule.EveryDay() };
            if (!Show(schedule)) return;

            _store.Items.Add(schedule);
            Save();
        }

        private void Edit()
        {
            var schedule = Selected;
            if (schedule == null || _store.Error != null || !Show(schedule)) return;

            Save();
        }

        private bool Show(RestartSchedule schedule)
        {
            using var dialog = new RestartScheduleDialog(schedule);
            var parent = FindForm();
            if (parent != null)
            {
                ThemeManager.ApplyTheme(dialog, parent.BackColor.GetBrightness() < 0.5f);
                dialog.TopMost = parent.TopMost;
            }
            return dialog.ShowDialog(this) == DialogResult.OK;
        }

        private void Delete()
        {
            var schedule = Selected;
            if (schedule == null) return;

            if (MessageBox.Show(this, $"Delete the restart at {schedule.TimeOfDay} ({DaysText(schedule.Days)})?", "Delete Scheduled Restart",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            _store.Items.Remove(schedule);
            Save();
        }

        private void Cancel()
        {
            var problem = _server()?.CancelCountdownRestart();
            if (problem != null)
                MessageBox.Show(this, problem, "Cancel Restart", MessageBoxButtons.OK, MessageBoxIcon.Information);

            RefreshList();
        }

        private void Save()
        {
            try
            {
                _store.Save();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"The schedules could not be saved: {ex.Message}", "Scheduled Restarts",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            RefreshList();
        }
    }
}
