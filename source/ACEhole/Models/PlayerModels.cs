using System;
using System.Collections.Generic;

namespace ACEhole
{
    public class PlayerInfo
    {
        public uint   Id            { get; set; }
        public string Name          { get; set; } = "";
        public int    Level         { get; set; }
        public string Race          { get; set; } = "";
        public string Gender        { get; set; } = "";
        public bool   Online        { get; set; }
        public uint   AccountId     { get; set; }
        public string Account       { get; set; } = "";
        public string Access        { get; set; } = "";
        public string Address       { get; set; } = "";
        public string Location      { get; set; } = "";
        public string PlayerKiller  { get; set; } = "";
        public string Allegiance    { get; set; } = "";
        public int?   Rank          { get; set; }
        public long   OnlineSeconds { get; set; }
        public bool   Muted         { get; set; }
        public long   MuteSeconds   { get; set; }
    }

    public class AccountInfo
    {
        public uint      Id          { get; set; }
        public string    Name        { get; set; } = "";
        public string    Access      { get; set; } = "";
        public DateTime? Created     { get; set; }
        public DateTime? LastLogin   { get; set; }
        public string    LastAddress { get; set; } = "";
        public long      Logins      { get; set; }
        public bool      Banned      { get; set; }
        public DateTime? BannedOn    { get; set; }
        public DateTime? BanUntil    { get; set; }
        public string    BanReason   { get; set; } = "";
        public string    BannedBy    { get; set; } = "";
    }

    public class CharacterInfo
    {
        public uint      Id        { get; set; }
        public string    Name      { get; set; } = "";
        public int?      Level     { get; set; }
        public bool      Online    { get; set; }
        public bool      Deleted   { get; set; }
        public DateTime? LastLogin { get; set; }
    }

    public class AccountDetails
    {
        public AccountInfo         Account    { get; set; }
        public List<CharacterInfo> Characters { get; set; } = new List<CharacterInfo>();
    }

    public class PlayerSearch
    {
        public List<PlayerInfo> Players { get; set; } = new List<PlayerInfo>();
        public int              Found   { get; set; }
    }

    public class AllegianceMember
    {
        public uint   Id     { get; set; }
        public uint   Patron { get; set; }
        public string Name   { get; set; } = "";
        public int    Level  { get; set; }
        public int    Rank   { get; set; }
        public bool   Online { get; set; }
    }

    public class AllegianceTree
    {
        public string                 Name     { get; set; } = "";
        public uint                   Monarch  { get; set; }
        public uint                   Selected { get; set; }
        public List<AllegianceMember> Members  { get; set; } = new List<AllegianceMember>();
    }

    public class PlayerDetails : AccountDetails
    {
        public PlayerInfo Player { get; set; }
    }
}
