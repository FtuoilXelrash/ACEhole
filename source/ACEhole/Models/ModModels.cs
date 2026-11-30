using System.Collections.Generic;

namespace ACEhole
{
    public class ServerStatus
    {
        public int    Online         { get; set; }
        public int    Max            { get; set; }
        public int    Characters     { get; set; }
        public int?   Accounts       { get; set; }
        public string World          { get; set; } = "";
        public string Version        { get; set; } = "";
        public string GameTime       { get; set; } = "";
        public int    Landblocks     { get; set; }
        public int    DatabaseQueue  { get; set; }
        public long   ManagedMemory  { get; set; }
        public int    ModsRunning    { get; set; }
        public int    ModsOff        { get; set; }
        public int    ModsFailed     { get; set; }
        public string ModsFolder     { get; set; } = "";
    }

    public class ModCommandEntry
    {
        public string Name        { get; set; } = "";
        public string Access      { get; set; } = "";
        public string Description { get; set; } = "";
        public string Usage       { get; set; } = "";
    }

    public class ModEntry
    {
        public string Folder      { get; set; } = "";
        public string Name        { get; set; } = "";
        public string Version     { get; set; } = "";
        public string Author      { get; set; } = "";
        public string Description { get; set; } = "";
        public bool   Enabled     { get; set; }
        public bool   HotReload   { get; set; }
        public string Status      { get; set; } = "";
        public bool   Locked      { get; set; }
        public string Problem     { get; set; } = "";
        public List<ModCommandEntry> Commands { get; set; } = new List<ModCommandEntry>();
    }

    public class PatchUse
    {
        public string Mod     { get; set; } = "";
        public string Kind    { get; set; } = "";
        public string Method  { get; set; } = "";
        public bool   CanSkip { get; set; }
    }

    public class PatchTarget
    {
        public string         Target  { get; set; } = "";
        public List<PatchUse> Patches { get; set; } = new List<PatchUse>();
    }
}
