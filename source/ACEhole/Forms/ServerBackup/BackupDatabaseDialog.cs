using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public class BackupDatabaseDialog : Form
    {
        private readonly Func<CancellationToken, DatabaseCatalog> _read;
        private readonly CancellationTokenSource                  _cancel = new CancellationTokenSource();
        private readonly DataGridView                             _grid;
        private readonly Label                                    _note;
        private readonly Button                                   _refresh;
        private readonly Button                                   _all;
        private readonly Button                                   _none;
        private readonly Button                                   _ok;
        private List<BackupDatabase>                              _selected;
        private bool                                              _loaded;

        public List<BackupDatabase> Selected => _selected;

        public BackupDatabaseDialog(List<BackupDatabase> selected, Func<CancellationToken, DatabaseCatalog> read)
        {
            _read = read;
            _selected = selected.ToList();

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode       = AutoScaleMode.Dpi;
            Text                = "Choose Databases";
            ClientSize          = new Size(500, 420);
            FormBorderStyle     = FormBorderStyle.FixedDialog;
            MaximizeBox         = false;
            MinimizeBox         = false;
            ShowInTaskbar       = false;
            StartPosition       = FormStartPosition.CenterParent;
            Font                = new Font("Segoe UI", 9f);

            _grid = UiKit.Grid();
            _grid.Dock = DockStyle.None;
            _grid.Location = new Point(14, 14);
            _grid.Size = new Size(472, 310);
            _grid.ReadOnly = false;
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "", FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Database", FillWeight = 55, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Used by Config.js for", FillWeight = 35, ReadOnly = true });
            _grid.CellContentClick += (s, e) => _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex > 0) Toggle(_grid.Rows[e.RowIndex]); };
            _grid.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Space || _grid.CurrentRow == null || _grid.CurrentCell.ColumnIndex == 0) return;
                Toggle(_grid.CurrentRow);
                e.Handled = true;
            };

            _note = new Label { Location = new Point(14, 332), Size = new Size(472, 34), AutoEllipsis = true, UseMnemonic = false };

            _all     = Button("Select All", 14, 378, 80, (s, e) => SetAll(true));
            _none    = Button("Clear", 100, 378, 60, (s, e) => SetAll(false));
            _refresh = Button("Refresh", 166, 378, 70, async (s, e) => { Keep(); await LoadAsync(); });
            _ok      = Button("OK", 312, 378, 82, (s, e) => { Keep(); DialogResult = DialogResult.OK; });
            var cancel = Button("Cancel", 404, 378, 82, null);
            cancel.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[] { _grid, _note, _all, _none, _refresh, _ok, cancel });
            CancelButton = cancel;

            ResumeLayout(false);
            PerformLayout();

            Shown += async (s, e) => await LoadAsync();
            FormClosed += (s, e) => _cancel.Cancel();
        }

        public async Task LoadAsync()
        {
            _loaded = false;
            _grid.Rows.Clear();
            _note.Text = "Reading the database list...";
            _all.Enabled = _none.Enabled = _refresh.Enabled = _ok.Enabled = false;

            try
            {
                var token = _cancel.Token;
                var catalog = await Task.Run(() => _read(token), token);
                if (IsDisposed || token.IsCancellationRequested) return;

                Fill(catalog);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is BackupException || ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                if (IsDisposed) return;
                _note.Text = ex.Message;
            }
            finally
            {
                if (!IsDisposed)
                {
                    _refresh.Enabled = true;
                    _all.Enabled = _none.Enabled = _ok.Enabled = _loaded;
                }
            }
        }

        private void Fill(DatabaseCatalog catalog)
        {
            _grid.Rows.Clear();
            var chosen = new HashSet<string>(_selected.Select(d => d.Name), StringComparer.OrdinalIgnoreCase);

            foreach (var database in catalog.Databases)
            {
                int index = _grid.Rows.Add(chosen.Remove(database.Name), database.Name, database.Role);
                _grid.Rows[index].Tag = new BackupDatabase { Name = database.Name, Login = database.Login };
            }

            foreach (var missing in _selected.Where(d => chosen.Contains(d.Name)))
            {
                int index = _grid.Rows.Add(true, missing.Name, "Not found on the server");
                _grid.Rows[index].Tag = missing;
                _grid.Rows[index].Cells[2].Style.ForeColor = StatusPanel.Warn;
                _grid.Rows[index].Cells[2].Style.SelectionForeColor = StatusPanel.Warn;
            }

            _loaded = true;
            _note.Text = catalog.Problems.Count > 0
                ? catalog.Problems[0]
                : $"{catalog.Databases.Count} database(s). The database server's own system databases are not listed.";
        }

        private void Keep()
        {
            if (!_loaded) return;

            _grid.EndEdit();
            _selected = _grid.Rows.Cast<DataGridViewRow>()
                             .Where(r => r.Cells[0].Value is true)
                             .Select(r => (BackupDatabase)r.Tag)
                             .ToList();
        }

        private void Toggle(DataGridViewRow row)
        {
            _grid.EndEdit();
            row.Cells[0].Value = !(row.Cells[0].Value is true);
            _grid.RefreshEdit();
        }

        private void SetAll(bool value)
        {
            _grid.EndEdit();
            foreach (DataGridViewRow row in _grid.Rows) row.Cells[0].Value = value;
            _grid.RefreshEdit();
        }

        private static Button Button(string text, int x, int y, int width, EventHandler click)
        {
            var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 27) };
            if (click != null) button.Click += click;
            return button;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _cancel.Cancel();
            base.Dispose(disposing);
        }
    }
}
