using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class PlayersPanel
    {
        private TabPage      _searchPage;
        private DataGridView _found;
        private TextBox      _searchText;
        private Label        _searchNote;
        private string       _searched;
        private Button       _searchBan;
        private Button       _searchMute;
        private Button       _searchMessage;
        private Button       _searchKick;

        private TabPage BuildSearchTab()
        {
            _searchText = new TextBox { Width = 200, MaxLength = 60, Margin = new Padding(3, 6, 3, 3), PlaceholderText = "Character, account or IP" };
            _searchText.KeyDown += async (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;

                e.SuppressKeyPress = true;
                await StartSearchAsync();
            };
            _searchNote = UiKit.Note("");

            _found = UiKit.Grid(("Name", 24), ("Level", 9), ("Account", 20), ("IP Address", 19), ("State", 12));
            _found.SelectionChanged += (s, e) => { if (!_filling) ShowSelection(); };

            var controls = new List<Control> { _searchText, UiKit.Button("Search", async (s, e) => await StartSearchAsync()) };
            controls.AddRange(SearchButtons());
            controls.Add(_searchNote);

            _searchPage = new TabPage { Text = "Search" };
            _searchPage.Controls.Add(_found);
            _searchPage.Controls.Add(UiKit.Bar(controls.ToArray()));
            return _searchPage;
        }

        private IEnumerable<Control> SearchButtons()
        {
            yield return _searchMessage = UiKit.Button("Message...", async (s, e) => await MessageSelectedAsync(_found));
            yield return _searchMute = UiKit.Button("Mute...", async (s, e) => await MuteSelectedAsync(_found));
            yield return _searchKick = UiKit.Button("Kick...", async (s, e) => await KickSelectedAsync(_found));
            yield return _searchBan = UiKit.Button("Ban...", async (s, e) => await BanSelectedAsync(_found));
        }

        private async Task StartSearchAsync()
        {
            if (!Live) return;

            _searched = _searchText.Text.Trim();
            _searchNote.Text = "Searching...";
            await RefreshAsync();
        }

        private async Task SearchAsync(string text)
        {
            var result = await ReadAsync<PlayerSearch>("search", null, _searchNote, text);
            if (result == null || !Live || text != _searched) return;

            Fill(_found, result.Players, p => p.Id.ToString(),
                p => new object[] { p.Name, p.Level, p.Account, p.Address, p.Online ? "Online" : "Offline" });

            _searchNote.Text = result.Found == 0 ? "No characters found."
                : result.Found > result.Players.Count ? $"Showing {result.Players.Count} of {result.Found:N0}. Type more to narrow it."
                : $"{result.Found:N0} found";
        }
    }
}
