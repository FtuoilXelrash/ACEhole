using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public partial class ModsPanel : UserControl
    {
        private readonly IModHost       _host;
        private readonly DataGridView   _list;
        private readonly Label          _summary;
        private readonly Label          _title;
        private readonly Label          _description;
        private readonly Label          _problem;
        private readonly Button         _rescan;
        private readonly Button         _enable;
        private readonly Button         _disable;
        private readonly Button         _restart;
        private readonly Button         _rollBack;
        private readonly Button         _install;
        private readonly Button         _profileButton;
        private readonly SplitContainer _split;
        private readonly TabControl     _detailTabs;

        private List<ModEntry>    _mods    = new List<ModEntry>();
        private List<PatchTarget> _patches;
        private string            _folder  = "";
        private bool              _busy;
        private bool              _filling;
        private bool              _refreshing;
        private bool              _refreshAgain;

        public event EventHandler PatchesChanged;

        public IReadOnlyList<PatchTarget> Patches => _patches;

        public ModReviews Reviews { get; }

        public void ShowReviews()
        {
            if (!_busy) FillList();
        }

        public ModsPanel(IModHost host)
        {
            _host = host;
            Reviews = new ModReviews(host.ReviewsPath);
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            _summary       = UiKit.Note("");
            _rescan        = UiKit.Button("Rescan", async (s, e) => await Run(RescanAsync));
            _install       = UiKit.Button("Install Zip...", async (s, e) => await Run(InstallAsync));
            _profileButton = UiKit.Button("Profiles ▾", (s, e) => ShowProfiles());
            var refresh    = UiKit.Button("Refresh", async (s, e) => await RefreshAsync());
            var open       = UiKit.Button("Open Folder", (s, e) => OpenModsFolder());
            var toolbar    = UiKit.Bar(refresh, _rescan, _install, _profileButton, open, _summary);

            _list = UiKit.Grid(("", 6), ("Mod", 40), ("Version", 17), ("Status", 25));
            _list.Columns[0].SortMode = DataGridViewColumnSortMode.NotSortable;
            _list.SelectionChanged += (s, e) => { if (!_filling) SelectionChanged(); };

            _title = new Label { AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Margin = new Padding(6, 6, 6, 0) };
            _description = new Label { AutoSize = true, Margin = new Padding(8, 2, 6, 0), MaximumSize = new Size(700, 0), UseMnemonic = false };
            _problem = new Label { Name = "modProblemStatus", AutoSize = true, Margin = new Padding(8, 2, 6, 0), MaximumSize = new Size(700, 0), ForeColor = StatusPanel.Warn, UseMnemonic = false };
            _title.UseMnemonic = false;

            _enable   = UiKit.Button("Enable",  async (s, e) => await Run(() => SetModAsync(true)));
            _disable  = UiKit.Button("Disable", async (s, e) => await Run(() => SetModAsync(false)));
            _restart  = UiKit.Button("Restart", async (s, e) => await Run(RestartAsync));
            _rollBack = UiKit.Button("Roll Back...", async (s, e) => await Run(RollBackAsync));

            var header = new FlowLayoutPanel
            {
                Dock          = DockStyle.Top,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false
            };
            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(4, 4, 4, 4) };
            actions.Controls.AddRange(new Control[] { _enable, _disable, _restart, _rollBack });
            header.Controls.AddRange(new Control[] { _title, _description, _problem, actions });
            header.Resize += (s, e) =>
            {
                var width = new Size(Math.Max(200, header.ClientSize.Width - 20), 0);
                _description.MaximumSize = width;
                _problem.MaximumSize = width;
            };

            _detailTabs = new TabControl { Dock = DockStyle.Fill };
            _detailTabs.TabPages.Add(BuildDetailsTab());
            _detailTabs.TabPages.Add(BuildSettingsTab());
            _detailTabs.TabPages.Add(BuildLogTab());
            _detailTabs.TabPages.Add(BuildPatchesTab());
            _detailTabs.TabPages.Add(BuildCommandsTab());
            _detailTabs.SelectedIndexChanged += async (s, e) => { if (_detailTabs.SelectedTab == _logPage) await ShowLogAsync(); };

            _split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1000, 500), SplitterWidth = 6 };
            _split.Panel1.Controls.Add(_list);
            _split.Panel2.Controls.Add(_detailTabs);
            _split.Panel2.Controls.Add(header);
            _split.SplitterDistance = 400;
            _split.FixedPanel = FixedPanel.Panel1;

            Controls.Add(_split);
            Controls.Add(toolbar);

            SelectionChanged();
        }

        private ModEntry Selected => _list.SelectedRows.Count > 0 ? _list.SelectedRows[0].Tag as ModEntry : null;

        private bool Live => _host.ServerRunning && _host.ModConnected;

        private string ModFolder(ModEntry mod) => Path.Combine(_folder, mod.Folder);

        public async Task RefreshAsync()
        {
            if (_refreshing) { _refreshAgain = true; return; }
            _refreshing = true;

            try
            {
                do
                {
                    _refreshAgain = false;

                    var folder = Live && !string.IsNullOrEmpty(_host.LiveModsFolder)
                        ? _host.LiveModsFolder
                        : ModCatalog.FindModsFolder(_host.AceExePath);

                    var files = await Task.Run(() => ModCatalog.Scan(folder));
                    List<ModEntry> live = null;
                    List<PatchTarget> patches = null;

                    if (Live)
                    {
                        live    = await Read<List<ModEntry>>("mods");
                        patches = await Read<List<PatchTarget>>("patches");
                    }

                    if (IsDisposed) return;

                    _folder  = folder;
                    _mods    = ModCatalog.Merge(files, live);
                    _patches = patches;
                    FillList();
                    PatchesChanged?.Invoke(this, EventArgs.Empty);
                }
                while (_refreshAgain);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException)
            {
                _summary.Text = $"The mods folder could not be read: {ex.Message}";
            }
            finally
            {
                _refreshing = false;
            }
        }

        private async Task<T> Read<T>(string action) where T : class
        {
            var reply = await _host.RequestAsync(action);
            if (reply.Ok && reply.Data != null && reply.Data.Type != JTokenType.Null)
                return reply.Data.ToObject<T>();

            _host.Report($"Mod information could not be read: {reply.Error}", true);
            return null;
        }

        private void FillList()
        {
            var keep = Selected?.Folder;
            var sorted = _list.SortedColumn;
            var direction = _list.SortOrder == SortOrder.Descending
                ? System.ComponentModel.ListSortDirection.Descending
                : System.ComponentModel.ListSortDirection.Ascending;
            var shared = SharedTargets(_patches, Reviews).Where(t => t.NeedsCheck).SelectMany(t => t.Mods).ToHashSet(StringComparer.OrdinalIgnoreCase);

            _filling = true;
            try
            {
                _list.Rows.Clear();

                foreach (var mod in _mods)
                {
                    var (light, text, color) = Describe(mod);
                    var name = mod.Folder + (shared.Contains(mod.Folder) ? "  ⚠" : "") + (mod.Locked ? "  (locked)" : "");
                    int index = _list.Rows.Add(light, name, mod.Version, text);
                    var row = _list.Rows[index];
                    row.Tag = mod;
                    row.Cells[0].Style.ForeColor = color;
                    row.Cells[0].Style.SelectionForeColor = color;
                    row.Cells[1].ToolTipText = shared.Contains(mod.Folder) ? "Shares a patched server function that is worth checking. See Conflict Radar." : "";
                }

                if (sorted != null) _list.Sort(sorted, direction);

                _list.ClearSelection();
                var match = _list.Rows.Cast<DataGridViewRow>()
                    .FirstOrDefault(r => string.Equals(((ModEntry)r.Tag).Folder, keep, StringComparison.OrdinalIgnoreCase))
                    ?? _list.Rows.Cast<DataGridViewRow>().FirstOrDefault();

                if (match != null)
                {
                    match.Selected = true;
                    _list.CurrentCell = match.Cells[1];
                }
            }
            finally
            {
                _filling = false;
            }

            ShowSummary();
            SelectionChanged();
        }

        private void ShowSummary()
        {
            if (_mods.Count == 0)
            {
                _summary.Text = string.IsNullOrEmpty(_folder)
                    ? "Set the ACE Executable path in Settings to find the mods folder."
                    : $"No mods found in {_folder}";
                return;
            }

            int running = _mods.Count(m => m.Status == "Active");
            int enabled = _mods.Count(m => m.Enabled);
            int failed = _mods.Count(m => m.Status == "LoadFailure" || m.Status == ModCatalog.Incomplete || m.Status == ModCatalog.Unreadable);

            var counts = Live
                ? $"{_mods.Count} installed, {running} running, {_mods.Count - running - failed} off, {failed} failed"
                : $"{_mods.Count} installed, {enabled} enabled, {_mods.Count - enabled} disabled, {failed} with problems";

            var mode = Live ? "Live"
                : _host.ServerRunning ? "Server running without ACEholeMod: changes apply at the next start"
                : "Server stopped: changes apply at the next start";

            _summary.Text = $"{counts}.  {mode}.";
        }

        private (string Light, string Text, Color Color) Describe(ModEntry mod)
        {
            switch (mod.Status)
            {
                case "Active":               return ("●", "Running", StatusPanel.Good);
                case "Inactive":
                case "Unloaded":             return ("○", "Off", StatusPanel.Idle);
                case "LoadFailure":          return ("✖", "Load failed", StatusPanel.Bad);
                case ModCatalog.Enabled:     return ("●", "Enabled", StatusPanel.Idle);
                case ModCatalog.Disabled:    return ("○", "Disabled", StatusPanel.Idle);
                case ModCatalog.NotScanned:  return ("○", "Not scanned", StatusPanel.Warn);
                default:                     return ("✖", mod.Status, StatusPanel.Bad);
            }
        }

        private void SelectionChanged()
        {
            var mod = Selected;
            if (mod == null && _list.Rows.Count > 0) return;

            if (_settings != null && _settingsDirty && mod?.Folder != _settings.Mod)
            {
                if (MessageBox.Show(this, $"Discard the unsaved settings changes for {_settings.Mod}?", "Unsaved Changes",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    SelectFolder(_settings.Mod);
                    return;
                }
                _settingsDirty = false;
            }

            _title.Text       = mod == null ? "No mod selected" : $"{mod.Name} {mod.Version}";
            _description.Text = mod == null ? "" : mod.Description;
            _problem.Text     = mod?.Problem ?? "";
            _problem.Visible  = _problem.Text.Length > 0;

            UpdateButtons();
            ShowDetails(mod);
            ShowSettings(mod);
            ShowPatches(mod);
            ShowCommands(mod);
            ClearLog(mod);
        }

        private void SelectFolder(string folder)
        {
            var row = _list.Rows.Cast<DataGridViewRow>()
                .FirstOrDefault(r => string.Equals(((ModEntry)r.Tag).Folder, folder, StringComparison.OrdinalIgnoreCase));
            if (row == null) { _settingsDirty = false; return; }

            _filling = true;
            _list.ClearSelection();
            row.Selected = true;
            _list.CurrentCell = row.Cells[1];
            _filling = false;
        }

        private void UpdateButtons()
        {
            var mod = Selected;
            bool usable = !_busy && mod != null && !mod.Locked &&
                          mod.Status != ModCatalog.Unreadable && mod.Status != ModCatalog.Incomplete;
            bool live = Live;
            bool running = mod?.Status == "Active";
            bool scanned = mod?.Status != ModCatalog.NotScanned;

            _enable.Enabled   = usable && (live ? scanned && !running : !mod.Enabled);
            _disable.Enabled  = usable && (live ? scanned && (running || mod.Enabled) : mod.Enabled);
            _restart.Enabled  = usable && live && running;
            _rollBack.Enabled = !_busy && mod != null && !(mod.Locked && _host.ServerRunning) &&
                                ModPackages.Backups(mod.Folder, _host.BackupRoot).Count > 0;

            _rescan.Enabled        = !_busy;
            _install.Enabled       = !_busy;
            _profileButton.Enabled = !_busy;
            UpdateSettingsButtons();
        }

        private async Task Run(Func<Task> work)
        {
            if (_busy) return;

            _busy = true;
            UseWaitCursor = true;
            UpdateButtons();

            try
            {
                await work();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException ||
                                       ex is InvalidDataException || ex is ArgumentException || ex is Newtonsoft.Json.JsonException)
            {
                Logger.Warning($"MODs tab: {ex.Message}");
                _host.Report(ex.Message, true);
                MessageBox.Show(this, ex.Message, "MODs", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _busy = false;
                UseWaitCursor = false;
                if (!IsDisposed) UpdateButtons();
            }
        }

        private bool Confirm(string text, string title)
            => MessageBox.Show(this, text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        private void OpenModsFolder()
        {
            if (string.IsNullOrEmpty(_folder) || !Directory.Exists(_folder))
            {
                _host.Report("The mods folder was not found.", true);
                return;
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_folder) { UseShellExecute = true });
        }
    }
}
