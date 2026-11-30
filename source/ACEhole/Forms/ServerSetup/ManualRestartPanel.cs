using System;
using System.Drawing;
using System.Windows.Forms;

namespace ACEhole
{
    public class ManualRestartPanel : UserControl
    {
        private readonly Func<ProcessManager> _server;
        private readonly Func<ServerSettings> _settings;
        private readonly Func<bool>           _held;
        private readonly NumericUpDown        _minutes;
        private readonly TextBox              _message;
        private readonly Button               _start;
        private readonly Button               _now;
        private readonly Button               _cancel;
        private readonly Label                _state;
        private readonly Timer                _timer;
        private bool                          _loaded;

        public ManualRestartPanel(Func<ProcessManager> server, Func<ServerSettings> settings, Func<bool> held)
        {
            _server = server;
            _settings = settings;
            _held = held;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode       = AutoScaleMode.Dpi;
            Dock                = DockStyle.Fill;
            Font                = new Font("Segoe UI", 9f);

            Controls.Add(new Label { Text = "Warn players for (minutes)", Location = new Point(16, 20), AutoSize = true });
            _minutes = new NumericUpDown { Location = new Point(200, 18), Width = 70, Minimum = 0, Maximum = 120, Value = 5 };
            Controls.Add(_minutes);

            Controls.Add(new Label { Text = "Message to players (optional)", Location = new Point(16, 54), AutoSize = true });
            _message = new TextBox { Location = new Point(200, 52), Width = 420, MaxLength = 200 };
            Controls.Add(_message);

            _start  = Button("Restart",        200, 90, 120, (s, e) => Start());
            _now    = Button("Restart Now",    328, 90, 110, (s, e) => Now());
            _cancel = Button("Cancel Restart", 446, 90, 120, (s, e) => Cancel());

            _state = new Label
            {
                Name     = "restartStateStatus",
                Location = new Point(16, 136),
                AutoSize = true,
                Font     = new Font("Segoe UI", 11f, FontStyle.Bold)
            };
            Controls.Add(_state);

            Controls.Add(new Label
            {
                Text = "Restart asks ACE to shut down after the warning time, so players see ACE's own countdown, then ACEhole starts the\r\n" +
                       "server again. With 0 minutes it shuts down straight away. Restart Now ends a running countdown and restarts at once.\r\n" +
                       "Cancel Restart works until the countdown ends.",
                Location = new Point(16, 176),
                AutoSize = true
            });

            ResumeLayout(false);

            _timer = new Timer { Interval = 1000 };
            _timer.Tick += (s, e) => { if (Visible) UpdateState(); };
            _timer.Start();
            UpdateState();
        }

        public void Remember()
        {
            if (!_loaded) return;

            _settings().RestartWarningMinutes = (int)_minutes.Value;
            _settings().RestartMessage = _message.Text.Trim();
        }

        public void UpdateState()
        {
            if (IsDisposed) return;

            if (!_loaded && _settings() != null)
            {
                _minutes.Value = Math.Clamp(_settings().RestartWarningMinutes, 0, 120);
                _message.Text = _settings().RestartMessage ?? "";
                _loaded = true;
            }

            var server = _server();
            bool running = server != null && server.IsRunning && server.State == ServerState.Running;
            bool pending = server != null && server.RestartPending;
            bool counting = server != null && server.ShutdownCounting;
            bool held = _held();

            bool ready = running && server.ServerReady;
            _start.Enabled = ready && !counting && !held;
            _now.Enabled = running && !held;
            _cancel.Enabled = running && pending && (server.CountdownDue ?? DateTime.MinValue) > DateTime.Now.AddSeconds(1);
            _minutes.Enabled = _message.Enabled = !counting;

            string text;
            Color color = Color.Empty;

            if (counting)
            {
                var what = pending ? "Restart" : "Shutdown";
                var left = server.CountdownDue - DateTime.Now;
                text = left == null ? $"{what} counting down"
                    : left.Value.TotalSeconds > 0 ? $"{what} in {ProcessManager.Describe((int)Math.Ceiling(left.Value.TotalSeconds))}"
                    : "Shutting down...";
                color = StatusPanel.Warn;
            }
            else if (server != null && server.State == ServerState.Restarting) text = "Restarting...";
            else if (server != null && server.State == ServerState.Stopping) text = "Stopping...";
            else if (held) text = "Waiting for a backup.";
            else if (running) text = ready ? "No restart is counting down." : "The server is still starting.";
            else text = "The server is not running.";

            _state.Text = text;
            if (color != Color.Empty) _state.ForeColor = color;
            else _state.ForeColor = ForeColor;
        }

        private void Start()
        {
            var minutes = (int)_minutes.Value;
            var when = minutes == 0 ? "now" : $"in {ProcessManager.Describe(minutes * 60)}";

            if (MessageBox.Show(this, $"Restart the ACE server {when}?", "Restart Server",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            Remember();
            Report(_server().BeginCountdownRestart(minutes * 60, _message.Text));
        }

        private void Now()
        {
            if (MessageBox.Show(this, "Restart the ACE server at once?", "Restart Server",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            var server = _server();
            if (server.IsRunning) _ = server.RestartServerAsync();
            UpdateState();
        }

        private void Cancel() => Report(_server().CancelCountdownRestart());

        private void Report(string problem)
        {
            if (problem != null)
                MessageBox.Show(this, problem, "Restart Server", MessageBoxButtons.OK, MessageBoxIcon.Information);

            UpdateState();
        }

        private Button Button(string text, int x, int y, int width, EventHandler click)
        {
            var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 28), Enabled = false };
            button.Click += click;
            Controls.Add(button);
            return button;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
