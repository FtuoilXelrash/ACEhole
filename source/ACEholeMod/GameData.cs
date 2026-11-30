using ACE.Common;
using ACE.Database;
using ACE.Server;
using ACE.Server.Command.Handlers;
using ACE.Server.Entity;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Mods;

namespace ACEholeMod;

public record ServerStatus(int Online, int Max, int Characters, int? Accounts, string World, string Version,
    string GameTime, int Landblocks, int DatabaseQueue, long ManagedMemory,
    int ModsRunning, int ModsOff, int ModsFailed, string ModsFolder);

public static class GameData
{
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ControlTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AccountRefresh = TimeSpan.FromSeconds(60);

    private static int? accounts;
    private static DateTime accountsRead = DateTime.MinValue;

    public static async Task<object?> ReadStatus()
    {
        RefreshAccounts();

        return await OnWorldThread<ServerStatus?>(() =>
        {
            var online = PlayerManager.GetAllOnline().Count;
            var mods = ModControl.Containers();
            var running = mods.Count(m => m.Status == ModStatus.Active);
            var failed = mods.Count(m => m.Status == ModStatus.LoadFailure);

            return new ServerStatus(
                online,
                (int)ConfigManager.Config.Server.Network.MaximumAllowedSessions,
                PlayerManager.GetOfflineCount() + online,
                accounts,
                ConfigManager.Config.Server.WorldName,
                ServerBuildInfo.FullVersion,
                Timers.CurrentInGameTime.ToString(),
                LandblockManager.GetLoadedLandblocks().Count,
                DatabaseManager.Shard.QueueCount,
                GC.GetTotalMemory(false),
                running,
                mods.Count - running - failed,
                failed,
                Path.GetFullPath(ModManager.ModPath));
        }, null, StatusTimeout);
    }

    public static async Task<ModReply> Handle(string action, string? name, string? text)
    {
        var busy = new ModReply(false, "The server did not answer in time. It may still be starting or busy.");

        switch (action)
        {
            case "broadcast":
                return await OnWorldThread(() =>
                {
                    AdminCommands.HandleGamecast(null, text!);
                    return new ModReply(true);
                }, busy, StatusTimeout);
            case "mods":
                return await OnWorldThread(() => new ModReply(true, null, ModControl.List()), busy, ControlTimeout);
            case "patches":
                return await OnWorldThread(() => new ModReply(true, null, PatchMap.Read()), busy, ControlTimeout);
            case "enable":
            case "disable":
            case "start":
            case "stop":
            case "restart":
                return await OnWorldThread(() => ModControl.Change(action, name), busy, ControlTimeout);
            case "rescan":
                var check = await OnWorldThread(ModControl.CheckRescan, busy, ControlTimeout);
                if (check.Ok)
                    _ = RescanSoon();

                return check;
            default:
                return new ModReply(false, $"Unknown request: {action}");
        }
    }

    private static async Task RescanSoon()
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        WorldManager.EnqueueAction(new ActionEventDelegate(() =>
        {
            try
            {
                var result = ModControl.Rescan();
                if (!result.Ok)
                    ModManager.Log($"ACEholeMod: {result.Error}", ModManager.LogLevel.Warn);
            }
            catch (Exception ex)
            {
                ModManager.Log($"ACEholeMod rescan failed: {ex.Message}", ModManager.LogLevel.Error);
            }
        }));
    }

    private static void RefreshAccounts()
    {
        if (DateTime.UtcNow - accountsRead < AccountRefresh)
            return;

        accountsRead = DateTime.UtcNow;

        _ = Task.Run(() =>
        {
            try
            {
                accounts = DatabaseManager.Authentication.GetAccountCount();
            }
            catch (Exception ex)
            {
                ModManager.Log($"ACEholeMod could not count accounts: {ex.Message}", ModManager.LogLevel.Warn);
            }
        });
    }

    private static async Task<T> OnWorldThread<T>(Func<T> work, T fallback, TimeSpan timeout)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var abandoned = 0;

        WorldManager.EnqueueAction(new ActionEventDelegate(() =>
        {
            if (Interlocked.CompareExchange(ref abandoned, 1, 0) != 0)
                return;

            try
            {
                result.TrySetResult(work());
            }
            catch (Exception ex)
            {
                ModManager.Log($"ACEholeMod error: {ex.Message}", ModManager.LogLevel.Error);
                result.TrySetException(ex);
            }
        }));

        if (await Task.WhenAny(result.Task, Task.Delay(timeout)) != result.Task &&
            Interlocked.CompareExchange(ref abandoned, 1, 0) == 0)
            return fallback;

        try
        {
            return await result.Task;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
