using System.Threading.Tasks;

namespace ACEhole
{
    public interface IPlayersHost
    {
        bool ServerRunning { get; }
        bool ModConnected  { get; }
        bool AllowActions  { get; set; }

        Task<ModResponse> RequestAsync(string action, string name = null, string text = null, int? minutes = null);

        void Report(string text, bool isError);
    }
}
