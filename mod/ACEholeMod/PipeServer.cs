using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace ACEholeMod;

public record PlayerCount(int Online, int Max);

public sealed class PipeServer : IDisposable
{
    public const int ProtocolVersion = 1;
    public const int MaxBroadcastLength = 500;
    public const int MaxMessageBytes = 4096;

    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly string pipeName;
    private readonly string modVersion;
    private readonly Func<Task<PlayerCount?>> readPlayers;
    private readonly Func<string, Task<bool>> broadcast;
    private readonly Action<string> log;
    private readonly CancellationTokenSource cancellation = new();

    private Task? worker;

    public PipeServer(string pipeName, string modVersion, Func<Task<PlayerCount?>> readPlayers, Func<string, Task<bool>> broadcast, Action<string> log)
    {
        this.pipeName = pipeName;
        this.modVersion = modVersion;
        this.readPlayers = readPlayers;
        this.broadcast = broadcast;
        this.log = log;
    }

    public void Start()
    {
        var token = cancellation.Token;
        worker = Task.Run(() => Run(token));
    }

    public void Dispose()
    {
        cancellation.Cancel();

        try
        {
            worker?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
        }

        cancellation.Dispose();
    }

    private async Task Run(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = CreatePipe();

                await pipe.WaitForConnectionAsync(token);
                log("ACEhole connected.");

                await Serve(pipe, token);
                log("ACEhole disconnected.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log($"Connection error: {ex.Message}");

                try
                {
                    await Task.Delay(RetryDelay, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private NamedPipeServerStream CreatePipe()
    {
        if (OperatingSystem.IsWindows())
            return CreateLocalPipe();

        return new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    [SupportedOSPlatform("windows")]
    private NamedPipeServerStream CreateLocalPipe()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.Owner ?? throw new InvalidOperationException("The current Windows user could not be read.");
        var network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);

        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(network, PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.SetOwner(owner);

        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }

    private async Task Serve(NamedPipeServerStream pipe, CancellationToken token)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var writing = new SemaphoreSlim(1, 1);

        var encoding = new UTF8Encoding(false);
        var reader = new LineReader(pipe, MaxMessageBytes);

        async Task Send(object message)
        {
            var bytes = encoding.GetBytes(JsonSerializer.Serialize(message) + "\n");

            await writing.WaitAsync(session.Token);
            try
            {
                await pipe.WriteAsync(bytes, session.Token);
                await pipe.FlushAsync(session.Token);
            }
            finally
            {
                writing.Release();
            }
        }

        await Send(new { type = "hello", protocol = ProtocolVersion, modVersion, features = new[] { "players", "broadcast" } });

        var sending = SendStatus(Send, session.Token);
        var receiving = Receive(reader, Send, session.Token);

        await Task.WhenAny(sending, receiving);
        session.Cancel();

        try
        {
            await Task.WhenAll(sending, receiving);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
        {
        }
    }

    private async Task SendStatus(Func<object, Task> send, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var players = await readPlayers();
            if (players != null)
                await send(new { type = "players", online = players.Online, max = players.Max });

            await Task.Delay(StatusInterval, token);
        }
    }

    private async Task Receive(LineReader reader, Func<object, Task> send, CancellationToken token)
    {
        while (await reader.Read(token) is { } line)
        {
            string? type = null;
            var text = "";

            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;

                if (root.TryGetProperty("type", out var typeValue))
                    type = typeValue.GetString();

                if (root.TryGetProperty("text", out var textValue))
                    text = textValue.GetString()?.Trim() ?? "";
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                log("Ignored a message that could not be read.");
                continue;
            }

            if (type != "broadcast")
                continue;

            var ok = text.Length > 0 && text.Length <= MaxBroadcastLength && await broadcast(text);
            await send(new { type = "broadcastResult", ok });
        }
    }

    private sealed class LineReader
    {
        private readonly Stream stream;
        private readonly int limit;
        private readonly byte[] buffer = new byte[1024];
        private readonly MemoryStream line = new();

        private int start;
        private int count;

        public LineReader(Stream stream, int limit)
        {
            this.stream = stream;
            this.limit = limit;
        }

        public async Task<string?> Read(CancellationToken token)
        {
            while (true)
            {
                if (start == count)
                {
                    count = await stream.ReadAsync(buffer, token);
                    start = 0;

                    if (count == 0)
                        return null;
                }

                var end = Array.IndexOf(buffer, (byte)'\n', start, count - start);
                var length = (end < 0 ? count : end) - start;

                if (line.Length + length > limit)
                    throw new InvalidDataException("A message was too long. The connection was closed.");

                line.Write(buffer, start, length);
                start += length;

                if (end < 0)
                    continue;

                start++;
                var text = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
                line.SetLength(0);
                return text;
            }
        }
    }
}
