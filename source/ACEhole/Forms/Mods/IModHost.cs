using System.Threading.Tasks;

namespace ACEhole
{
    public interface IModHost
    {
        string AceExePath    { get; }
        string LogFilePath   { get; }
        string LiveModsFolder { get; }
        string BackupRoot    { get; }
        string ProfilesPath  { get; }
        string ReviewsPath   { get; }
        bool   ServerRunning { get; }
        bool   ModConnected  { get; }

        Task<ModResponse> RequestAsync(string action, string name = null);

        void Report(string text, bool isError);

        void PutCommandInConsole(string command);
    }
}
