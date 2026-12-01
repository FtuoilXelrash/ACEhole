using System;
using System.Drawing;

namespace ACEhole
{
    public partial class Main_Win
    {
        private readonly StatusPanel _statusPanel = new StatusPanel();
        private readonly SystemInfo  _systemInfo  = new SystemInfo();

        private void SetupStatusTab()
        {
            tab_Status.Controls.Add(_statusPanel);
            _statusPanel.RefreshRequested += (s, e) => RefreshStatusTab();
        }

        private void ShowLogStatus(bool tailing)
        {
            _statusPanel.Set(StatusField.LogFile, tailing ? "● Tailing" : "● Not tailing",
                tailing ? StatusPanel.Good : StatusPanel.Idle);
        }

        private void ShowModStatus(string version = null)
        {
            if (!_processManager.IsRunning)
                _statusPanel.Clear(StatusField.Mod);
            else if (_modClient.IsConnected)
                _statusPanel.Set(StatusField.Mod,
                    string.IsNullOrEmpty(version) ? "● Connected" : $"● Connected ({version})", StatusPanel.Good);
            else
                _statusPanel.Set(StatusField.Mod, "● Not detected", StatusPanel.Warn);
        }

        private void ModConnected(string version)
        {
            ShowModStatus(version);
            AppendConsole($"[ACEhole] Mod connected (ACEholeMod {version})", Color.FromArgb(76, 175, 80));
            Logger.Info($"ACEholeMod {version} connected.");
            RefreshPlayers();
        }

        private void ModDisconnected()
        {
            AppendConsole("[ACEhole] Mod disconnected", Color.FromArgb(255, 152, 0));
            Logger.Info("ACEholeMod disconnected.");
            ShowModStatus();
            _statPlayers = "--";
            ClearServerFigures();
            UpdateStatusBar();
            ForgetLiveMods();
            RefreshPlayers();
        }

        private void ModProblem(string problem)
        {
            AppendConsole($"[ACEhole] {problem}", Color.FromArgb(255, 152, 0));
            Logger.Warning(problem);

            if (_processManager.IsRunning && !_modClient.IsConnected)
                _statusPanel.Set(StatusField.Mod, "● Not connected, see console", StatusPanel.Warn);
        }

        private void ShowServerStatus(ServerStatus status)
        {
            if (!_modClient.IsConnected) return;

            _statPlayers = status.Online.ToString();

            _statusPanel.Set(StatusField.World,         status.World);
            _statusPanel.Set(StatusField.ServerVersion, ShortVersion(status.Version));
            _statusPanel.Set(StatusField.PlayersOnline, status.Online.ToString("N0"));
            _statusPanel.Set(StatusField.MaxPlayers,    status.Max.ToString("N0"));
            _statusPanel.Set(StatusField.Characters,    status.Characters.ToString("N0"));
            _statusPanel.Set(StatusField.Accounts,      status.Accounts?.ToString("N0"));
            _statusPanel.Set(StatusField.GameTime,      ShortGameTime(status.GameTime));
            _statusPanel.Set(StatusField.Landblocks,    status.Landblocks.ToString("N0"));
            _statusPanel.Set(StatusField.DatabaseQueue, status.DatabaseQueue.ToString("N0"),
                status.DatabaseQueue > 100 ? StatusPanel.Warn : StatusPanel.Good);
            _statusPanel.Set(StatusField.ManagedHeap,   SystemInfo.Size(status.ManagedMemory));
            _statusPanel.Set(StatusField.ModsInstalled, (status.ModsRunning + status.ModsOff + status.ModsFailed).ToString());
            _statusPanel.Set(StatusField.ModsRunning,   status.ModsRunning.ToString());
            _statusPanel.Set(StatusField.ModsOff,       status.ModsOff.ToString());
            _statusPanel.Set(StatusField.ModsFailed,    status.ModsFailed.ToString(),
                status.ModsFailed > 0 ? StatusPanel.Bad : StatusPanel.Good);

            UpdateStatusBar();
            TrackLiveMods(status);
        }

        private static string ShortVersion(string version)
        {
            var parts = (version ?? "").Split('-');
            var numbers = parts[0].Split('.');

            return parts.Length >= 3 && numbers.Length >= 3
                ? $"{numbers[0]}.{numbers[1]}.{numbers[2]} ({parts[parts.Length - 1]})"
                : version;
        }

        private static string ShortGameTime(string time)
        {
            return (time ?? "").Replace("Date: ", "").Replace("  Time: ", ", ");
        }

        private void ClearServerFigures()
        {
            _statusPanel.Clear(
                StatusField.World, StatusField.ServerVersion, StatusField.PlayersOnline, StatusField.MaxPlayers,
                StatusField.Characters, StatusField.Accounts, StatusField.GameTime, StatusField.Landblocks,
                StatusField.DatabaseQueue, StatusField.ManagedHeap, StatusField.ModsInstalled,
                StatusField.ModsRunning, StatusField.ModsOff, StatusField.ModsFailed);
        }

        private void RefreshStatusTab()
        {
            UpdateProcessGroup();
            UpdateComputerGroup();
        }

        private void UpdateProcessGroup()
        {
            var sample = _processManager.Sample();

            if (sample == null)
            {
                _statusPanel.Clear(StatusField.ProcessId, StatusField.ProcessCpu, StatusField.ProcessMemory,
                    StatusField.PrivateMemory, StatusField.Threads, StatusField.Uptime);
                _lastCpuWallTime = DateTime.MinValue;
                return;
            }

            _statusPanel.Set(StatusField.ProcessId,     sample.Pid.ToString());
            _statusPanel.Set(StatusField.ProcessMemory, SystemInfo.Size(sample.WorkingSet));
            _statusPanel.Set(StatusField.PrivateMemory, SystemInfo.Size(sample.PrivateMemory));
            _statusPanel.Set(StatusField.Threads,       sample.Threads.ToString("N0"));

            DateTime now = DateTime.UtcNow;
            if (_lastCpuWallTime != DateTime.MinValue)
            {
                double cpu  = (sample.CpuTime - _lastCpuTime).TotalSeconds;
                double wall = (now - _lastCpuWallTime).TotalSeconds;
                if (wall >= 0.5 && cpu >= 0)
                {
                    double percent = cpu / (wall * Environment.ProcessorCount) * 100.0;
                    _statusPanel.Set(StatusField.ProcessCpu, $"{Math.Min(percent, 100.0):F1}%");
                    _lastCpuTime     = sample.CpuTime;
                    _lastCpuWallTime = now;
                }
            }
            else
            {
                _lastCpuTime     = sample.CpuTime;
                _lastCpuWallTime = now;
            }

            if (_serverStartTime != DateTime.MinValue)
                _statusPanel.Set(StatusField.Uptime, FormatUptimeSpan(DateTime.Now - _serverStartTime));
        }

        private void UpdateComputerGroup()
        {
            if (Main_Tabs.SelectedTab != tab_Status) return;

            var sample = _systemInfo.Read(_config.Server.AceExePath);

            _statusPanel.Set(StatusField.ComputerCpu, sample.CpuPercent == null ? null : $"{sample.CpuPercent:F1}%");
            _statusPanel.Set(StatusField.TotalMemory,
                sample.TotalMemory == null ? null : SystemInfo.Size(sample.TotalMemory.Value));

            if (sample.AvailableMemory != null && sample.TotalMemory > 0)
            {
                double free = sample.AvailableMemory.Value * 100.0 / sample.TotalMemory.Value;
                _statusPanel.Set(StatusField.AvailableMemory,
                    $"{SystemInfo.Size(sample.AvailableMemory.Value)} ({free:F0}% free)",
                    free < 10 ? StatusPanel.Bad : free < 20 ? StatusPanel.Warn : StatusPanel.Good);
            }
            else
                _statusPanel.Clear(StatusField.AvailableMemory);

            if (sample.DiskFree != null && sample.DiskTotal > 0)
            {
                double free = sample.DiskFree.Value * 100.0 / sample.DiskTotal.Value;
                _statusPanel.Set(StatusField.DiskFree,
                    $"{sample.DiskName} {SystemInfo.Size(sample.DiskFree.Value)} of {SystemInfo.Size(sample.DiskTotal.Value)}",
                    free < 5 ? StatusPanel.Bad : free < 10 ? StatusPanel.Warn : StatusPanel.Good);
            }
            else
                _statusPanel.Clear(StatusField.DiskFree);

            _statusPanel.Set(StatusField.NetworkIn,
                sample.NetworkIn == null ? null : SystemInfo.Size((long)sample.NetworkIn.Value) + "/s");
            _statusPanel.Set(StatusField.NetworkOut,
                sample.NetworkOut == null ? null : SystemInfo.Size((long)sample.NetworkOut.Value) + "/s");
        }

        private void ResetStatusTab()
        {
            ClearServerFigures();
            _statusPanel.Clear(StatusField.Mod);
            ShowLogStatus(false);
            UpdateProcessGroup();
        }
    }
}
