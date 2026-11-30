using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class RestartScheduleDialog : Form
    {
        private static readonly DayOfWeek[] WeekOrder =
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
            DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
        };

        private readonly RestartSchedule _schedule;
        private readonly CheckBox        _enabled;
        private readonly List<CheckBox>  _days = new List<CheckBox>();
        private readonly TextBox         _time;
        private readonly NumericUpDown   _warn;
        private readonly TextBox         _message;

        public RestartScheduleDialog(RestartSchedule schedule)
        {
            _schedule = schedule;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode       = AutoScaleMode.Dpi;
            Text                = "Scheduled Restart";
            ClientSize          = new Size(580, 250);
            FormBorderStyle     = FormBorderStyle.FixedDialog;
            MaximizeBox         = false;
            MinimizeBox         = false;
            ShowInTaskbar       = false;
            StartPosition       = FormStartPosition.CenterParent;
            Font                = new Font("Segoe UI", 9f);

            _enabled = new CheckBox { Text = "Enabled", Location = new Point(160, 14), AutoSize = true, Checked = schedule.Enabled };
            Controls.Add(_enabled);

            Label("Days", 16, 48);
            for (int i = 0; i < WeekOrder.Length; i++)
            {
                var box = new CheckBox
                {
                    Text     = WeekOrder[i].ToString().Substring(0, 3),
                    Location = new Point(160 + i * 58, 46),
                    AutoSize = true,
                    Checked  = schedule.Days.Contains(WeekOrder[i]),
                    Tag      = WeekOrder[i]
                };
                _days.Add(box);
                Controls.Add(box);
            }

            Label("Restart at (24 hour)", 16, 82);
            _time = new TextBox { Location = new Point(160, 80), Width = 70, Text = schedule.TimeOfDay };
            Controls.Add(_time);

            Label("Warn players (minutes)", 16, 116);
            _warn = new NumericUpDown { Location = new Point(160, 114), Width = 70, Minimum = 0, Maximum = 120, Value = Math.Clamp(schedule.WarnMinutes, 0, 120) };
            Controls.Add(_warn);

            Label("Message (optional)", 16, 150);
            _message = new TextBox { Location = new Point(160, 148), Width = 400, MaxLength = 200, Text = schedule.Message };
            Controls.Add(_message);

            var ok = new Button { Text = "OK", Location = new Point(392, 206), Size = new Size(82, 28) };
            var cancel = new Button { Text = "Cancel", Location = new Point(478, 206), Size = new Size(82, 28), DialogResult = DialogResult.Cancel };
            ok.Click += (s, e) => Accept();
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            ResumeLayout(false);
            PerformLayout();
        }

        private void Accept()
        {
            var edited = new RestartSchedule
            {
                Days      = _days.Where(d => d.Checked).Select(d => (DayOfWeek)d.Tag).ToList(),
                TimeOfDay = _time.Text.Trim()
            };

            var problem = RestartScheduler.Validate(edited);
            if (problem != null)
            {
                MessageBox.Show(this, problem, "Scheduled Restart", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _schedule.Enabled     = _enabled.Checked;
            _schedule.Days        = edited.Days;
            _schedule.TimeOfDay   = edited.TimeOfDay;
            _schedule.WarnMinutes = (int)_warn.Value;
            _schedule.Message     = _message.Text.Trim();
            RestartScheduler.SkipPassed(_schedule, DateTime.Now);
            DialogResult = DialogResult.OK;
        }

        private void Label(string text, int x, int y)
            => Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true });
    }
}
