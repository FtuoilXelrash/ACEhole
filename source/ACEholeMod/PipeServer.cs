using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace ACEholeMod;

public record ModReply(bool Ok, string? Error = null, object? Data = null);

public record ModRequest(string Action, string? Name = null, string? Text = null, string? Minutes = null);

public sealed class PipeServer : IDisposable
{
    public const int ProtocolVersion = 3;
    public const int MaxBroadcastLength = 500;
    public const int MaxMessageBytes = 4096;

    private const int ErrorPipeLocal = 229;

    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string pipeName;
    private readonly string modVersion;
    private readonly string? key;
    private readonly Func<Task<object?>> readStatus;
    private readonly Func<ModRequest, Task<ModReply>> handle;
    private readonly Action<string> log;
    private readonly CancellationTokenSource cancellation = new();

    private Task? worker;

    public PipeServer(string pipeName, string modVersion, string? key, Func<Task<object?>> readStatus,
        Func<ModRequest, Task<ModReply>> handle, Action<string> log)
    {
        this.pipeName = pipeName;
        this.modVersion = modVersion;
        this.key = key;
        this.readStatus = readStatus;
        this.handle = handle;
        this.log = log;
    }

    public static string Prove(string key, string challenge)
    {
        return Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(challenge)));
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
    }

    private async Task Run(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = CreatePipe();

                await pipe.WaitForConnectionAsync(token);

                if (OperatingSystem.IsWindows() && !IsLocalClient(pipe))
                {
                    log("Refused a connection that did not come directly from this machine.");
                    pipe.Dispose();
                    await Task.Delay(RetryDelay, token);
                    continue;
                }

                await Serve(pipe, token);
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

    [SupportedOSPlatform("windows")]
    private static bool IsLocalClient(NamedPipeServerStream pipe)
    {
        var computer = new char[256];

        return !GetNamedPipeClientComputerName(pipe.SafePipeHandle, computer, (uint)(computer.Length * sizeof(char))) &&
               Marshal.GetLastWin32Error() == ErrorPipeLocal;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientComputerName(SafeHandle pipe, [Out] char[] computerName, uint bufferLength);

    private async Task Serve(NamedPipeServerStream pipe, CancellationToken token)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
        var writing = new SemaphoreSlim(1, 1);
        var encoding = new UTF8Encoding(false);
        var reader = new LineReader(pipe, MaxMessageBytes);

        async Task Send(object message)
        {
            var bytes = encoding.GetBytes(JsonSerializer.Serialize(message, Json) + "\n");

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

        if (!await SignIn(reader, Send, session.Token))
        {
            await Task.Delay(RetryDelay, token);
            return;
        }

        log("ACEhole connected.");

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

        log("ACEhole disconnected.");
    }

    private async Task<bool> SignIn(LineReader reader, Func<object, Task> send, CancellationToken token)
    {
        var challenge = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        await send(new { type = "hello", protocol = ProtocolVersion, modVersion, challenge });

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(SignInTimeout);

        string? line;
        try
        {
            line = await reader.Read(limit.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            log("A connection did not sign in and was closed.");
            return false;
        }

        if (line == null)
            return false;

        var message = Parse(line);
        var proof = Text(message, "proof");
        var ok = !string.IsNullOrEmpty(key) && proof != null && Text(message, "type") == "auth" &&
                 CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(proof), Encoding.UTF8.GetBytes(Prove(key, challenge)));

        var error = ok ? null : string.IsNullOrEmpty(key)
            ? "The server was not started by ACEhole, so the mod accepts no connections."
            : "The mod did not accept ACEhole's key. Restart the server from ACEhole.";

        await send(new { type = "auth", ok, error });

        if (!ok)
            log("Refused a connection that could not sign in.");

        return ok;
    }

    private async Task SendStatus(Func<object, Task> send, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var status = await readStatus().WaitAsync(token);
            if (status != null)
                await send(new { type = "status", status });

            await Task.Delay(StatusInterval, token);
        }
    }

    private async Task Receive(LineReader reader, Func<object, Task> send, CancellationToken token)
    {
        while (await reader.Read(token) is { } line)
        {
            var message = Parse(line);

            if (Text(message, "type") != "request")
            {
                log("Ignored a message that could not be read.");
                continue;
            }

            var id = Text(message, "id");
            var action = Text(message, "action") ?? "";
            var text = Text(message, "text")?.Trim();
            ModReply reply;

            if (action == "broadcast" && (string.IsNullOrEmpty(text) || text.Length > MaxBroadcastLength))
                reply = new ModReply(false, $"A message must be 1 to {MaxBroadcastLength} characters.");
            else
            {
                try
                {
                    reply = await handle(new ModRequest(action, Text(message, "name"), text, Text(message, "minutes"))).WaitAsync(token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log($"The request '{action}' failed: {ex.Message}");
                    reply = new ModReply(false, ex.Message);
                }
            }

            await send(new { type = "response", id, ok = reply.Ok, error = reply.Error, data = reply.Data });
        }
    }

    private static Dictionary<string, string> Parse(string line)
    {
        var values = new Dictionary<string, string>();

        try
        {
            using var document = JsonDocument.Parse(line);

            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                        values[property.Name] = property.Value.GetString()!;
                }
            }
        }
        catch (JsonException)
        {
        }

        return values;
    }

    private static string? Text(Dictionary<string, string> message, string name)
    {
        return message.TryGetValue(name, out var value) ? value : null;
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
