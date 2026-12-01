using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class Main_Win : IPlayersHost
    {
        private PlayersPanel _playersPanel;
        private TabPage      tab_Players;

        bool IPlayersHost.ServerRunning => _processManager != null && _processManager.IsRunning;
        bool IPlayersHost.ModConnected  => _modClient.IsConnected;

        bool IPlayersHost.AllowActions
        {
            get => _config?.Players.AllowActions ?? true;
            set
            {
                if (_config == null || _config.Players.AllowActions == value) return;

                _config.Players.AllowActions = value;
                ConfigManager.SaveConfig(_config);
            }
        }

        Task<ModResponse> IPlayersHost.RequestAsync(string action, string name, string text, int? minutes)
            => _modClient.RequestAsync(action, name, text, minutes: minutes);

        void IPlayersHost.Report(string text, bool isError)
        {
            AppendConsole($"[ACEhole] {text}", isError ? Color.FromArgb(239, 83, 80) : Color.FromArgb(171, 71, 188));
            if (isError) Logger.Warning(text); else Logger.Info(text);
        }

        private void SetupPlayersTab()
        {
            var font = new Font("Segoe UI", 9f);

            tab_Players = new TabPage { Text = "Players", Name = "tab_Players", Font = font };
            Main_Tabs.TabPages.Add(tab_Players);

            var _ = tab_Players.Handle;
        }

        private void CreatePlayerViews()
        {
            _playersPanel = new PlayersPanel(this);
            tab_Players.Controls.Add(_playersPanel);

            Main_Tabs.SelectedIndexChanged += (s, e) =>
            {
                if (Main_Tabs.SelectedTab == tab_Players) RefreshPlayers();
            };
        }

        private async void RefreshPlayers()
        {
            if (_playersPanel == null || IsDisposed) return;

            await _playersPanel.RefreshAsync();
        }
    }
}
