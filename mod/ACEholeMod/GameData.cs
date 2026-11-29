using ACE.Common;
using ACE.Server.Command.Handlers;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Mods;

namespace ACEholeMod;

public static class GameData
{
    private static readonly TimeSpan WorldTimeout = TimeSpan.FromSeconds(5);

    public static Task<PlayerCount?> ReadPlayers()
    {
        return OnWorldThread<PlayerCount?>(() => new PlayerCount(
            PlayerManager.GetAllOnline().Count,
            (int)ConfigManager.Config.Server.Network.MaximumAllowedSessions), null);
    }

    public static Task<bool> Broadcast(string message)
    {
        return OnWorldThread(() =>
        {
            AdminCommands.HandleGamecast(null, message);
            return true;
        }, false);
    }

    private static async Task<T> OnWorldThread<T>(Func<T> work, T fallback)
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
                result.TrySetResult(fallback);
            }
        }));

        if (await Task.WhenAny(result.Task, Task.Delay(WorldTimeout)) != result.Task &&
            Interlocked.CompareExchange(ref abandoned, 1, 0) == 0)
            return fallback;

        return await result.Task;
    }
}
