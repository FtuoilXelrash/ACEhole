using System.Reflection;

using ACE.Server.Command;
using ACE.Server.Mods;

namespace ACEholeMod;

public record ModCommandEntry(string Name, string Access, string Description, string Usage);

public record ModEntry(string Folder, string Name, string Version, string Author, string Description,
    bool Enabled, bool HotReload, string Status, bool Locked, List<ModCommandEntry> Commands);

public static class ModControl
{
    private static readonly string OwnFolder = typeof(ModControl).Assembly.GetName().Name!;

    public static List<ModContainer> Containers()
    {
        var property = typeof(ModManager).GetProperty("Mods", BindingFlags.NonPublic | BindingFlags.Static);

        return property?.GetValue(null) is List<ModContainer> mods
            ? mods.ToList()
            : throw new InvalidOperationException("ACE's mod list could not be read. This ACE version is not supported.");
    }

    public static List<ModEntry> List()
    {
        var commands = CommandManager.GetCommands()
            .Where(c => c.Handler.Method.DeclaringType != null)
            .ToLookup(c => c.Handler.Method.DeclaringType!.Assembly.GetName().Name ?? "", StringComparer.OrdinalIgnoreCase);

        return Containers().Select(mod => new ModEntry(
            mod.FolderName,
            mod.Meta.Name ?? mod.FolderName,
            mod.Meta.Version ?? "",
            mod.Meta.Author ?? "",
            mod.Meta.Description ?? "",
            mod.Meta.Enabled,
            mod.Meta.HotReload,
            mod.Status.ToString(),
            IsOwn(mod),
            commands[mod.FolderName]
                .Select(c => new ModCommandEntry(c.Attribute.Command, c.Attribute.Access.ToString(), c.Attribute.Description ?? "", c.Attribute.Usage ?? ""))
                .DistinctBy(c => c.Name)
                .OrderBy(c => c.Name)
                .ToList()))
            .ToList();
    }

    public static ModReply Change(string action, string? folder)
    {
        var mod = Containers().FirstOrDefault(m => string.Equals(m.FolderName, folder, StringComparison.OrdinalIgnoreCase));

        if (mod == null)
            return new ModReply(false, $"The server has no mod folder named {folder}. Use Rescan if it was just added.");

        if (IsOwn(mod))
            return new ModReply(false, $"{OwnFolder} cannot be changed from ACEhole, because that would cut the connection.");

        switch (action)
        {
            case "enable":
                SetEnabled(mod, true);
                mod.Enable();
                return Started(mod);
            case "disable":
                SetEnabled(mod, false);
                mod.Disable();
                return Stopped(mod);
            case "start":
                mod.Enable();
                return Started(mod);
            case "stop":
                mod.Disable();
                return Stopped(mod);
            case "restart":
                if (mod.Status != ModStatus.Active)
                    return new ModReply(false, $"{mod.FolderName} is not running.");

                mod.Restart();
                return Started(mod);
            default:
                return new ModReply(false, $"Unknown request: {action}");
        }
    }

    public static ModReply CheckRescan()
    {
        var incomplete = Directory.GetDirectories(ModManager.ModPath)
            .Where(d => File.Exists(Path.Combine(d, "Meta.json")) && !File.Exists(Path.Combine(d, Path.GetFileName(d) + ".dll")))
            .Select(d => Path.GetFileName(d))
            .ToList();

        return incomplete.Count == 0
            ? new ModReply(true)
            : new ModReply(false, $"Rescan was not run. These mod folders have no matching DLL, which stops ACE from loading any mod: {string.Join(", ", incomplete)}");
    }

    public static ModReply Rescan()
    {
        var check = CheckRescan();
        if (check.Ok)
            ModManager.FindMods(true);

        return check;
    }

    private static bool IsOwn(ModContainer mod) => string.Equals(mod.FolderName, OwnFolder, StringComparison.OrdinalIgnoreCase);

    private static void SetEnabled(ModContainer mod, bool enabled)
    {
        mod.Meta.Enabled = enabled;
        mod.SaveMetadata();
    }

    private static ModReply Started(ModContainer mod)
    {
        return mod.Status == ModStatus.Active
            ? new ModReply(true)
            : new ModReply(false, $"{mod.FolderName} did not start. Its log shows the reason.");
    }

    private static ModReply Stopped(ModContainer mod)
    {
        return mod.Status != ModStatus.Active
            ? new ModReply(true)
            : new ModReply(false, $"{mod.FolderName} is still running.");
    }
}
