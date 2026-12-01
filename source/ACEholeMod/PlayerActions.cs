using System.Globalization;
using ACE.Common;
using ACE.Database;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Command.Handlers;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.Network.GameMessages.Messages;

namespace ACEholeMod;

public static class PlayerActions
{
    private const string BannedMarker = " -- banned by ";
    private const int MaxMinutes = 100 * 365 * 24 * 60;
    private const int MaxReasonLength = 200;

    public static ModReply Bans()
    {
        var accounts = DatabaseManager.Authentication.GetListofBannedAccounts()
            .Select(line => line.IndexOf(BannedMarker, StringComparison.Ordinal) is var end and > 0 ? line[..end] : null)
            .Where(name => name != null)
            .Select(name => PlayerData.Describe(DatabaseManager.Authentication.GetAccountByName(name)))
            .Where(account => account != null)
            .OrderBy(account => account!.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ModReply(true, null, accounts);
    }

    public static ModReply Ban(string? name, string? reason, string? minutes)
    {
        var account = string.IsNullOrWhiteSpace(name) ? null : DatabaseManager.Authentication.GetAccountByName(name);
        if (account == null)
            return new ModReply(false, $"No account is named {name}.");

        if (!Length(minutes, out var length))
            return new ModReply(false, "The ban length is not valid.");

        var why = reason?.Trim() ?? "";
        if (why.Length > MaxReasonLength)
            return new ModReply(false, $"A reason can be at most {MaxReasonLength} characters.");

        var started = DateTime.UtcNow.AddSeconds(-5);
        var parameters = new List<string> { account.AccountName, "0", "0", length.ToString(CultureInfo.CurrentCulture) };
        if (why.Length > 0)
            parameters.Add(why);

        SentinelCommands.HandleBanAccount(null, parameters.ToArray());

        var saved = DatabaseManager.Authentication.GetAccountByName(account.AccountName);
        if (saved?.BanExpireTime == null || saved.BannedTime < started)
            return new ModReply(false, "The server did not record the ban. See the server console.");

        if (why.Length == 0 && !string.IsNullOrEmpty(saved.BanReason))
        {
            saved.BanReason = null;
            DatabaseManager.Authentication.UpdateAccount(saved);
        }

        Log($"banned account {account.AccountName} for {length} minutes.");
        return new ModReply(true);
    }

    public static ModReply Unban(string? name)
    {
        var account = string.IsNullOrWhiteSpace(name) ? null : DatabaseManager.Authentication.GetAccountByName(name);
        if (account == null)
            return new ModReply(false, $"No account is named {name}.");

        if (account.BanExpireTime == null)
            return new ModReply(false, $"{account.AccountName} is not banned.");

        SentinelCommands.HandleUnBanAccount(null, account.AccountName);

        if (DatabaseManager.Authentication.GetAccountByName(account.AccountName)?.BanExpireTime > DateTime.UtcNow)
            return new ModReply(false, "The server did not remove the ban. See the server console.");

        Log($"unbanned account {account.AccountName}.");
        return new ModReply(true);
    }

    public static ModReply Mutes()
    {
        var players = PlayerManager.GetAllPlayers()
            .Where(p => p.GetProperty(PropertyBool.IsGagged) == true)
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => PlayerData.Describe(p))
            .ToList();

        return new ModReply(true, null, players);
    }

    public static ModReply Mute(string? name, string? minutes)
    {
        var player = PlayerData.Find(name);
        if (player == null)
            return PlayerData.NoCharacter(name);

        if (!Length(minutes, out var length))
            return new ModReply(false, "The mute length is not valid.");

        player.SetProperty(PropertyBool.IsGagged, true);
        player.SetProperty(PropertyFloat.GagTimestamp, Time.GetUnixTime());
        player.SetProperty(PropertyFloat.GagDuration, length * 60.0);
        player.SaveBiotaToDatabase();

        PlayerManager.BroadcastToAuditChannel(null, $"{player.Name} has been gagged for {length} minutes.");
        Log($"muted {player.Name} for {length} minutes.");
        return new ModReply(true);
    }

    public static ModReply Unmute(string? name)
    {
        var player = PlayerData.Find(name);
        if (player == null)
            return PlayerData.NoCharacter(name);

        if (player.GetProperty(PropertyBool.IsGagged) != true)
            return new ModReply(false, $"{player.Name} is not muted.");

        player.RemoveProperty(PropertyBool.IsGagged);
        player.RemoveProperty(PropertyFloat.GagTimestamp);
        player.RemoveProperty(PropertyFloat.GagDuration);
        player.SaveBiotaToDatabase();

        PlayerManager.BroadcastToAuditChannel(null, $"{player.Name} has been ungagged.");
        Log($"unmuted {player.Name}.");
        return new ModReply(true);
    }

    public static ModReply Message(string? name, string? text)
    {
        var player = string.IsNullOrWhiteSpace(name) ? null : PlayerManager.GetOnlinePlayer(name);
        if (player == null)
            return new ModReply(false, $"{name} is not online.");

        var message = text?.Trim() ?? "";
        if (message.Length is 0 or > PipeServer.MaxBroadcastLength)
            return new ModReply(false, $"A message must be 1 to {PipeServer.MaxBroadcastLength} characters.");

        player.Session.Network.EnqueueSend(new GameMessageSystemChat($"Message from the server admin: {message}", ChatMessageType.Broadcast));

        Log($"sent a message to {player.Name}.");
        return new ModReply(true);
    }

    public static ModReply Kick(string? name, string? reason)
    {
        var player = string.IsNullOrWhiteSpace(name) ? null : PlayerManager.GetOnlinePlayer(name);
        if (player == null)
            return new ModReply(false, $"{name} is not online.");

        var why = reason?.Trim() ?? "";
        if (why.Length > MaxReasonLength)
            return new ModReply(false, $"A reason can be at most {MaxReasonLength} characters.");

        var parameters = why.Length > 0
            ? new[] { "char", player.Name + ",", why }
            : new[] { "char", player.Name };

        SentinelCommands.HandleBoot(null, parameters);

        Log($"kicked {player.Name}.");
        return new ModReply(true);
    }

    private static bool Length(string? text, out int minutes)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out minutes) && minutes is > 0 and <= MaxMinutes;
    }

    private static void Log(string text)
    {
        ModManager.Log($"ACEholeMod: {text}");
    }
}
