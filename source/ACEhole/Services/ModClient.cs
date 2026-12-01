using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ACEhole
{
    public class ModResponse
    {
        public bool   Ok    { get; set; }
        public string Error { get; set; }
        public JToken Data  { get; set; }
    }

    public sealed class ModClient : IDisposable
    {
        public const int ProtocolVersion = 3;
        public const int MaxBroadcastLength = 500;

        private const int ConnectTimeoutMs = 1000;
        private const int RetryDelayMs     = 2000;

        public event EventHandler<string>       Connected;
        public event EventHandler               Disconnected;
        public event EventHandler<ServerStatus> StatusReceived;
        public event EventHandler<string>       Problem;

        private readonly string        _pipeName;
        private readonly SemaphoreSlim _writing = new SemaphoreSlim(1, 1);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<ModResponse>> _pending =
            new ConcurrentDictionary<string, TaskCompletionSource<ModResponse>>();

        private CancellationTokenSource _cts;
        private NamedPipeClientStream   _pipe;
        private string _key         = "";
        private string _modVersion  = "";
        private string _lastProblem = "";
        private long   _nextId;

        public bool IsConnected { get; private set; }

        public ModClient(string pipeName = "ACEholeMod") { _pipeName = pipeName; }

        public void Start(string key)
        {
            if (_cts != null) return;

            _key = key ?? "";
            _lastProblem = "";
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

        public async Task<ModResponse> RequestAsync(string action, string name = null, string text = null, int timeoutSecs = 40, int? minutes = null)
        {
            if (!IsConnected) return Failed("ACEholeMod is not connected.");

            var id = Interlocked.Increment(ref _nextId).ToString();
            var waiting = new TaskCompletionSource<ModResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = waiting;

            try
            {
                if (!await SendAsync(new { type = "request", id, action, name, text, minutes = minutes?.ToString(CultureInfo.InvariantCulture) }))
                    return Failed("The request could not be sent to the mod.");

                if (await Task.WhenAny(waiting.Task, Task.Delay(TimeSpan.FromSeconds(timeoutSecs))) != waiting.Task)
                    return Failed("The mod did not answer in time.");

                return await waiting.Task;
            }
            finally
            {
                _pending.TryRemove(id, out _);
            }
        }

        private static ModResponse Failed(string error) => new ModResponse { Ok = false, Error = error };

        private async Task<bool> SendAsync(object message)
        {
            var pipe = _pipe;
            if (pipe == null) return false;

            var bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(message) + "\n");

            await _writing.WaitAsync();
            try
            {
                await pipe.WriteAsync(bytes, 0, bytes.Length);
                await pipe.FlushAsync();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                Logger.Warning($"Message could not be sent to the mod: {ex.Message}");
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
                        await HandleAsync(line);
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

                foreach (var id in _pending.Keys)
                    if (_pending.TryRemove(id, out var waiting))
                        waiting.TrySetResult(Failed("The connection to the mod was lost."));

                try { await Task.Delay(RetryDelayMs, token); }
                catch (OperationCanceledException) { }
            }
        }

        private async Task HandleAsync(string line)
        {
            try
            {
                JObject message;
                using (var reader = new JsonTextReader(new StringReader(line)) { DateParseHandling = DateParseHandling.None })
                    message = JObject.Load(reader);

                switch ((string)message["type"])
                {
                    case "hello":
                        int protocol = (int?)message["protocol"] ?? 0;
                        if (protocol != ProtocolVersion)
                        {
                            Report($"The mod uses connection version {protocol}, ACEhole uses {ProtocolVersion}. Update the older one.");
                            return;
                        }
                        _modVersion = (string)message["modVersion"] ?? "";
                        var challenge = (string)message["challenge"] ?? "";
                        var proof = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_key), Encoding.UTF8.GetBytes(challenge)));
                        await SendAsync(new { type = "auth", proof });
                        break;

                    case "auth":
                        if ((bool?)message["ok"] == true)
                        {
                            IsConnected = true;
                            _lastProblem = "";
                            Connected?.Invoke(this, _modVersion);
                        }
                        else
                            Report((string)message["error"] ?? "The mod refused the connection.");
                        break;

                    case "status" when IsConnected:
                        var status = message["status"]?.ToObject<ServerStatus>();
                        if (status != null) StatusReceived?.Invoke(this, status);
                        break;

                    case "response" when IsConnected:
                        if (_pending.TryGetValue((string)message["id"] ?? "", out var waiting))
                            waiting.TrySetResult(new ModResponse
                            {
                                Ok    = (bool?)message["ok"] ?? false,
                                Error = (string)message["error"],
                                Data  = message["data"]
                            });
                        break;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is FormatException || ex is InvalidCastException)
            {
                Logger.Debug($"Ignored a message from the mod: {ex.Message}");
            }
        }

        private void Report(string problem)
        {
            if (problem == _lastProblem) return;

            _lastProblem = problem;
            Problem?.Invoke(this, problem);
        }

        public void Dispose() => Stop();
    }
}
