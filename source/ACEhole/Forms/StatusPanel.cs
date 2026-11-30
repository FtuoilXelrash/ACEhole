using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ACEhole
{
    public enum StatusField
    {
        State, World, ServerVersion, Uptime, Mod, LogFile,
        ProcessId, ProcessCpu, ProcessMemory, PrivateMemory, ManagedHeap, Threads,
        ComputerCpu, TotalMemory, AvailableMemory, DiskFree, NetworkIn, NetworkOut,
        PlayersOnline, MaxPlayers, Characters, Accounts,
        GameTime, Landblocks, DatabaseQueue,
        ModsInstalled, ModsRunning, ModsOff, ModsFailed
    }

    public class StatusPanel : UserControl
    {
        public static readonly Color Good = Color.FromArgb(76, 175, 80);
        public static readonly Color Warn = Color.FromArgb(255, 152, 0);
        public static readonly Color Bad  = Color.FromArgb(239, 83, 80);
        public static readonly Color Idle = Color.FromArgb(158, 158, 158);

        private const int RowHeight      = 22;
        private const int LabelWidth     = 125;
        private const int GroupWidth     = 330;
        private const string Unknown     = "--";

        private readonly Dictionary<StatusField, Label> _values = new Dictionary<StatusField, Label>();
        private readonly ToolTip _tips = new ToolTip();

        public event EventHandler RefreshRequested;

        public StatusPanel()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            Font = new Font("Segoe UI", 9f);

            var refresh = new Button { Text = "Refresh", Size = new Size(90, 26), Margin = new Padding(4, 4, 4, 0) };
            refresh.Click += (s, e) => RefreshRequested?.Invoke(this, EventArgs.Empty);

            var note = new Label
            {
                Text     = "World, version, population, managed heap and MOD figures need ACEholeMod.",
                AutoSize = true,
                Margin   = new Padding(12, 9, 4, 0)
            };

            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
            toolbar.Controls.Add(refresh);
            toolbar.Controls.Add(note);

            var columns = new FlowLayoutPanel
            {
                Dock          = DockStyle.Top,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                WrapContents  = true,
                FlowDirection = FlowDirection.LeftToRight
            };

            columns.Controls.Add(Column(
                Group("Server",
                    (StatusField.State, "State"), (StatusField.World, "World"), (StatusField.ServerVersion, "Version"),
                    (StatusField.Uptime, "Uptime"), (StatusField.Mod, "ACEholeMod"), (StatusField.LogFile, "Log File")),
                Group("Server Process",
                    (StatusField.ProcessId, "Process ID"), (StatusField.ProcessCpu, "CPU"),
                    (StatusField.ProcessMemory, "Memory In Use"), (StatusField.PrivateMemory, "Private Memory"),
                    (StatusField.ManagedHeap, "Managed Heap"), (StatusField.Threads, "Threads"))));

            columns.Controls.Add(Column(
                Group("This Computer",
                    (StatusField.ComputerCpu, "CPU"), (StatusField.TotalMemory, "Total Memory"),
                    (StatusField.AvailableMemory, "Available Memory"), (StatusField.DiskFree, "Server Drive Free"),
                    (StatusField.NetworkIn, "Network In"), (StatusField.NetworkOut, "Network Out")),
                Group("World",
                    (StatusField.GameTime, "In-Game Time"), (StatusField.Landblocks, "Loaded Landblocks"),
                    (StatusField.DatabaseQueue, "Database Queue"))));

            columns.Controls.Add(Column(
                Group("Population",
                    (StatusField.PlayersOnline, "Players Online"), (StatusField.MaxPlayers, "Session Limit"),
                    (StatusField.Characters, "Characters"), (StatusField.Accounts, "Accounts")),
                Group("MODs",
                    (StatusField.ModsInstalled, "Installed"), (StatusField.ModsRunning, "Running"),
                    (StatusField.ModsOff, "Off"), (StatusField.ModsFailed, "Failed to Load"))));

            Controls.Add(columns);
            Controls.Add(toolbar);
        }

        public void Set(StatusField field, string text, Color? color = null)
        {
            var label = _values[field];
            var value = string.IsNullOrEmpty(text) ? Unknown : text;
            var shade = value == Unknown ? Idle : color ?? Good;

            if (label.Text != value)
            {
                label.Text = value;
                _tips.SetToolTip(label, value == Unknown ? "" : value);
            }
            if (label.ForeColor != shade) label.ForeColor = shade;
        }

        public string Get(StatusField field) => _values[field].Text;

        public void Clear(params StatusField[] fields)
        {
            foreach (var field in fields) Set(field, Unknown);
        }

        private static Control Column(params Control[] groups)
        {
            var column = new FlowLayoutPanel
            {
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false,
                Margin        = new Padding(0)
            };
            column.Controls.AddRange(groups);
            return column;
        }

        private GroupBox Group(string title, params (StatusField Field, string Caption)[] rows)
        {
            var box = new GroupBox
            {
                Text   = title,
                Size   = new Size(GroupWidth, rows.Length * RowHeight + 28),
                Margin = new Padding(4)
            };

            int y = 20;
            foreach (var (field, caption) in rows)
            {
                box.Controls.Add(new Label { Text = caption + ":", Location = new Point(8, y), Size = new Size(LabelWidth, 18) });

                var value = new Label
                {
                    Name         = field + "StatusValue",
                    Text         = Unknown,
                    Location     = new Point(8 + LabelWidth, y),
                    Size         = new Size(GroupWidth - LabelWidth - 16, 18),
                    AutoEllipsis = true,
                    ForeColor    = Idle
                };
                _values[field] = value;
                box.Controls.Add(value);
                y += RowHeight;
            }
            return box;
        }
    }
}
