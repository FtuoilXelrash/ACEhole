using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class RadarPanel : UserControl
    {
        private readonly DataGridView _grid;
        private readonly CheckBox     _sharedOnly;
        private readonly Label        _note;
        private IReadOnlyList<PatchTarget> _patches;

        public event EventHandler RefreshRequested;

        public RadarPanel()
        {
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            var refresh = UiKit.Button("Refresh", (s, e) => RefreshRequested?.Invoke(this, EventArgs.Empty));
            _sharedOnly = new CheckBox { Text = "Only functions patched by more than one mod", AutoSize = true, Checked = true, Margin = new Padding(8, 7, 6, 3) };
            _sharedOnly.CheckedChanged += (s, e) => Fill();
            _note = UiKit.Note("");

            _grid = UiKit.Grid(("Level", 9), ("Server function", 36), ("Mods", 22), ("What each one does", 45));

            var help = UiKit.Note("Check: two or more mods share a function and at least one can skip or rewrite it. " +
                                  "Shared: they only add steps before or after it. Sharing is not proof of a conflict.");

            Controls.Add(_grid);
            Controls.Add(UiKit.Bar(help));
            Controls.Add(UiKit.Bar(refresh, _sharedOnly, _note));
            Show(null);
        }

        public void Show(IReadOnlyList<PatchTarget> patches)
        {
            _patches = patches;
            Fill();
        }

        private void Fill()
        {
            _grid.Rows.Clear();

            if (_patches == null)
            {
                _note.Text = "Needs the server running with ACEholeMod connected.";
                return;
            }

            var targets = ModsPanel.SharedTargets(_patches);

            foreach (var target in targets.Where(t => !_sharedOnly.Checked || t.Mods.Count > 1))
            {
                var level = target.NeedsCheck ? "⚠ Check" : target.Mods.Count > 1 ? "Shared" : "";
                int index = _grid.Rows.Add(level, target.Target, string.Join(", ", target.Mods), target.Detail);
                var row = _grid.Rows[index];
                foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = cell.Value?.ToString();
                if (target.NeedsCheck)
                {
                    row.Cells[0].Style.ForeColor = StatusPanel.Warn;
                    row.Cells[0].Style.SelectionForeColor = StatusPanel.Warn;
                }
            }

            _note.Text = $"{targets.Count} patched function(s), {targets.Count(t => t.Mods.Count > 1)} shared, {targets.Count(t => t.NeedsCheck)} to check.";
        }
    }
}
