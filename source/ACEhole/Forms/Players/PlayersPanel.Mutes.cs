using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class PlayersPanel
    {
        private TabPage      _mutesPage;
        private DataGridView _mutes;
        private Label        _mutesNote;
        private Button       _addMute;
        private Button       _changeMute;
        private Button       _unmute;

        private TabPage BuildMutesTab()
        {
            _mutesNote = UiKit.Note("");
            _mutes = UiKit.Grid(("Character", 28), ("Level", 10), ("Account", 24), ("Time Left", 20), ("State", 14));
            _mutes.SelectionChanged += (s, e) => { if (!_filling) ShowSelection(); };

            _addMute    = UiKit.Button("Mute by Name...", async (s, e) => await AddMuteAsync());
            _changeMute = UiKit.Button("Change Time...", async (s, e) => await MuteSelectedAsync(_mutes));
            _unmute     = UiKit.Button("Unmute", async (s, e) => await UnmuteAsync());

            var bar = UiKit.Bar(UiKit.Button("Refresh", async (s, e) => await RefreshAsync()), _addMute, _changeMute, _unmute, _mutesNote);

            _mutesPage = new TabPage { Text = "Muted" };
            _mutesPage.Controls.Add(_mutes);
            _mutesPage.Controls.Add(bar);
            return _mutesPage;
        }

        private async Task RefreshMutesAsync()
        {
            var players = await ReadAsync<List<PlayerInfo>>("mutes", null, _mutesNote);
            if (players == null || !Live) return;

            Fill(_mutes, players, p => p.Id.ToString(),
                p => new object[] { p.Name, p.Level, p.Account, PlayerFormat.Span(p.MuteSeconds), p.Online ? "Online" : "Offline" });

            _mutesPage.Text = $"Muted ({players.Count})";
            _mutesNote.Text = players.Count == 0 ? "No one is muted." : "Time counts down only while online.";
        }

        private async Task AddMuteAsync()
        {
            var name = PlayerDialogs.Text(this, "Mute Character", "Name of the character to mute. A mute applies to one character.", "Next", 50, true);
            if (name != null) await MuteAsync(name);
        }

        private async Task MuteSelectedAsync(DataGridView grid)
        {
            if (Selected<PlayerInfo>(grid) is PlayerInfo player)
                await MuteAsync(player.Name);
        }

        private async Task MuteAsync(string name)
        {
            if (!CanAct) return;

            var choice = PlayerDialogs.Length(this, "Mute Character",
                $"Mute {name}? The character cannot talk or send tells until the time has been played.",
                "Mute", PlayerDialogs.MuteLengths, 0, false);

            if (choice == null) return;

            await ActAsync("mute", name, $"Muted {name} for {PlayerFormat.Span(choice.Value.Minutes * 60L)}.", minutes: choice.Value.Minutes);
        }

        private async Task UnmuteAsync()
        {
            if (!(Selected<PlayerInfo>(_mutes) is PlayerInfo player)) return;
            if (!Confirm($"Let {player.Name} talk again?", "Unmute")) return;

            await ActAsync("unmute", player.Name, $"Unmuted {player.Name}.");
        }
    }
}
