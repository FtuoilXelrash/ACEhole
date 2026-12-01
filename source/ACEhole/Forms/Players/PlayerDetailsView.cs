using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class PlayerDetailsView : UserControl
    {
        private readonly Label        _title;
        private readonly TabControl   _tabs;
        private readonly DataGridView _fields;
        private readonly DataGridView _characters;

        public PlayerDetailsView()
        {
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            _title = new Label
            {
                Dock        = DockStyle.Top,
                Height      = 30,
                Font        = new Font("Segoe UI", 12f, FontStyle.Bold),
                TextAlign   = ContentAlignment.MiddleLeft,
                Padding     = new Padding(4, 0, 0, 0),
                UseMnemonic = false
            };

            _fields = UiKit.Grid(("Detail", 34), ("Value", 66));
            foreach (DataGridViewColumn column in _fields.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _fields.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;

            _characters = UiKit.Grid(("Character", 40), ("Level", 15), ("State", 20), ("Last Login", 30));
            _characters.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && _characters.Rows[e.RowIndex].Tag is CharacterInfo character && !character.Deleted)
                    CharacterChosen?.Invoke(character.Name);
            };

            _tabs = new TabControl { Dock = DockStyle.Fill };
            _tabs.TabPages.Add(Page("Details", _fields));
            _tabs.TabPages.Add(BuildAllegianceTab());
            _tabs.TabPages.Add(Page("Account Characters", _characters));
            _tabs.SelectedIndexChanged += (s, e) => { if (AllegianceVisible) AllegianceWanted?.Invoke(this, System.EventArgs.Empty); };

            Controls.Add(_tabs);
            Controls.Add(_title);

            Clear("Select a player.");
        }

        public event System.Action<string> CharacterChosen;

        private static TabPage Page(string title, Control content)
        {
            var page = new TabPage { Text = title };
            page.Controls.Add(content);
            return page;
        }

        public void Clear(string message)
        {
            _title.Text = message;
            _fields.Rows.Clear();
            _characters.Rows.Clear();
            ClearAllegiance("");
        }

        public void ShowPlayer(PlayerDetails details)
        {
            var player = details.Player;
            var fields = new List<(string, string)>
            {
                ("Character",  player.Name),
                ("Status",     player.Online ? $"Online for {PlayerFormat.Span(player.OnlineSeconds)}" : "Offline"),
                ("Level",      player.Level.ToString()),
                ("Race",       $"{player.Gender} {player.Race}".Trim()),
                ("Location",   player.Location),
                ("PK Status",  player.PlayerKiller),
                ("Allegiance", player.Allegiance),
                ("Rank",       player.Rank?.ToString() ?? ""),
                ("Muted",      player.Muted ? $"Yes, {PlayerFormat.Span(player.MuteSeconds)} of play left" : "No"),
                ("IP Address", player.Address)
            };

            AddAccount(fields, details.Account);
            Show(player.Name, fields, details.Characters);
        }

        public void ShowAccount(AccountDetails details)
        {
            ClearAllegiance("Select a character to see its allegiance.");

            var fields = new List<(string, string)>();

            AddAccount(fields, details.Account);
            Show(details.Account?.Name ?? "", fields, details.Characters);
        }

        private static void AddAccount(List<(string, string)> fields, AccountInfo account)
        {
            if (account == null) return;

            fields.Add(("Account",      account.Name));
            fields.Add(("Account ID",   account.Id.ToString()));
            fields.Add(("Access Level", account.Access));
            fields.Add(("Created",      PlayerFormat.Date(account.Created)));
            fields.Add(("Last Login",   PlayerFormat.Date(account.LastLogin)));
            fields.Add(("Last IP",      account.LastAddress));
            fields.Add(("Logins",       account.Logins.ToString("N0")));
            fields.Add(("Banned",       account.Banned ? $"Yes, until {PlayerFormat.Date(account.BanUntil)}" : "No"));

            if (!account.Banned) return;

            fields.Add(("Banned On",  PlayerFormat.Date(account.BannedOn)));
            fields.Add(("Banned By",  account.BannedBy));
            fields.Add(("Ban Reason", account.BanReason));
        }

        private void Show(string title, List<(string Name, string Value)> fields, List<CharacterInfo> characters)
        {
            var field = _fields.CurrentCell?.RowIndex ?? -1;

            _title.Text = title;
            _fields.Rows.Clear();

            foreach (var (name, value) in fields)
                _fields.Rows.Add(name, value);

            if (field >= 0 && field < _fields.Rows.Count) _fields.CurrentCell = _fields.Rows[field].Cells[1];
            else _fields.ClearSelection();

            PlayerFormat.Sync(_characters, characters ?? new List<CharacterInfo>(), c => c.Id.ToString(),
                c => new object[]
                {
                    c.Name,
                    c.Level,
                    c.Deleted ? "Deleted" : c.Online ? "Online" : "Offline",
                    PlayerFormat.Date(c.LastLogin)
                });
        }
    }
}
