using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class PlayersPanel
    {
        private TabPage      _bansPage;
        private DataGridView _bans;
        private Label        _bansNote;
        private Button       _addBan;
        private Button       _changeBan;
        private Button       _unban;

        private TabPage BuildBansTab()
        {
            _bansNote = UiKit.Note("");
            _bans = UiKit.Grid(("Account", 18), ("Reason", 30), ("Banned On", 18), ("Ends", 18), ("Banned By", 14));
            _bans.SelectionChanged += (s, e) => { if (!_filling) ShowSelection(); };

            _addBan    = UiKit.Button("Add Ban...", async (s, e) => await AddBanAsync());
            _changeBan = UiKit.Button("Change Ban...", async (s, e) => await ChangeBanAsync());
            _unban     = UiKit.Button("Unban", async (s, e) => await UnbanAsync());

            var bar = UiKit.Bar(UiKit.Button("Refresh", async (s, e) => await RefreshAsync()), _addBan, _changeBan, _unban, _bansNote);

            _bansPage = new TabPage { Text = "Banned" };
            _bansPage.Controls.Add(_bans);
            _bansPage.Controls.Add(bar);
            return _bansPage;
        }

        private async Task RefreshBansAsync()
        {
            var accounts = await ReadAsync<List<AccountInfo>>("bans", null, _bansNote);
            if (accounts == null || !Live) return;

            Fill(_bans, accounts, a => a.Id.ToString(),
                a => new object[] { a.Name, a.BanReason, PlayerFormat.Date(a.BannedOn), PlayerFormat.Date(a.BanUntil), a.BannedBy });

            _bansPage.Text = $"Banned ({accounts.Count})";
            _bansNote.Text = accounts.Count == 0 ? "No accounts are banned." : "";
        }

        private async Task AddBanAsync()
        {
            var account = PlayerDialogs.Text(this, "Add Ban", "Name of the account to ban. Bans apply to the whole account, not one character.", "Next", 50, true);
            if (account != null) await BanAsync(account, "");
        }

        private async Task ChangeBanAsync()
        {
            if (Selected<AccountInfo>(_bans) is AccountInfo account)
                await BanAsync(account.Name, account.BanReason);
        }

        private async Task BanAsync(string account, string reason, string access = "")
        {
            if (!CanAct || string.IsNullOrEmpty(account)) return;

            var warning = string.IsNullOrEmpty(access) || access == "Player" ? "" : $"\n\nThis is a staff account ({access}).";
            var choice = PlayerDialogs.Length(this, "Ban Account",
                $"Ban the account {account}, starting now? Anyone playing on it is disconnected.{warning}",
                "Ban", PlayerDialogs.BanLengths, 1, true, reason);

            if (choice == null) return;

            await ActAsync("ban", account, $"Banned account {account}.", choice.Value.Reason, choice.Value.Minutes);
        }

        private async Task UnbanAsync()
        {
            if (!(Selected<AccountInfo>(_bans) is AccountInfo account)) return;
            if (!Confirm($"Remove the ban on the account {account.Name}?", "Unban")) return;

            await ActAsync("unban", account.Name, $"Unbanned account {account.Name}.");
        }
    }
}
