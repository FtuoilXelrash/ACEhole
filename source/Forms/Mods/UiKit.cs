using System.Drawing;
using System.Windows.Forms;

namespace ACEhole
{
    internal static class UiKit
    {
        public static Button Button(string text, System.EventHandler click)
        {
            var button = new Button
            {
                Text         = text,
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize  = new Size(78, 26),
                Margin       = new Padding(3)
            };
            button.Click += click;
            return button;
        }

        public static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel
            {
                Dock         = DockStyle.Top,
                AutoSize     = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Padding      = new Padding(2)
            };
            bar.Controls.AddRange(controls);
            return bar;
        }

        public static Label Note(string text)
            => new Label { Text = text, AutoSize = true, Margin = new Padding(8, 8, 4, 4) };

        public static DataGridView Grid(params (string Title, float Weight)[] columns)
        {
            var grid = new DataGridView
            {
                Dock                        = DockStyle.Fill,
                AllowUserToAddRows          = false,
                AllowUserToDeleteRows       = false,
                AllowUserToResizeRows       = false,
                RowHeadersVisible           = false,
                MultiSelect                 = false,
                ReadOnly                    = true,
                SelectionMode               = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode         = DataGridViewAutoSizeColumnsMode.Fill,
                BorderStyle                 = BorderStyle.None,
                CellBorderStyle             = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle    = DataGridViewHeaderBorderStyle.Single,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight         = 26,
                EnableHeadersVisualStyles   = false
            };

            foreach (var (title, weight) in columns)
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = title,
                    FillWeight = weight,
                    SortMode   = DataGridViewColumnSortMode.Automatic
                });

            return grid;
        }

        public static string Ask(IWin32Window owner, string title, string prompt)
        {
            using var dialog = Dialog(title, 380, 130);
            var label = new Label { Text = prompt, Location = new Point(16, 14), AutoSize = true };
            var box = new TextBox { Location = new Point(16, 40), Width = 346, MaxLength = 60 };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(196, 84), Size = new Size(80, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(282, 84), Size = new Size(80, 28) };
            dialog.Controls.AddRange(new Control[] { label, box, ok, cancel });
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;

            return Show(dialog, owner) == DialogResult.OK ? box.Text.Trim() : null;
        }

        public static object Choose(IWin32Window owner, string title, string prompt, object[] items)
        {
            using var dialog = Dialog(title, 420, 260);
            var label = new Label { Text = prompt, Location = new Point(16, 14), AutoSize = true };
            var list = new ListBox { Location = new Point(16, 40), Size = new Size(386, 160), IntegralHeight = false };
            list.Items.AddRange(items);
            if (items.Length > 0) list.SelectedIndex = 0;
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(236, 214), Size = new Size(80, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(322, 214), Size = new Size(80, 28) };
            dialog.Controls.AddRange(new Control[] { label, list, ok, cancel });
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;

            return Show(dialog, owner) == DialogResult.OK ? list.SelectedItem : null;
        }

        private static Form Dialog(string title, int width, int height)
            => new Form
            {
                Text            = title,
                ClientSize      = new Size(width, height),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox     = false,
                MinimizeBox     = false,
                ShowInTaskbar   = false,
                StartPosition   = FormStartPosition.CenterParent,
                Font            = new Font("Segoe UI", 9f)
            };

        private static DialogResult Show(Form dialog, IWin32Window owner)
        {
            var parent = (owner as Control)?.FindForm();
            if (parent != null) ThemeManager.ApplyTheme(dialog, parent.BackColor.GetBrightness() < 0.5f);
            return dialog.ShowDialog(owner);
        }
    }
}
