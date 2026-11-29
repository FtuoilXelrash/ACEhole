using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public sealed class ModClient : IDisposable
    {
        public const int ProtocolVersion = 1;
        public const int MaxBroadcastLength = 500;

        private const int ConnectTimeoutMs = 1000;
        private const int RetryDelayMs     = 2000;

        public event EventHandler<string>             Connected;
        public event EventHandler                     Disconnected;
        public event EventHandler<(int Online, int Max)> PlayersReceived;
        public event EventHandler<bool>               BroadcastResult;
        public event EventHandler<string>             Problem;

        private readonly string        _pipeName;
        private readonly SemaphoreSlim _writing = new SemaphoreSlim(1, 1);

        private CancellationTokenSource _cts;
        private NamedPipeClientStream   _pipe;

        public bool IsConnected { get; private set; }

        public ModClient(string pipeName = "ACEholeMod") { _pipeName = pipeName; }

        public void Start()
        {
            if (_cts != null) return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _ = Task.Run(() => RunAsync(token));
        }

        public void Stop()
        {
            var cts = _cts;
            _cts = null;
            if (cts == null) return;

            cts.Cancel();
            _pipe?.Dispose();
        }

        public async Task<bool> SendBroadcastAsync(string text)
        {
            var pipe = _pipe;
            if (!IsConnected || pipe == null) return false;

            var message = JsonConvert.SerializeObject(new { type = "broadcast", text });
            var bytes = new UTF8Encoding(false).GetBytes(message + "\n");

            await _writing.WaitAsync();
            try
            {
                await pipe.WriteAsync(bytes, 0, bytes.Length);
                await pipe.FlushAsync();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                Logger.Warning($"Broadcast could not be sent to the mod: {ex.Message}");
                return false;
            }
            finally
            {
                _writing.Release();
            }
        }

        private async Task RunAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                    await pipe.ConnectAsync(ConnectTimeoutMs, token);
                    _pipe = pipe;

                    using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true);

                    string line;
                    while ((line = await reader.ReadLineAsync(token)) != null)
                        Handle(line);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (TimeoutException)
                {
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    Logger.Debug($"Mod connection: {ex.Message}");
                }
                catch (Exception)
                {
                }

                _pipe = null;

                if (IsConnected)
                {
                    IsConnected = false;
                    Disconnected?.Invoke(this, EventArgs.Empty);
                }

                try { await Task.Delay(RetryDelayMs, token); }
                catch (OperationCanceledException) { }
            }
        }

        private void Handle(string line)
        {
            try
            {
                var message = JObject.Parse(line);

                switch ((string)message["type"])
                {
                    case "hello":
                        int protocol = (int?)message["protocol"] ?? 0;
                        if (protocol != ProtocolVersion)
                        {
                            Problem?.Invoke(this, $"The mod uses connection version {protocol}, ACEhole uses {ProtocolVersion}. Update the older one.");
                            return;
                        }
                        IsConnected = true;
                        Connected?.Invoke(this, (string)message["modVersion"]);
                        break;

                    case "players" when IsConnected:
                        PlayersReceived?.Invoke(this, ((int?)message["online"] ?? 0, (int?)message["max"] ?? 0));
                        break;

                    case "broadcastResult" when IsConnected:
                        BroadcastResult?.Invoke(this, (bool?)message["ok"] ?? false);
                        break;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is FormatException || ex is InvalidCastException)
            {
                Logger.Debug($"Ignored a message from the mod: {ex.Message}");
            }
        }

        public void Dispose() => Stop();
    }
}
