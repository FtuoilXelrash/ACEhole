using System.Net;
using ACE.Common;
using ACE.Database;
using ACE.Database.Models.Auth;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity;
using ACE.Server.Managers;
using ACE.Server.WorldObjects;

namespace ACEholeMod;

public record PlayerInfo(uint Id, string Name, int Level, string Race, string Gender, bool Online,
    uint AccountId, string Account, string Access, string Address, string Location, string PlayerKiller,
    string Allegiance, int? Rank, long OnlineSeconds, bool Muted, long MuteSeconds);

public record AccountInfo(uint Id, string Name, string Access, DateTime? Created, DateTime? LastLogin,
    string LastAddress, long Logins, bool Banned, DateTime? BannedOn, DateTime? BanUntil, string BanReason, string BannedBy);

public record CharacterInfo(uint Id, string Name, int? Level, bool Online, bool Deleted, DateTime? LastLogin);

public record AccountDetails(AccountInfo? Account, List<CharacterInfo> Characters);

public record PlayerDetails(PlayerInfo Player, AccountInfo? Account, List<CharacterInfo> Characters);

public record PlayerSearch(List<PlayerInfo> Players, int Found);

public record AllegianceMember(uint Id, uint Patron, string Name, int Level, int Rank, bool Online);

public record AllegianceTree(string Name, uint Monarch, uint Selected, List<AllegianceMember> Members);

public static class PlayerData
{
    private const int SearchLimit = 200;
    public static ModReply Online()
    {
        var players = PlayerManager.GetAllOnline()
            .Select(p => Describe(p))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ModReply(true, null, players);
    }

    public static ModReply Search(string? text)
    {
        var wanted = text?.Trim() ?? "";

        bool Matches(string? value) => value != null && value.Contains(wanted, StringComparison.OrdinalIgnoreCase);

        var found = PlayerManager.GetAllPlayers()
            .Where(p => wanted.Length == 0 || Matches(p.Name) || Matches(p.Account?.AccountName) || Matches(Address(p.Account?.LastLoginIP)))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ModReply(true, null, new PlayerSearch(found.Take(SearchLimit).Select(p => Describe(p)).ToList(), found.Count));
    }

    public static ModReply Player(string? name)
    {
        var player = Find(name);
        if (player == null)
            return NoCharacter(name);

        var account = player.Account == null ? null : DatabaseManager.Authentication.GetAccountById(player.Account.AccountId);

        return new ModReply(true, null, new PlayerDetails(Describe(player), Describe(account),
            account == null ? new List<CharacterInfo>() : Characters(account.AccountId)));
    }

    public static ModReply Allegiance(string? name)
    {
        var player = Find(name);
        if (player == null)
            return NoCharacter(name);

        var monarch = player.MonarchId ?? player.Guid.Full;

        var members = PlayerManager.GetAllPlayers()
            .Where(p => p.Guid.Full == monarch || p.MonarchId == monarch)
            .ToList();

        var title = members.Select(p => p.Allegiance).FirstOrDefault(a => a != null)?.AllegianceName ?? "";

        var tree = members.Count < 2
            ? new List<AllegianceMember>()
            : members.Select(p => new AllegianceMember(p.Guid.Full, p.Guid.Full == monarch ? 0 : p.PatronId ?? 0,
                p.Name, p.Level ?? 1, p.AllegianceRank ?? 0, p is Player)).ToList();

        return new ModReply(true, null, new AllegianceTree(title, monarch, player.Guid.Full, tree));
    }

    public static ModReply Account(string? name)
    {
        var account = string.IsNullOrWhiteSpace(name) ? null : DatabaseManager.Authentication.GetAccountByName(name);

        return account == null
            ? new ModReply(false, $"No account is named {name}.")
            : new ModReply(true, null, new AccountDetails(Describe(account), Characters(account.AccountId)));
    }

    public static IPlayer? Find(string? name)
    {
        return string.IsNullOrWhiteSpace(name) ? null : PlayerManager.FindByName(name);
    }

    public static ModReply NoCharacter(string? name)
    {
        return new ModReply(false, $"No character is named {name}.");
    }

    public static PlayerInfo Describe(IPlayer player)
    {
        var online = player as Player;
        var account = player.Account;
        var muted = player.GetProperty(PropertyBool.IsGagged) == true;

        var address = online?.Session?.EndPointC2S?.Address.ToString() ?? Address(account?.LastLoginIP);
        var since = online?.GetProperty(PropertyFloat.LoginTimestamp);
        var allegiance = player.Allegiance;

        return new PlayerInfo(
            player.Guid.Full,
            player.Name,
            player.Level ?? 1,
            player.Heritage is int heritage ? ((HeritageGroup)heritage).ToString() : "",
            player.Gender is int gender ? ((Gender)gender).ToString() : "",
            online != null,
            account?.AccountId ?? 0,
            account?.AccountName ?? "",
            account == null ? "" : ((AccessLevel)account.AccessLevel).ToString(),
            address,
            online == null ? "" : Place(online),
            online == null ? "" : online.PlayerKillerStatus.ToString(),
            allegiance == null ? "" : allegiance.AllegianceName ?? "(unnamed)",
            allegiance == null ? null : player.AllegianceRank,
            since == null ? 0 : (long)Math.Max(0, Time.GetUnixTime() - since.Value),
            muted,
            muted ? (long)Math.Max(0, player.GetProperty(PropertyFloat.GagDuration) ?? 0) : 0);
    }

    public static AccountInfo? Describe(Account? account)
    {
        if (account == null)
            return null;

        var banned = account.BanExpireTime > DateTime.UtcNow;

        return new AccountInfo(
            account.AccountId,
            account.AccountName,
            ((AccessLevel)account.AccessLevel).ToString(),
            Utc(account.CreateTime),
            Utc(account.LastLoginTime),
            Address(account.LastLoginIP),
            account.TotalTimesLoggedIn,
            banned,
            banned ? Utc(account.BannedTime) : null,
            banned ? Utc(account.BanExpireTime) : null,
            banned ? account.BanReason ?? "" : "",
            banned ? BannedBy(account.BannedByAccountId) : "");
    }

    private static List<CharacterInfo> Characters(uint accountId)
    {
        return DatabaseManager.Shard.BaseDatabase.GetCharacters(accountId, true)
            .Select(c =>
            {
                var player = PlayerManager.FindByGuid(c.Id, out var online);

                return new CharacterInfo(c.Id, c.IsPlussed ? "+" + c.Name : c.Name, player?.Level, online, c.IsDeleted,
                    c.LastLoginTimestamp > 0 ? Utc(DateTime.UnixEpoch.AddSeconds(c.LastLoginTimestamp)) : null);
            })
            .OrderBy(c => c.Deleted)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string BannedBy(uint? accountId)
    {
        if (accountId is not > 0)
            return "Console";

        return DatabaseManager.Authentication.GetAccountById(accountId.Value)?.AccountName ?? $"Account {accountId}";
    }

    private static string Place(Player player)
    {
        var location = player.Location;
        if (location == null)
            return "";

        var map = location.GetMapCoordStr();

        return $"{(string.IsNullOrEmpty(map) ? "Indoors" : map)} (0x{location.Cell:X8})";
    }

    private static string Address(byte[]? bytes)
    {
        return bytes is { Length: 4 or 16 } ? new IPAddress(bytes).ToString() : "";
    }

    private static DateTime? Utc(DateTime? time)
    {
        return time == null ? null : DateTime.SpecifyKind(time.Value, DateTimeKind.Utc);
    }
}
