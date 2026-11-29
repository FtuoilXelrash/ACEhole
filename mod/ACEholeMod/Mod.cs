using ACE.Server.Mods;

namespace ACEholeMod;

public class Mod : IHarmonyMod
{
    private const string PipeName = "ACEholeMod";

    private PipeServer? server;

    public void Initialize()
    {
        var version = typeof(Mod).Assembly.GetName().Version?.ToString(3) ?? "";

        server = new PipeServer(PipeName, version, GameData.ReadPlayers, GameData.Broadcast,
            message => ModManager.Log($"ACEholeMod: {message}"));
        server.Start();

        ModManager.Log("ACEholeMod started.");
    }

    public void Dispose()
    {
        server?.Dispose();
        server = null;

        ModManager.Log("ACEholeMod stopped.");
    }
}
