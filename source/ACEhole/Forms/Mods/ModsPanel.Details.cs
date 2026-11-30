using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public class SharedTarget
    {
        public string       Target     { get; set; }
        public List<string> Mods       { get; set; }
        public bool         NeedsCheck { get; set; }
        public bool         Reviewed   { get; set; }
        public string       Signature  { get; set; }
        public string       Detail     { get; set; }
    }

    public partial class ModsPanel
    {
        private TextBox      _details;
        private DataGridView _settingsGrid;
        private TextBox      _settingsText;
        private RadioButton  _formView;
        private RadioButton  _textView;
        private Button       _save;
        private Button       _saveApply;
        private Button       _undo;
        private Button       _reload;
        private Label        _settingsNote;
        private ModSettings  _settings;
        private bool         _settingsDirty;
        private bool         _loadingSettings;
        private TabPage      _logPage;
        private RichTextBox  _log;
        private CheckBox     _problemsOnly;
        private DataGridView _patchGrid;
        private Label        _patchNote;
        private DataGridView _commandGrid;
        private Label        _commandNote;
        private int          _logRequest;

        public static List<SharedTarget> SharedTargets(IReadOnlyList<PatchTarget> patches, ModReviews reviews = null)
        {
            if (patches == null) return new List<SharedTarget>();

            return patches.Select(target =>
            {
                var mods = target.Patches.Select(p => p.Mod).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
                var risky = mods.Count > 1 && target.Patches.Any(p => p.CanSkip || p.Kind == "Transpiler");
                var signature = Signature(target);
                var reviewed = risky && reviews != null && reviews.Matches(target.Target, signature);

                return new SharedTarget
                {
                    Target     = target.Target,
                    Mods       = mods,
                    NeedsCheck = risky && !reviewed,
                    Reviewed   = reviewed,
                    Signature  = signature,
                    Detail     = string.Join("; ", target.Patches.Select(p => $"{p.Mod} {Kind(p)}"))
                };
            })
            .Where(t => t.Mods.Count > 0)
            .OrderByDescending(t => t.NeedsCheck)
            .ThenByDescending(t => t.Reviewed)
            .ThenByDescending(t => t.Mods.Count)
            .ThenBy(t => t.Target, StringComparer.Ordinal)
            .ToList();
        }

        private static string Signature(PatchTarget target)
            => string.Join("|", target.Patches.Select(p => $"{p.Mod}:{p.Kind}:{p.Method}:{p.CanSkip}").OrderBy(p => p, StringComparer.Ordinal));

        private static string Kind(PatchUse patch)
        {
            if (patch.CanSkip) return "prefix that can skip the original";
            if (patch.Kind == "Transpiler") return "transpiler that rewrites it";
            return patch.Kind.ToLowerInvariant();
        }

        private TabPage BuildDetailsTab()
        {
            var page = new TabPage("Details");
            _details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None };
            page.Controls.Add(_details);
            return page;
        }

        private TabPage BuildSettingsTab()
        {
            var page = new TabPage("Settings");

            _formView = new RadioButton { Text = "Form", AutoSize = true, Checked = true, Margin = new Padding(6, 7, 3, 3) };
            _textView = new RadioButton { Text = "Text", AutoSize = true, Margin = new Padding(3, 7, 12, 3) };
            _formView.CheckedChanged += (s, e) => SwitchSettingsView();
            _save      = UiKit.Button("Save", async (s, e) => await Run(() => SaveSettingsAsync(false)));
            _saveApply = UiKit.Button("Save and Apply", async (s, e) => await Run(() => SaveSettingsAsync(true)));
            _undo      = UiKit.Button("Undo Last Save", async (s, e) => await Run(UndoSettingsAsync));
            _reload    = UiKit.Button("Reload", (s, e) => { _settingsDirty = false; ShowSettings(Selected); });
            _settingsNote = UiKit.Note("");
            var bar = UiKit.Bar(_formView, _textView, _save, _saveApply, _undo, _reload, _settingsNote);

            _settingsGrid = UiKit.Grid(("Setting", 55), ("Type", 15), ("Value", 45));
            _settingsGrid.ReadOnly = false;
            _settingsGrid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            _settingsGrid.EditMode = DataGridViewEditMode.EditOnEnter;
            _settingsGrid.Columns[0].ReadOnly = true;
            _settingsGrid.Columns[1].ReadOnly = true;
            foreach (DataGridViewColumn column in _settingsGrid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _settingsGrid.CellValueChanged += (s, e) => { if (!_loadingSettings && e.RowIndex >= 0) MarkDirty(); };
            _settingsGrid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_settingsGrid.IsCurrentCellDirty && !_loadingSettings) MarkDirty();
                if (_settingsGrid.CurrentCell is DataGridViewComboBoxCell) _settingsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _settingsGrid.DataError += (s, e) => e.ThrowException = false;

            _settingsText = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                AcceptsReturn = true, AcceptsTab = true, MaxLength = 0, Font = new Font("Consolas", 9.5f), Visible = false
            };
            _settingsText.TextChanged += (s, e) => { if (!_loadingSettings) MarkDirty(); };

            page.Controls.Add(_settingsGrid);
            page.Controls.Add(_settingsText);
            page.Controls.Add(bar);
            return page;
        }

        private void MarkDirty()
        {
            if (_settings == null || _settingsDirty) return;

            _settingsDirty = true;
            _settingsNote.Text = "Unsaved changes.";
            UpdateSettingsButtons();
        }

        private void ShowSettings(ModEntry mod)
        {
            if (_settingsDirty && _settings != null && mod?.Folder == _settings.Mod) return;

            _loadingSettings = true;
            try
            {
                _settings = null;
                _settingsDirty = false;
                _settingsGrid.Rows.Clear();
                _settingsText.Clear();
                _settingsNote.Text = "";

                if (mod == null || string.IsNullOrEmpty(_folder)) return;

                _settings = ModSettings.Load(ModFolder(mod));
                if (_settings == null)
                {
                    _settingsNote.Text = "This mod has no Settings.json. Mods usually create it the first time they run.";
                    return;
                }

                _settingsText.Text = _settings.Text.Replace("\r\n", "\n").Replace("\n", "\r\n");

                if (_settings.Error != null)
                {
                    _settingsNote.Text = $"The file has an error, so only Text view is available: {_settings.Error}";
                    _textView.Checked = true;
                    return;
                }

                FillSettingsGrid();
                if (_settings.HasComments) _settingsNote.Text = "This file has comments. Saving from Form view removes them.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _settings = null;
                _settingsNote.Text = $"Settings could not be read: {ex.Message}";
            }
            finally
            {
                _loadingSettings = false;
                UpdateSettingsButtons();
            }
        }

        private void FillSettingsGrid()
        {
            foreach (var setting in _settings.Rows())
            {
                var type = setting.Type == JTokenType.Boolean ? "on / off"
                    : setting.Type == JTokenType.Integer ? "whole number"
                    : setting.Type == JTokenType.Float ? "number"
                    : setting.Type == JTokenType.Null ? "empty"
                    : setting.Type == JTokenType.String ? "text"
                    : "";

                int index = _settingsGrid.Rows.Add(setting.Path, type, null);
                var row = _settingsGrid.Rows[index];
                row.Tag = setting;

                if (setting.Type == JTokenType.Boolean)
                {
                    var choice = new DataGridViewComboBoxCell { FlatStyle = FlatStyle.Flat };
                    choice.Items.AddRange("true", "false");
                    row.Cells[2] = choice;
                }

                row.Cells[2].Value = setting.Value;
                row.Cells[2].ReadOnly = !setting.Editable;
            }
        }

        private void SwitchSettingsView()
        {
            if (_loadingSettings)
            {
                _settingsGrid.Visible = _formView.Checked;
                _settingsText.Visible = !_formView.Checked;
                return;
            }

            if (_settingsDirty)
            {
                MessageBox.Show(this, "Save or reload your changes before switching views.", "Settings", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _loadingSettings = true;
                if (_formView.Checked) _textView.Checked = true; else _formView.Checked = true;
                _loadingSettings = false;
                return;
            }

            if (_formView.Checked && _settings?.Error != null)
            {
                _textView.Checked = true;
                return;
            }

            _settingsGrid.Visible = _formView.Checked;
            _settingsText.Visible = !_formView.Checked;
        }

        private void UpdateSettingsButtons()
        {
            if (_save == null) return;

            var mod = Selected;
            bool has = !_busy && _settings != null;

            _save.Enabled      = has && _settingsDirty;
            _saveApply.Enabled = has && _settingsDirty && Live && mod != null && !mod.Locked && mod.Status == "Active";
            _undo.Enabled      = has && mod != null && ModSettings.Backups(ModFolder(mod), _host.BackupRoot).Count > 0;
            _reload.Enabled    = !_busy && mod != null;
            _settingsGrid.Enabled = !_busy;
            _settingsText.ReadOnly = _busy || _settings == null;
        }

        private async Task SaveSettingsAsync(bool apply)
        {
            var mod = Selected;
            if (mod == null || _settings == null) return;

            _settingsGrid.EndEdit();
            string text;

            if (_formView.Checked)
            {
                var edits = _settingsGrid.Rows.Cast<DataGridViewRow>()
                    .Select(r => (Setting: (SettingRow)r.Tag, Value: r.Cells[2].Value?.ToString() ?? ""))
                    .Where(r => r.Setting.Editable && r.Value != r.Setting.Value)
                    .ToDictionary(r => r.Setting.Path, r => r.Value);

                var errors = new List<string>();
                text = _settings.Apply(edits, errors);
                if (text == null) throw new FormatException(string.Join("\n", errors));

                if (_settings.HasComments && !Confirm("Saving from Form view removes the comments in this file. The old file is kept as a backup.\n\nSave anyway?", "Save Settings"))
                    return;
            }
            else
            {
                text = _settingsText.Text;
                var problem = ModSettings.Check(text);
                if (problem != null) throw new FormatException($"The settings were not saved.\n{problem}");
            }

            var folder = ModFolder(mod);
            if (File.ReadAllText(_settings.Path) != _settings.Text &&
                !Confirm("The file changed on disk since it was opened. Replace it with your version? The changed file is kept as a backup.", "Save Settings"))
                return;

            await ChangeSettings(mod, apply, () => ModSettings.Save(folder, text, _host.BackupRoot),
                apply ? $"{mod.Folder} settings saved and applied." : $"{mod.Folder} settings saved." +
                    (Live && mod.Status == "Active" ? " Restart the mod to use them." : ""));
        }

        private async Task UndoSettingsAsync()
        {
            var mod = Selected;
            if (mod == null) return;

            bool apply = Live && !mod.Locked && mod.Status == "Active";
            if (!Confirm($"Put back the settings from before the last save{(apply ? " and restart the mod" : "")}?", "Undo Last Save"))
                return;

            var folder = ModFolder(mod);
            await ChangeSettings(mod, apply, () => ModSettings.Undo(folder, _host.BackupRoot), $"{mod.Folder} settings restored.");
        }

        private async Task ChangeSettings(ModEntry mod, bool apply, Action change, string success)
        {
            apply = apply && Live && !mod.Locked;

            if (apply && !await Send("stop", mod.Folder, null)) return;

            try
            {
                change();
                _settingsDirty = false;
                _host.Report(success, false);
            }
            finally
            {
                if (apply) await Send("start", mod.Folder, null);
            }

            if (apply) await RefreshAsync();
            else ShowSettings(Selected);
        }

        private TabPage BuildLogTab()
        {
            _logPage = new TabPage("Log");
            _problemsOnly = new CheckBox { Text = "Problems only", AutoSize = true, Margin = new Padding(6, 7, 6, 3) };
            _problemsOnly.CheckedChanged += async (s, e) => await ShowLogAsync();
            var refresh = UiKit.Button("Refresh", async (s, e) => await ShowLogAsync());
            var bar = UiKit.Bar(refresh, _problemsOnly, UiKit.Note("Server log entries that name this mod."));

            _log = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, Font = new Font("Consolas", 9f), BorderStyle = BorderStyle.None };

            _logPage.Controls.Add(_log);
            _logPage.Controls.Add(bar);
            return _logPage;
        }

        private async void ClearLog(ModEntry mod)
        {
            _logRequest++;
            _log.Clear();
            if (_detailTabs != null && _detailTabs.SelectedTab == _logPage) await ShowLogAsync();
        }

        private async Task ShowLogAsync()
        {
            var mod = Selected;
            _log.Clear();
            if (mod == null) return;

            int request = ++_logRequest;
            var path = _host.LogFilePath;
            var name = mod.Folder;
            bool problems = _problemsOnly.Checked;

            try
            {
                var entries = await Task.Run(() => ModLog.Read(path, name, problems));
                if (request != _logRequest || IsDisposed) return;

                _log.Clear();
                if (entries.Count == 0)
                {
                    _log.Text = problems ? $"No problems that name {name} were found." : $"No log entries that name {name} were found.";
                    return;
                }

                foreach (var entry in entries)
                {
                    _log.SelectionStart = _log.TextLength;
                    _log.SelectionColor = entry.IsProblem ? StatusPanel.Bad : _log.ForeColor;
                    _log.AppendText(entry.Text + Environment.NewLine);
                }
                _log.SelectionStart = _log.TextLength;
                _log.ScrollToCaret();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                if (request == _logRequest) _log.Text = ex.Message;
            }
        }

        private TabPage BuildPatchesTab()
        {
            var page = new TabPage("Patches");
            _patchNote = UiKit.Note("");
            _patchGrid = UiKit.Grid(("Server function", 45), ("This mod adds", 22), ("Also patched by", 28));
            page.Controls.Add(_patchGrid);
            page.Controls.Add(UiKit.Bar(_patchNote));
            return page;
        }

        private void ShowPatches(ModEntry mod)
        {
            _patchGrid.Rows.Clear();

            if (_patches == null)
            {
                _patchNote.Text = "Patches are shown while the server runs with ACEholeMod connected.";
                return;
            }
            if (mod == null) { _patchNote.Text = ""; return; }

            foreach (var target in _patches)
            {
                var own = target.Patches.Where(p => string.Equals(p.Mod, mod.Folder, StringComparison.OrdinalIgnoreCase)).ToList();
                if (own.Count == 0) continue;

                var others = target.Patches.Where(p => !string.Equals(p.Mod, mod.Folder, StringComparison.OrdinalIgnoreCase))
                    .Select(p => $"{p.Mod} ({Kind(p)})").Distinct();

                int index = _patchGrid.Rows.Add(target.Target, string.Join(", ", own.Select(Kind).Distinct()), string.Join(", ", others));
                var row = _patchGrid.Rows[index];
                foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = cell.Value?.ToString();
            }

            _patchNote.Text = _patchGrid.Rows.Count == 0
                ? "This mod has no patches in place now."
                : $"{_patchGrid.Rows.Count} server function(s) patched.";
        }

        private TabPage BuildCommandsTab()
        {
            var page = new TabPage("Commands");
            _commandNote = UiKit.Note("");
            _commandGrid = UiKit.Grid(("Command", 20), ("Access", 14), ("Description", 38), ("Usage", 28));
            _commandGrid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) _host.PutCommandInConsole(_commandGrid.Rows[e.RowIndex].Cells[0].Value.ToString().TrimStart('/'));
            };
            page.Controls.Add(_commandGrid);
            page.Controls.Add(UiKit.Bar(_commandNote));
            return page;
        }

        private void ShowCommands(ModEntry mod)
        {
            _commandGrid.Rows.Clear();

            if (!Live)
            {
                _commandNote.Text = "Commands are shown while the server runs with ACEholeMod connected.";
                return;
            }
            if (mod == null) { _commandNote.Text = ""; return; }

            foreach (var command in mod.Commands)
            {
                int index = _commandGrid.Rows.Add("/" + command.Name, command.Access, command.Description, command.Usage);
                foreach (DataGridViewCell cell in _commandGrid.Rows[index].Cells) cell.ToolTipText = cell.Value?.ToString();
            }

            _commandNote.Text = mod.Commands.Count == 0
                ? "This mod has no commands loaded."
                : "Double-click a command to put it in the console command box.";
        }

        private void ShowDetails(ModEntry mod)
        {
            if (mod == null || string.IsNullOrEmpty(_folder))
            {
                _details.Text = "";
                return;
            }

            var folder = ModFolder(mod);
            var text = new StringBuilder();
            text.AppendLine($"Folder:        {folder}");
            text.AppendLine($"Version:       {mod.Version}");
            text.AppendLine($"Author:        {mod.Author}");
            text.AppendLine($"State:         {Describe(mod).Text}");
            text.AppendLine($"Saved choice:  {(mod.Enabled ? "on" : "off")}");
            text.AppendLine($"Hot reload:    {(mod.HotReload ? "on" : "off")}");
            text.AppendLine($"Settings:      {(File.Exists(Path.Combine(folder, ModSettings.FileName)) ? ModSettings.FileName : "none")}");
            text.AppendLine($"Saved versions: {ModPackages.Backups(mod.Folder, _host.BackupRoot).Count}");
            text.AppendLine($"Backups kept in: {Path.Combine(_host.BackupRoot, mod.Folder)}");
            if (mod.Locked) text.AppendLine().AppendLine("ACEholeMod carries the connection to ACEhole, so it cannot be turned off or restarted here.");
            _details.Text = text.ToString();
            _details.Select(0, 0);
        }
    }
}
