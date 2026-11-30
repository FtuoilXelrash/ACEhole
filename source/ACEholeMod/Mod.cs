using ACE.Server.Mods;

namespace ACEholeMod;

public class Mod : IHarmonyMod
{
    private const string PipeName = "ACEholeMod";
    private const string KeyVariable = "ACEHOLE_KEY";

    private PipeServer? server;

    public void Initialize()
    {
        var version = typeof(Mod).Assembly.GetName().Version?.ToString(3) ?? "";
        var key = Environment.GetEnvironmentVariable(KeyVariable);

        server = new PipeServer(PipeName, version, key, GameData.ReadStatus, GameData.Handle,
            message => ModManager.Log($"ACEholeMod: {message}"));
        server.Start();

        ModManager.Log(string.IsNullOrEmpty(key)
            ? "ACEholeMod started. The server was not started by ACEhole, so no connection will be accepted."
            : "ACEholeMod started.");
    }

    public void Dispose()
    {
        server?.Dispose();
        server = null;

        ModManager.Log("ACEholeMod stopped.");
    }
}
