using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    internal static class PlayerDialogs
    {
        private const int MinutesPerDay = 24 * 60;

        public static readonly (string Text, int Minutes)[] BanLengths =
        {
            ("1 hour", 60), ("1 day", MinutesPerDay), ("3 days", 3 * MinutesPerDay), ("7 days", 7 * MinutesPerDay),
            ("30 days", 30 * MinutesPerDay), ("Permanent (100 years)", 100 * 365 * MinutesPerDay)
        };

        public static readonly (string Text, int Minutes)[] MuteLengths =
        {
            ("5 minutes", 5), ("30 minutes", 30), ("1 hour", 60), ("1 day", MinutesPerDay), ("7 days", 7 * MinutesPerDay)
        };

        public static (int Minutes, string Reason)? Length(IWin32Window owner, string title, string prompt, string button,
            (string Text, int Minutes)[] lengths, int selected, bool askReason, string reason = "")
        {
            using var dialog = UiKit.Dialog(title, 420, askReason ? 250 : 180);

            var label = new Label { Text = prompt, Location = new Point(16, 14), MaximumSize = new Size(388, 0), AutoSize = true, UseMnemonic = false };
            var lengthLabel = new Label { Text = "Length", Location = new Point(16, 62), AutoSize = true };
            var choice = new ComboBox { Location = new Point(110, 58), Width = 294, DropDownStyle = ComboBoxStyle.DropDownList };
            choice.Items.AddRange(lengths.Select(l => (object)l.Text).ToArray());
            choice.Items.Add("Custom");

            var days = Number(110, 94, 36500);
            var hours = Number(214, 94, 23);
            var minutes = Number(318, 94, 59);
            var units = new[]
            {
                Unit("days", 164), Unit("hours", 268), Unit("min", 372)
            };

            choice.SelectedIndexChanged += (s, e) =>
            {
                var custom = choice.SelectedIndex == lengths.Length;
                days.Enabled = hours.Enabled = minutes.Enabled = custom;
            };
            choice.SelectedIndex = selected;

            var reasonLabel = new Label { Text = "Reason", Location = new Point(16, 132), AutoSize = true, Visible = askReason };
            var reasonBox = new TextBox { Location = new Point(110, 128), Width = 294, Height = 60, Multiline = true, MaxLength = 200, Text = reason, Visible = askReason };

            var bottom = askReason ? 208 : 138;
            var ok = new Button { Text = button, Location = new Point(238, bottom), Size = new Size(80, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(324, bottom), Size = new Size(80, 28) };

            int Chosen() => choice.SelectedIndex < lengths.Length
                ? lengths[choice.SelectedIndex].Minutes
                : (int)days.Value * MinutesPerDay + (int)hours.Value * 60 + (int)minutes.Value;

            ok.Click += (s, e) =>
            {
                if (Chosen() > 0) dialog.DialogResult = DialogResult.OK;
                else MessageBox.Show(dialog, "Choose a length longer than zero.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            dialog.Controls.AddRange(new Control[] { label, lengthLabel, choice, days, hours, minutes, reasonLabel, reasonBox, ok, cancel });
            dialog.Controls.AddRange(units);
            dialog.CancelButton = cancel;

            if (UiKit.Show(dialog, owner) != DialogResult.OK) return null;

            return (Chosen(), reasonBox.Text.Replace("\r", " ").Replace("\n", " ").Trim());
        }

        public static string Text(IWin32Window owner, string title, string prompt, string button, int maxLength, bool required)
        {
            using var dialog = UiKit.Dialog(title, 420, 190);

            var label = new Label { Text = prompt, Location = new Point(16, 14), MaximumSize = new Size(388, 0), AutoSize = true, UseMnemonic = false };
            var box = new TextBox { Location = new Point(16, 58), Size = new Size(388, 72), Multiline = true, MaxLength = maxLength };
            var ok = new Button { Text = button, Location = new Point(238, 146), Size = new Size(80, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(324, 146), Size = new Size(80, 28) };

            string Value() => box.Text.Replace("\r", " ").Replace("\n", " ").Trim();

            ok.Click += (s, e) =>
            {
                if (!required || Value().Length > 0) dialog.DialogResult = DialogResult.OK;
                else box.Focus();
            };

            dialog.Controls.AddRange(new Control[] { label, box, ok, cancel });
            dialog.CancelButton = cancel;

            return UiKit.Show(dialog, owner) == DialogResult.OK ? Value() : null;
        }

        private static NumericUpDown Number(int x, int y, int maximum)
            => new NumericUpDown { Location = new Point(x, y), Width = 50, Maximum = maximum };

        private static Label Unit(string text, int x)
            => new Label { Text = text, Location = new Point(x, 97), AutoSize = true };
    }
}
