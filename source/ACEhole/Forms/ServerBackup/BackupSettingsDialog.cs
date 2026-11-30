using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ACEhole
{
    public class BackupSettingsDialog : Form
    {
        private readonly BackupSettings _settings;
        private readonly TextBox        _tool;
        private readonly CheckBox       _retry;
        private readonly NumericUpDown  _count;
        private readonly NumericUpDown  _delay;

        public BackupSettingsDialog(BackupSettings settings)
        {
            _settings = settings;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode       = AutoScaleMode.Dpi;
            Text                = "Backup Settings";
            ClientSize          = new Size(580, 240);
            FormBorderStyle     = FormBorderStyle.FixedDialog;
            MaximizeBox         = false;
            MinimizeBox         = false;
            ShowInTaskbar       = false;
            StartPosition       = FormStartPosition.CenterParent;
            Font                = new Font("Segoe UI", 9f);

            Controls.Add(new Label { Text = "Database dump tool (mysqldump.exe or mariadb-dump.exe)", Location = new Point(16, 14), AutoSize = true });
            _tool = new TextBox { Location = new Point(16, 36), Width = 384, Text = settings.DumpToolPath };
            Controls.Add(_tool);
            Controls.Add(Button("Browse...", 408, 35, 74, (s, e) => Browse()));
            Controls.Add(Button("Find", 488, 35, 74, (s, e) => Find()));
            Controls.Add(new Label { Text = "It comes with your database server, in its bin folder. Find looks where the database service is installed.", Location = new Point(16, 66), AutoSize = true });

            _retry = new CheckBox { Text = "Retry a scheduled backup that fails", Location = new Point(16, 104), AutoSize = true, Checked = settings.RetryFailed };
            Controls.Add(_retry);

            Controls.Add(new Label { Text = "Retries", Location = new Point(34, 138), AutoSize = true });
            _count = Number(150, 136, 1, 10, settings.RetryCount);
            Controls.Add(new Label { Text = "Minutes between", Location = new Point(34, 170), AutoSize = true });
            _delay = Number(150, 168, 1, 240, settings.RetryDelayMinutes);

            _retry.CheckedChanged += (s, e) => _count.Enabled = _delay.Enabled = _retry.Checked;
            _count.Enabled = _delay.Enabled = _retry.Checked;

            var ok = Button("OK", 392, 200, 82, (s, e) => Accept());
            var cancel = Button("Cancel", 482, 200, 82, null);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            ResumeLayout(false);
            PerformLayout();
        }

        private void Accept()
        {
            var tool = _tool.Text.Trim().Trim('"');
            if (tool.Length > 0 && !File.Exists(tool))
            {
                MessageBox.Show(this, "That dump tool file was not found.", "Backup Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _settings.DumpToolPath      = tool;
            _settings.RetryFailed       = _retry.Checked;
            _settings.RetryCount        = (int)_count.Value;
            _settings.RetryDelayMinutes = (int)_delay.Value;
            DialogResult = DialogResult.OK;
        }

        private void Browse()
        {
            using var picker = new OpenFileDialog
            {
                Filter = "Database dump tool (mysqldump.exe, mariadb-dump.exe)|mysqldump.exe;mariadb-dump.exe|Programs (*.exe)|*.exe",
                Title  = "Database Dump Tool"
            };
            if (File.Exists(_tool.Text)) picker.InitialDirectory = Path.GetDirectoryName(_tool.Text);
            if (picker.ShowDialog(this) == DialogResult.OK) _tool.Text = picker.FileName;
        }

        private void Find()
        {
            var tools = DatabaseDump.FindTools();

            if (tools.Count == 0)
            {
                MessageBox.Show(this, "No database service with a dump tool was found. Use Browse to choose it.",
                    "Backup Settings", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (tools.Count == 1)
            {
                _tool.Text = tools[0];
                return;
            }

            if (UiKit.Choose(this, "Database Dump Tool", "More than one was found:", tools.ToArray()) is string chosen)
                _tool.Text = chosen;
        }

        private NumericUpDown Number(int x, int y, int minimum, int maximum, int value)
        {
            var box = new NumericUpDown
            {
                Location = new Point(x, y),
                Width    = 70,
                Minimum  = minimum,
                Maximum  = maximum,
                Value    = Math.Clamp(value, minimum, maximum)
            };
            Controls.Add(box);
            return box;
        }

        private static Button Button(string text, int x, int y, int width, EventHandler click)
        {
            var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 27) };
            if (click != null) button.Click += click;
            return button;
        }
    }
}
