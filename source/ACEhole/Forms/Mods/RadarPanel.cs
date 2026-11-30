using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public class RadarPanel : UserControl
    {
        private readonly DataGridView _grid;
        private readonly CheckBox     _sharedOnly;
        private readonly Label        _note;
        private readonly Button       _review;
        private readonly Button       _unreview;
        private readonly ModReviews   _reviews;
        private IReadOnlyList<PatchTarget> _patches;

        public event EventHandler RefreshRequested;
        public event EventHandler ReviewsChanged;

        public RadarPanel(ModReviews reviews)
        {
            _reviews = reviews;
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            var refresh = UiKit.Button("Refresh", (s, e) => RefreshRequested?.Invoke(this, EventArgs.Empty));
            _sharedOnly = new CheckBox { Text = "Only functions patched by more than one mod", AutoSize = true, Checked = true, Margin = new Padding(8, 7, 6, 3) };
            _sharedOnly.CheckedChanged += (s, e) => Fill();
            _note = UiKit.Note("");
            _review = UiKit.Button("Mark Reviewed", (s, e) => SetReviewed(true));
            _unreview = UiKit.Button("Undo Review", (s, e) => SetReviewed(false));

            _grid = UiKit.Grid(("Level", 9), ("Server function", 36), ("Mods", 22), ("What each one does", 45));

            _grid.MultiSelect = true;
            _grid.SelectionChanged += (s, e) => UpdateButtons();

            var help = UiKit.Note("Check: two or more mods share a function and at least one can skip or rewrite it. " +
                                  "Reviewed: you marked it as looked at; it returns to Check if the patches on it change. " +
                                  "Shared: mods only add steps before or after it. Sharing is not proof of a conflict.");
            help.MaximumSize = new Size(1000, 0);

            Controls.Add(_grid);
            Controls.Add(UiKit.Bar(help));
            Controls.Add(UiKit.Bar(refresh, _review, _unreview, _sharedOnly, _note));
            Show(null);
        }

        public void Show(IReadOnlyList<PatchTarget> patches)
        {
            _patches = patches;
            Fill();
        }

        private List<SharedTarget> Selected()
            => _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag).OfType<SharedTarget>().ToList();

        private void UpdateButtons()
        {
            var selected = Selected();
            _review.Enabled = selected.Any(t => t.NeedsCheck);
            _unreview.Enabled = selected.Any(t => t.Reviewed);
        }

        private void SetReviewed(bool reviewed)
        {
            var targets = Selected().Where(t => reviewed ? t.NeedsCheck : t.Reviewed).ToList();
            if (targets.Count == 0) return;

            try
            {
                _reviews.Set(targets, reviewed);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _note.Text = $"The review could not be saved: {ex.Message}";
                return;
            }

            Fill();
            ReviewsChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Fill()
        {
            var keep = Selected().Select(t => t.Target).ToHashSet(StringComparer.Ordinal);
            _grid.Rows.Clear();

            if (_patches == null)
            {
                _note.Text = "Needs the server running with ACEholeMod connected.";
                UpdateButtons();
                return;
            }

            var targets = ModsPanel.SharedTargets(_patches, _reviews);

            foreach (var target in targets.Where(t => !_sharedOnly.Checked || t.Mods.Count > 1))
            {
                var level = target.NeedsCheck ? "⚠ Check" : target.Reviewed ? "✓ Reviewed" : target.Mods.Count > 1 ? "Shared" : "";
                int index = _grid.Rows.Add(level, target.Target, string.Join(", ", target.Mods), target.Detail);
                var row = _grid.Rows[index];
                row.Tag = target;
                foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = cell.Value?.ToString();
                if (target.NeedsCheck || target.Reviewed)
                {
                    var color = target.NeedsCheck ? StatusPanel.Warn : StatusPanel.Good;
                    row.Cells[0].Style.ForeColor = color;
                    row.Cells[0].Style.SelectionForeColor = color;
                }
            }

            _grid.ClearSelection();
            var kept = _grid.Rows.Cast<DataGridViewRow>().Where(r => keep.Contains(((SharedTarget)r.Tag).Target)).ToList();
            if (kept.Count > 0) _grid.CurrentCell = kept[0].Cells[0];
            _grid.ClearSelection();
            foreach (var row in kept) row.Selected = true;
            UpdateButtons();

            var reading = _reviews.Error == null ? "" : $" {_reviews.Error}";
            _note.Text = $"{targets.Count} patched function(s), {targets.Count(t => t.Mods.Count > 1)} shared, " +
                         $"{targets.Count(t => t.NeedsCheck)} to check, {targets.Count(t => t.Reviewed)} reviewed.{reading}";
        }
    }
}
