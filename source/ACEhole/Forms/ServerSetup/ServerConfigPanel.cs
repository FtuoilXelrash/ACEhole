using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class ServerConfigPanel : UserControl
    {
        private const string Hidden = "●●●●●●";

        private readonly Func<string>               _path;
        private readonly Func<DateTime?>            _serverStarted;
        private readonly string                     _backupFolder;
        private readonly DataGridView               _grid;
        private readonly TextBox                    _search;
        private readonly TextBox                    _description;
        private readonly CheckBox                   _showPasswords;
        private readonly Button                     _save;
        private readonly Button                     _discard;
        private readonly Button                     _undo;
        private readonly Label                      _note;
        private readonly Dictionary<string, string> _edits = new Dictionary<string, string>();
        private ServerConfigFile                    _file;
        private string                              _problem = "";
        private bool                                _filling;

        public bool HasUnsavedChanges => _edits.Count > 0;

        public ServerConfigPanel(Func<string> path, Func<DateTime?> serverStarted, string backupFolder)
        {
            _path = path;
            _serverStarted = serverStarted;
            _backupFolder = backupFolder;
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            var refresh = UiKit.Button("Refresh", (s, e) => Reload(true));
            _save    = UiKit.Button("Save Changes",    (s, e) => Save());
            _discard = UiKit.Button("Discard",         (s, e) => Discard());
            _undo    = UiKit.Button("Undo Last Save",  (s, e) => Undo());
            _search  = new TextBox { Width = 200, Margin = new Padding(3, 5, 3, 3) };
            _showPasswords = new CheckBox { Text = "Show passwords", AutoSize = true, Margin = new Padding(8, 7, 6, 3) };
            _note    = UiKit.Note("");

            _search.TextChanged += (s, e) => Fill();
            _showPasswords.CheckedChanged += (s, e) => Fill();

            _grid = UiKit.Grid(("Section", 28), ("Setting", 32), ("Value", 40));
            _grid.ReadOnly = false;
            _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            _grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            _grid.Columns[0].ReadOnly = true;
            _grid.Columns[1].ReadOnly = true;
            foreach (DataGridViewColumn column in _grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 2) _grid.BeginEdit(true); };
            _grid.CellEndEdit += (s, e) => Edited(e.RowIndex);
            _grid.CurrentCellChanged += (s, e) => ShowDescription();

            _description = new TextBox
            {
                Dock        = DockStyle.Bottom,
                Height      = 96,
                Multiline   = true,
                ReadOnly    = true,
                ScrollBars  = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle
            };

            var help = UiKit.Note("Double-click a value to change it, then Save Changes. Only that value is rewritten, so comments and " +
                                  "layout are kept. Adding or removing settings or list entries needs a text editor. " +
                                  "The server reads Config.js when it starts.");
            help.MaximumSize = new Size(1000, 0);

            Controls.Add(_grid);
            Controls.Add(_description);
            Controls.Add(UiKit.Bar(help));
            Controls.Add(UiKit.Bar(refresh, _save, _discard, _undo, UiKit.Note("Search"), _search, _showPasswords, _note));

            UpdateState();
        }

        public void ReloadIfChanged()
        {
            var path = _path();

            if (_edits.Count == 0 && !_grid.IsCurrentCellInEditMode &&
                (_file == null || !string.Equals(_file.Path, path, StringComparison.OrdinalIgnoreCase) ||
                 !File.Exists(path) || File.GetLastWriteTime(path) != _file.Modified))
                Reload(false);
            else
                UpdateState();
        }

        public void Reload(bool ask)
        {
            _grid.EndEdit();

            if (_edits.Count > 0)
            {
                if (!ask) { UpdateState(); return; }
                if (MessageBox.Show(this, "Discard the unsaved changes and read Config.js again?", "Server Config",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }

            _edits.Clear();

            try
            {
                _file = ServerConfigFile.Load(_path());
                _problem = "";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException)
            {
                _file = null;
                _problem = ex.Message;
            }

            Fill();
        }

        private void Fill()
        {
            _grid.EndEdit();
            var selected = _grid.CurrentRow?.Tag as ConfigSetting;
            var filter = _search.Text.Trim();

            _filling = true;
            _grid.Rows.Clear();

            if (_file != null)
            {
                foreach (var setting in _file.Settings)
                {
                    if (filter.Length > 0 && setting.Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (setting.Secret || setting.Value.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0))
                        continue;

                    bool changed = _edits.TryGetValue(setting.Path, out var value);
                    if (!changed) value = setting.Value;
                    bool masked = setting.Secret && !_showPasswords.Checked;

                    int index = _grid.Rows.Add(setting.Section, setting.Name, masked && value.Length > 0 ? Hidden : value);
                    var row = _grid.Rows[index];
                    row.Tag = setting;
                    row.Cells[2].ReadOnly = masked || !setting.Editable;
                    row.Cells[2].ToolTipText = masked ? "Tick Show passwords to change this." : "";
                    if (changed) Mark(row);
                }
            }

            _filling = false;

            var keep = _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => ((ConfigSetting)r.Tag).Path == selected?.Path);
            if (keep != null) _grid.CurrentCell = keep.Cells[2];

            ShowDescription();
            UpdateState();
        }

        private static void Mark(DataGridViewRow row)
        {
            row.Cells[2].Style.ForeColor = StatusPanel.Warn;
            row.Cells[2].Style.SelectionForeColor = StatusPanel.Warn;
        }

        private void Edited(int index)
        {
            if (_filling || index < 0 || index >= _grid.Rows.Count) return;

            var row = _grid.Rows[index];
            if (!(row.Tag is ConfigSetting setting) || row.Cells[2].ReadOnly) return;

            var value = row.Cells[2].Value?.ToString() ?? "";

            if (value == setting.Value)
            {
                _edits.Remove(setting.Path);
                row.Cells[2].Style.ForeColor = Color.Empty;
                row.Cells[2].Style.SelectionForeColor = Color.Empty;
                _problem = "";
            }
            else
            {
                ServerConfigFile.Encode(setting, value, out var problem);
                if (problem != null)
                {
                    _problem = $"{setting.Name}: {problem}";
                    row.Cells[2].Value = _edits.TryGetValue(setting.Path, out var previous) ? previous : setting.Value;
                }
                else
                {
                    _edits[setting.Path] = value;
                    Mark(row);
                    _problem = "";
                }
            }

            UpdateState();
        }

        private void ShowDescription()
        {
            if (_filling) return;

            var setting = _grid.CurrentRow?.Tag as ConfigSetting;
            _description.Text = setting == null
                ? ""
                : setting.Path + Environment.NewLine +
                  (string.IsNullOrEmpty(setting.Description) ? "The file has no comment for this setting." : setting.Description);
        }

        private void Save()
        {
            _grid.EndEdit();
            if (_file == null || _edits.Count == 0) return;

            var list = string.Join(Environment.NewLine, _edits.Keys.Take(15));
            if (_edits.Count > 15) list += $"{Environment.NewLine}... and {_edits.Count - 15} more";

            if (MessageBox.Show(this, $"Save these changes to Config.js?\r\n\r\n{list}\r\n\r\nA copy of the current file is kept first.",
                    "Server Config", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                _file.Save(_edits, _backupFolder);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                _problem = ex.Message;
                UpdateState();
                MessageBox.Show(this, $"Config.js was not saved.\r\n\r\n{ex.Message}", "Server Config", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Logger.Info($"Config.js saved. Changed: {string.Join(", ", _edits.Keys)}");
            _edits.Clear();
            Reload(false);
        }

        private void Discard()
        {
            _grid.EndEdit();
            _edits.Clear();
            Reload(false);
        }

        private void Undo()
        {
            var path = _path();

            if (MessageBox.Show(this, "Put Config.js back to how it was before the last save made here?\r\n\r\n" +
                    "Anything changed in the file since then is replaced. A copy of it is kept.", "Undo Last Save",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            try
            {
                if (ServerConfigFile.Undo(path, _backupFolder)) Logger.Info("Config.js: the last save was undone.");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Config.js could not be restored.\r\n\r\n{ex.Message}", "Undo Last Save",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            _edits.Clear();
            Reload(false);
        }

        public void UpdateState()
        {
            _save.Enabled = _discard.Enabled = _edits.Count > 0;
            _undo.Enabled = _edits.Count == 0 && ServerConfigFile.Backups(_backupFolder).Count > 0;

            var parts = new List<string>();
            if (_problem.Length > 0) parts.Add(_problem);

            if (_file != null)
            {
                parts.Add($"{_file.Settings.Count} settings");
                if (_edits.Count > 0) parts.Add($"{_edits.Count} unsaved");

                var started = _serverStarted();
                if (started != null && File.Exists(_file.Path) && File.GetLastWriteTime(_file.Path) > started)
                    parts.Add("changed since the server started, so restart to apply");
                else if (File.Exists(_file.Path) && File.GetLastWriteTime(_file.Path) != _file.Modified)
                    parts.Add("changed on disk, use Refresh");
            }

            _note.Text = string.Join(". ", parts);
        }
    }
}
