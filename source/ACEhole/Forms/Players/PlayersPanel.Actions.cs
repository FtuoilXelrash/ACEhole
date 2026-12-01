using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class PlayersPanel
    {
        private bool _acting;

        private async Task ActAsync(string action, string name, string success, string text = null, int? minutes = null)
        {
            if (!CanAct || _acting)
            {
                if (!CanAct) Warn(Live ? "Actions are switched off." : "ACEholeMod is not connected.");
                return;
            }

            _acting = true;
            UpdateButtons();

            try
            {
                var reply = await _host.RequestAsync(action, name, text, minutes);

                if (IsDisposed) return;

                if (!reply.Ok)
                {
                    _host.Report($"{name}: {reply.Error}", true);
                    Warn(reply.Error);
                    return;
                }

                _host.Report(success, false);
            }
            finally
            {
                _acting = false;
                UpdateButtons();
            }

            await RefreshAsync();
        }

        private async Task MessageSelectedAsync(DataGridView grid)
        {
            if (!(Selected<PlayerInfo>(grid) is PlayerInfo player) || !CanAct) return;

            var message = PlayerDialogs.Text(this, "Message Player", $"Message to {player.Name}. Only this player sees it.",
                "Send", ModClient.MaxBroadcastLength, true);

            if (message != null)
                await ActAsync("message", player.Name, $"Message sent to {player.Name}: {message}", message);
        }

        private async Task KickSelectedAsync(DataGridView grid)
        {
            if (!(Selected<PlayerInfo>(grid) is PlayerInfo player) || !CanAct) return;

            var reason = PlayerDialogs.Text(this, "Kick Player", $"Disconnect {player.Name}? The reason is optional and is shown to the player.",
                "Kick", 200, false);

            if (reason != null)
                await ActAsync("kick", player.Name, $"Kicked {player.Name}.", reason);
        }

        private void Warn(string message)
            => MessageBox.Show(this, message, "Players", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        private bool Confirm(string message, string title)
            => MessageBox.Show(this, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
}
