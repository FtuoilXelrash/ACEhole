using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public partial class PlayersPanel : UserControl
    {
        private const int RefreshMs      = 5000;
        private const int SlowListEvery  = 6;
        private const int DetailsWidth   = 400;

        private readonly IPlayersHost      _host;
        private readonly SplitContainer    _split;
        private readonly TabControl        _lists;
        private readonly PlayerDetailsView _details;
        private readonly CheckBox          _allow;
        private readonly Label             _state;
        private readonly Timer             _timer;

        private TabPage      _onlinePage;
        private DataGridView _online;
        private Label        _onlineNote;
        private bool         _refreshing;
        private bool         _sized;
        private bool         _refreshAgain;
        private bool         _filling;
        private int          _ticks;
        private Button       _onlineBan;
        private Button       _onlineMute;
        private Button       _onlineMessage;
        private Button       _onlineKick;
        private int          _detailsRequest;

        private (string Action, string Name) _subject;

        public PlayersPanel(IPlayersHost host)
        {
            _host = host;
            Dock = DockStyle.Fill;
            Font = new Font("Segoe UI", 9f);

            _allow = new CheckBox { Text = "Allow actions", AutoSize = true, Checked = host.AllowActions, Margin = new Padding(6, 7, 12, 3) };
            _allow.CheckedChanged += (s, e) =>
            {
                _host.AllowActions = _allow.Checked;
                UpdateButtons();
            };
            _state = new Label { Name = "playersStateStatus", AutoSize = true, Margin = new Padding(4, 8, 4, 4), UseMnemonic = false };

            var toolbar = UiKit.Bar(_allow, _state);

            _lists = new TabControl { Dock = DockStyle.Fill };
            _lists.TabPages.Add(BuildOnlineTab());
            _lists.TabPages.Add(BuildSearchTab());
            _lists.TabPages.Add(BuildBansTab());
            _lists.TabPages.Add(BuildMutesTab());
            _lists.SelectedIndexChanged += async (s, e) =>
            {
                ShowSelection();
                await RefreshAsync();
            };

            _details = new PlayerDetailsView();
            _details.CharacterChosen += async name => await ShowDetailsAsync("player", name);
            _details.AllegianceWanted += async (s, e) => await LoadAllegianceAsync();

            _split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1070, 480), SplitterWidth = 6 };
            _split.Panel1.Controls.Add(_lists);
            _split.Panel2.Controls.Add(_details);
            _split.SplitterDistance = 670;
            _split.FixedPanel = FixedPanel.Panel2;
            _split.SizeChanged += (s, e) => SizeDetails();

            Controls.Add(_split);
            Controls.Add(toolbar);

            _timer = new Timer { Interval = RefreshMs };
            _timer.Tick += async (s, e) =>
            {
                var slow = _lists.SelectedTab != _onlinePage && _lists.SelectedTab != _searchPage;
                if (slow && ++_ticks % SlowListEvery != 0) return;
                if (Visible && IsShowing()) await RefreshAsync();
            };
            _timer.Start();

            Disposed += (s, e) => _timer.Dispose();

            UpdateState();
        }

        private bool Live => _host.ServerRunning && _host.ModConnected;

        private void SizeDetails()
        {
            var details = DetailsWidth * DeviceDpi / 96;
            if (_sized || _split.Width < details * 2) return;

            _sized = true;
            _split.SplitterDistance = _split.Width - details - _split.SplitterWidth;
        }

        private bool CanAct => Live && _host.AllowActions;

        private bool IsShowing()
        {
            for (Control control = this; control != null; control = control.Parent)
                if (control is TabPage page && page.Parent is TabControl tabs && tabs.SelectedTab != page) return false;

            return true;
        }

        private TabPage BuildOnlineTab()
        {
            _onlineNote = UiKit.Note("");
            _online = UiKit.Grid(("Name", 22), ("Level", 9), ("Account", 17), ("IP Address", 17), ("Location", 27), ("Online", 11));
            _online.SelectionChanged += (s, e) => { if (!_filling) ShowSelection(); };
            _online.CellFormatting += (s, e) =>
            {
                if (!(e.Value is TimeSpan time)) return;

                e.Value = PlayerFormat.Span((long)time.TotalSeconds);
                e.FormattingApplied = true;
            };

            var bar = UiKit.Bar(OnlineButtons().Concat(new Control[] { _onlineNote }).ToArray());

            _onlinePage = new TabPage { Text = "Online" };
            _onlinePage.Controls.Add(_online);
            _onlinePage.Controls.Add(bar);
            return _onlinePage;
        }

        private IEnumerable<Control> OnlineButtons()
        {
            yield return UiKit.Button("Refresh", async (s, e) => await RefreshAsync());
            yield return _onlineMessage = UiKit.Button("Message...", async (s, e) => await MessageSelectedAsync(_online));
            yield return _onlineMute = UiKit.Button("Mute...", async (s, e) => await MuteSelectedAsync(_online));
            yield return _onlineKick = UiKit.Button("Kick...", async (s, e) => await KickSelectedAsync(_online));
            yield return _onlineBan = UiKit.Button("Ban...", async (s, e) => await BanSelectedAsync(_online));
        }

        private async Task BanSelectedAsync(DataGridView grid)
        {
            if (Selected<PlayerInfo>(grid) is PlayerInfo player)
                await BanAsync(player.Account, "", player.Access);
        }

        private static T Selected<T>(DataGridView grid) where T : class
            => grid != null && grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].Tag as T : null;

        private DataGridView CurrentPlayers
            => _lists.SelectedTab == _onlinePage ? _online
             : _lists.SelectedTab == _searchPage ? _found
             : _lists.SelectedTab == _mutesPage ? _mutes
             : null;

        public void UpdateState()
        {
            _state.Text = Live ? ""
                : !_host.ServerRunning ? "The server is not running."
                : "ACEholeMod is needed for player lists. It is not connected.";

            if (!Live)
            {
                _filling = true;
                ClearLists();
                _filling = false;
                _subject = default;
                _details.Clear("Select a player.");
            }

            UpdateButtons();
        }

        private void ClearLists()
        {
            _online.Rows.Clear();
            _onlineNote.Text = "";
            _onlinePage.Text = "Online";
            _found.Rows.Clear();
            _searchNote.Text = "";
            _bans.Rows.Clear();
            _bansNote.Text = "";
            _bansPage.Text = "Banned";
            _mutes.Rows.Clear();
            _mutesNote.Text = "";
            _mutesPage.Text = "Muted";
        }

        private void UpdateButtons()
        {
            var ready = CanAct && !_acting;

            _onlineBan.Enabled = ready && !string.IsNullOrEmpty(Selected<PlayerInfo>(_online)?.Account);
            _searchBan.Enabled = ready && !string.IsNullOrEmpty(Selected<PlayerInfo>(_found)?.Account);
            _addBan.Enabled    = ready;
            _changeBan.Enabled = ready && Selected<AccountInfo>(_bans) != null;
            _unban.Enabled     = _changeBan.Enabled;

            _onlineMute.Enabled = ready && Selected<PlayerInfo>(_online) != null;
            _searchMute.Enabled = ready && Selected<PlayerInfo>(_found) != null;
            _addMute.Enabled    = ready;
            _changeMute.Enabled = ready && Selected<PlayerInfo>(_mutes) != null;
            _unmute.Enabled     = _changeMute.Enabled;

            _onlineMessage.Enabled = ready && Selected<PlayerInfo>(_online) != null;
            _onlineKick.Enabled    = _onlineMessage.Enabled;
            _searchMessage.Enabled = ready && Selected<PlayerInfo>(_found)?.Online == true;
            _searchKick.Enabled    = _searchMessage.Enabled;
        }

        public async Task RefreshAsync()
        {
            if (_refreshing) { _refreshAgain = true; return; }
            _refreshing = true;

            try
            {
                do
                {
                    _refreshAgain = false;
                    UpdateState();

                    if (!Live) return;

                    await RefreshListAsync();

                    if (IsDisposed) return;

                    UpdateButtons();

                    if (_subject.Name != null) await LoadDetailsAsync(_subject);
                }
                while (_refreshAgain);
            }
            finally
            {
                _refreshing = false;
            }
        }

        private async Task RefreshListAsync()
        {
            if (_lists.SelectedTab == _onlinePage) await RefreshOnlineAsync();
            else if (_lists.SelectedTab == _searchPage && _searched != null) await SearchAsync(_searched);
            else if (_lists.SelectedTab == _bansPage) await RefreshBansAsync();
            else if (_lists.SelectedTab == _mutesPage) await RefreshMutesAsync();
        }

        private async Task RefreshOnlineAsync()
        {
            var players = await ReadAsync<List<PlayerInfo>>("players", null, _onlineNote);
            if (players == null || !Live) return;

            Fill(_online, players, p => p.Id.ToString(),
                p => new object[] { p.Name, p.Level, p.Account, p.Address, p.Location, TimeSpan.FromSeconds(p.OnlineSeconds) });

            _onlinePage.Text = $"Online ({players.Count})";
            _onlineNote.Text = players.Count == 0 ? "No one is online." : "";
        }

        private void Fill<T>(DataGridView grid, IReadOnlyList<T> items, Func<T, string> key, Func<T, object[]> cells)
        {
            _filling = true;
            try
            {
                PlayerFormat.Sync(grid, items, key, cells);
            }
            finally
            {
                _filling = false;
            }

        }

        private async Task<T> ReadAsync<T>(string action, string name, Label note, string text = null) where T : class
        {
            var reply = await _host.RequestAsync(action, name, text);

            if (reply.Ok && reply.Data != null && reply.Data.Type != JTokenType.Null)
                return reply.Data.ToObject<T>();

            if (note != null && !IsDisposed) note.Text = reply.Error ?? "Nothing was returned.";
            return null;
        }

        private async void ShowSelection()
        {
            UpdateButtons();

            if (Selected<PlayerInfo>(CurrentPlayers) is PlayerInfo player)
                await ShowDetailsAsync("player", player.Name);
            else if (_lists.SelectedTab == _bansPage && Selected<AccountInfo>(_bans) is AccountInfo account)
                await ShowDetailsAsync("account", account.Name);
        }

        private async Task ShowDetailsAsync(string action, string name)
        {
            if (_subject == (action, name)) return;

            _subject = (action, name);
            _details.Clear(name);

            await LoadDetailsAsync(_subject);

            if (_details.AllegianceVisible) await LoadAllegianceAsync();
        }

        private async Task LoadAllegianceAsync()
        {
            var subject = _subject;
            if (!Live || subject.Action != "player") return;

            var reply = await _host.RequestAsync("allegiance", subject.Name);

            if (IsDisposed || subject != _subject) return;

            if (reply.Ok && reply.Data != null && reply.Data.Type != JTokenType.Null)
                _details.ShowAllegiance(reply.Data.ToObject<AllegianceTree>());
            else
                _details.ClearAllegiance(reply.Error ?? "Nothing was returned.");
        }

        private async Task LoadDetailsAsync((string Action, string Name) subject)
        {
            if (!Live) return;

            var request = ++_detailsRequest;
            var reply = await _host.RequestAsync(subject.Action, subject.Name);

            if (IsDisposed || request != _detailsRequest || subject != _subject) return;

            if (!reply.Ok || reply.Data == null || reply.Data.Type == JTokenType.Null)
            {
                _details.Clear(reply.Error ?? "Nothing was returned.");
                return;
            }

            if (subject.Action == "player")
                _details.ShowPlayer(reply.Data.ToObject<PlayerDetails>());
            else
                _details.ShowAccount(reply.Data.ToObject<AccountDetails>());
        }
    }
}
