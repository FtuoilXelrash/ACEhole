using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    internal static class PlayerFormat
    {
        public static string Date(DateTime? time)
            => time == null ? "" : time.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        public static string Span(long seconds)
        {
            if (seconds <= 0) return "0m";

            var span = TimeSpan.FromSeconds(seconds);

            if (span.TotalDays >= 1)  return $"{(int)span.TotalDays}d {span.Hours}h";
            if (span.TotalHours >= 1) return $"{span.Hours}h {span.Minutes:00}m";
            if (span.TotalMinutes >= 1) return $"{span.Minutes}m";
            return $"{span.Seconds}s";
        }

        public static void Sync<T>(DataGridView grid, IReadOnlyList<T> items, Func<T, string> key, Func<T, object[]> cells)
        {
            var selected = grid.SelectedRows.Count > 0 && grid.SelectedRows[0].Tag is T chosen ? key(chosen) : null;
            var first = grid.Rows.Count > 0 ? grid.FirstDisplayedScrollingRowIndex : -1;
            var sorted = grid.SortedColumn;
            var direction = grid.SortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending;

            var rows = grid.Rows.Cast<DataGridViewRow>().ToDictionary(r => key((T)r.Tag));
            var wanted = new HashSet<string>();

            foreach (var item in items)
            {
                var id = key(item);
                wanted.Add(id);

                if (rows.TryGetValue(id, out var row))
                {
                    var values = cells(item);
                    for (int i = 0; i < values.Length; i++)
                        if (!Equals(row.Cells[i].Value, values[i])) row.Cells[i].Value = values[i];
                    row.Tag = item;
                }
                else
                {
                    int index = grid.Rows.Add(cells(item));
                    grid.Rows[index].Tag = item;
                    rows[id] = grid.Rows[index];
                }
            }

            foreach (var gone in rows.Where(r => !wanted.Contains(r.Key)).ToList())
                grid.Rows.Remove(gone.Value);

            if (sorted != null) grid.Sort(sorted, direction);

            var match = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => key((T)r.Tag) == selected);

            if (match != null)
            {
                if (!match.Selected)
                {
                    grid.ClearSelection();
                    grid.CurrentCell = match.Cells[0];
                    match.Selected = true;
                }
            }
            else
            {
                grid.CurrentCell = null;
                grid.ClearSelection();
            }

            if (first >= 0 && first < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = first;
        }
    }
}
