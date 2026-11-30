using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class Main_Win : IRestartTarget
    {
        private ServerConfigPanel _serverConfigPanel;
        private TabControl        _serverConfigTabs;
        private TabPage           tab_ConfigFile;
        private ManualRestartPanel _manualRestartPanel;
        private ScheduledRestartsPanel _scheduledRestartsPanel;
        private System.Windows.Forms.Timer _restartTimer;

        bool IRestartTarget.Running  => _processManager != null && _processManager.IsRunning && _processManager.State == ServerState.Running;
        bool IRestartTarget.Counting => _processManager != null && _processManager.ShutdownCounting;
        bool IRestartTarget.Held     => ServerHeld;

        string IRestartTarget.Restart(int seconds, string message) => _processManager.BeginCountdownRestart(seconds, message);

        private void SetupScheduledRestarts(TabPage tab)
        {
            var store = new RestartStore(Path.Combine(AppPaths.DataDirectory, "restarts.json"));
            if (store.Error != null) Logger.Warning(store.Error);

            var scheduler = new RestartScheduler(store, this);
            scheduler.Logged += text =>
            {
                Logger.Info(text);
                AppendConsole($"[ACEhole] {text}", Color.FromArgb(255, 193, 7));
            };

            _scheduledRestartsPanel = new ScheduledRestartsPanel(store, () => _processManager);
            tab.Controls.Add(_scheduledRestartsPanel);

            _restartTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            _restartTimer.Tick += (s, e) =>
            {
                scheduler.Tick(DateTime.Now);
                _scheduledRestartsPanel.RefreshList();
            };
            Shown += (s, e) => _restartTimer.Start();
        }

        private void SetupServerConfigTab()
        {
            var font = new Font("Segoe UI", 9f);

            tab_ServerConfig = new TabPage { Text = "Server Configuration", Name = "tab_ServerConfig", Font = font };

            _serverConfigTabs   = new TabControl { Dock = DockStyle.Fill, Font = font };
            tab_ConfigFile      = new TabPage { Text = "Server Config",   Font = font };
            var tab_Restarts    = new TabPage { Text = "Server Restarts", Font = font };
            var tab_DynamicOpts = new TabPage { Text = "Dynamic Options", Font = font };

            var restartTabs   = new TabControl { Dock = DockStyle.Fill, Font = font };
            var tab_Manual    = new TabPage { Text = "Manual Restart",     Font = font };
            var tab_Scheduled = new TabPage { Text = "Scheduled Restarts", Font = font };
            restartTabs.Controls.AddRange(new TabPage[] { tab_Manual, tab_Scheduled });
            tab_Restarts.Controls.Add(restartTabs);

            _serverConfigPanel = new ServerConfigPanel(
                () => ServerConfigFile.PathFor(_config.Server.AceExePath),
                () => _processManager != null && _processManager.IsRunning && _serverStartTime != DateTime.MinValue
                    ? _serverStartTime
                    : (DateTime?)null,
                Path.Combine(AppPaths.DataDirectory, "configbackups"));
            tab_ConfigFile.Controls.Add(_serverConfigPanel);

            _manualRestartPanel = new ManualRestartPanel(() => _processManager, () => _config?.Server, () => ServerHeld);
            tab_Manual.Controls.Add(_manualRestartPanel);

            SetupScheduledRestarts(tab_Scheduled);

            _serverConfigTabs.Controls.AddRange(new TabPage[] { tab_ConfigFile, tab_Restarts, tab_DynamicOpts });
            tab_ServerConfig.Controls.Add(_serverConfigTabs);

            Main_Tabs.TabPages.Add(tab_ServerConfig);

            Main_Tabs.SelectedIndexChanged         += (s, e) => ShowServerConfig();
            _serverConfigTabs.SelectedIndexChanged += (s, e) => ShowServerConfig();
            Shown     += (s, e) => ShowServerConfig();
            Activated += (s, e) => ShowServerConfig();

            var _ = tab_ServerConfig.Handle;
        }

        private void ShowServerConfig()
        {
            if (_serverConfigPanel == null || _config == null || Main_Tabs.SelectedTab != tab_ServerConfig ||
                _serverConfigTabs.SelectedTab != tab_ConfigFile)
                return;

            _serverConfigPanel.ReloadIfChanged();
        }

        private bool ConfirmExit() => ConfirmConfigExit() && ConfirmBackupExit();

        private bool ConfirmConfigExit()
            => _serverConfigPanel == null || !_serverConfigPanel.HasUnsavedChanges ||
               MessageBox.Show("Server Config has changes that are not saved. Close ACEhole and lose them?", "Unsaved Changes",
                   MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
}
