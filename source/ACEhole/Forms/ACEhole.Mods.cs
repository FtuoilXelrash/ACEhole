using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class Main_Win : IModHost
    {
        private ModsPanel  _modsPanel;
        private RadarPanel _radarPanel;
        private TabPage    tab_ModRadar;
        private string     _liveModsFolder = "";
        private string     _liveModCounts  = "";

        string IModHost.AceExePath     => _config.Server.AceExePath;
        string IModHost.LogFilePath    => _config.Server.LogFilePath;
        string IModHost.LiveModsFolder => _liveModsFolder;
        string IModHost.BackupRoot     => Path.Combine(AppPaths.DataDirectory, "modbackups");
        string IModHost.ProfilesPath   => Path.Combine(AppPaths.DataDirectory, "modprofiles.json");
        string IModHost.ReviewsPath    => Path.Combine(AppPaths.DataDirectory, "modreviews.json");
        bool   IModHost.ServerRunning  => _processManager != null && _processManager.IsRunning;
        bool   IModHost.ModConnected   => _modClient.IsConnected;

        Task<ModResponse> IModHost.RequestAsync(string action, string name) => _modClient.RequestAsync(action, name);

        void IModHost.Report(string text, bool isError)
        {
            AppendConsole($"[ACEhole] {text}", isError ? Color.FromArgb(239, 83, 80) : Color.FromArgb(171, 71, 188));
            AppendModNotification($"({Logger.GetDisplayTimestamp()}) | [ACEhole] {text}\r\n");
            if (isError) Logger.Warning(text); else Logger.Info(text);
        }

        void IModHost.PutCommandInConsole(string command)
        {
            Main_Tabs.SelectedTab = tab_Console;
            consoleCommandComboBox.Text = command + " ";
            consoleCommandComboBox.Focus();
            consoleCommandComboBox.SelectionStart = consoleCommandComboBox.Text.Length;
        }

        private void CreateModViews()
        {
            _modsPanel  = new ModsPanel(this);
            _radarPanel = new RadarPanel(_modsPanel.Reviews);

            _modsPanel.PatchesChanged    += (s, e) => _radarPanel.Show(_modsPanel.Patches);
            _radarPanel.RefreshRequested += async (s, e) => await _modsPanel.RefreshAsync();
            _radarPanel.ReviewsChanged   += (s, e) => _modsPanel.ShowReviews();

            tab_ModMaintenance.Controls.Add(_modsPanel);
            tab_ModRadar.Controls.Add(_radarPanel);

            Main_Tabs.SelectedIndexChanged += (s, e) => RefreshModViews();
        }

        private async void RefreshModViews()
        {
            if (_modsPanel == null || _processManager == null || Main_Tabs.SelectedTab != tab_Mods) return;

            await _modsPanel.RefreshAsync();
        }

        private void TrackLiveMods(ServerStatus status)
        {
            var counts = $"{status.ModsRunning}/{status.ModsOff}/{status.ModsFailed}";
            if (status.ModsFolder == _liveModsFolder && counts == _liveModCounts) return;

            _liveModsFolder = status.ModsFolder;
            _liveModCounts  = counts;
            ReloadMods();
        }

        private void ForgetLiveMods()
        {
            _liveModsFolder = "";
            _liveModCounts  = "";
            ReloadMods();
        }

        private async void ReloadMods()
        {
            if (_modsPanel == null || IsDisposed) return;

            await _modsPanel.RefreshAsync();
        }
    }
}
