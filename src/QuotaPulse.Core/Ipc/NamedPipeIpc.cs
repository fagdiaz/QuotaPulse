using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.Core.Ipc;

public sealed record ServiceHealthInfo(
    bool IsRunning,
    int? Pid,
    DateTimeOffset? StartedAtUtc,
    long UptimeSeconds,
    string Version,
    string? ExecutablePath,
    DateTimeOffset? NextScheduledCheckUtc,
    bool AutostartEnabled);

public sealed record IpcRequest(
    string Command,
    int? PauseMinutes = null,
    bool? ResetCircuitBreaker = null,
    PoolTarget Target = PoolTarget.All,
    QuotaPulseConfig? UpdatedConfig = null);

public sealed record IpcResponse(
    bool Success,
    string Message,
    QuotaPulseState? State = null,
    QuotaPulseConfig? Config = null,
    int? ResidentPid = null,
    ServiceHealthInfo? ServiceHealth = null);

public static class IpcPipeName
{
    // Identidad Windows actual -> deriva nombre de Named Pipe único por SID -> aísla sesiones de usuario
    public static string ForCurrentUser(string? overridePipeName = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePipeName))
        {
            return overridePipeName.Trim();
        }

        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? Environment.UserName;
        var safeSid = new string(sid.Where(char.IsLetterOrDigit).ToArray());
        return $"QuotaPulse.{safeSid}";
    }

    // Identidad Windows actual -> deriva nombre de Mutex local -> impide servicios duplicados
    public static string MutexForCurrentUser(string? overrideName = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideName))
        {
            return overrideName.Trim();
        }

        return $@"Local\{ForCurrentUser()}.ResidentMutex";
    }

    // Identidad Windows actual -> deriva Mutex separado para ventana visual -> no bloquea el servicio
    public static string UiMutexForCurrentUser(string? overrideName = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideName))
        {
            return overrideName.Trim();
        }

        return $@"Local\{ForCurrentUser()}.UiMutex";
    }
}

public sealed class ResidentIpcServer : IAsyncDisposable
{
    public const int MaxPayloadBytes = 65_536;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _pipeName;
    private readonly Func<IpcRequest, CancellationToken, Task<IpcResponse>> _handler;
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenLoopTask;

    public ResidentIpcServer(
        string pipeName,
        Func<IpcRequest, CancellationToken, Task<IpcResponse>> handler)
    {
        _pipeName = pipeName;
        _handler = handler;
    }

    // Arranque del residente -> abre ciclo asíncrono de escucha en Named Pipe -> atiende clientes locales
    public void Start()
    {
        if (_listenLoopTask is not null)
        {
            return;
        }

        _listenLoopTask = Task.Run(() => ListenLoopAsync(_cts.Token), _cts.Token);
    }

    // Loop de aceptación -> acepta conexiones CurrentUserOnly y despacha sin bloquear -> maneja concurrencia
    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                var connectedPipe = server;
                server = null;
                _ = Task.Run(() => HandleClientAsync(connectedPipe, ct), ct);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch
            {
                server?.Dispose();
                try
                {
                    await Task.Delay(250, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    // Conexión entrante -> lee hasta 64KB en <=5s y despacha con timeout acorde al comando -> cierra pipe
    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe.ConfigureAwait(false))
        {
            try
            {
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(TimeSpan.FromSeconds(5));
                var line = await ReadBoundedLineAsync(pipe, MaxPayloadBytes, readCts.Token).ConfigureAwait(false);

                IpcResponse response;
                if (line is null)
                {
                    response = new IpcResponse(false, "Payload IPC vacío o excede el límite seguro de 64 KB.");
                    using var abortWriteCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                    var errPayload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(response, JsonOptions) + "\n");
                    await pipe.WriteAsync(errPayload, abortWriteCts.Token).ConfigureAwait(false);
                    return;
                }

                var req = JsonSerializer.Deserialize<IpcRequest>(line, JsonOptions);
                if (req is null || string.IsNullOrWhiteSpace(req.Command))
                {
                    response = new IpcResponse(false, "Solicitud IPC inválida.");
                }
                else
                {
                    var handlerBudget = string.Equals(req.Command, "pulse-now", StringComparison.OrdinalIgnoreCase)
                        ? TimeSpan.FromSeconds(150)
                        : TimeSpan.FromSeconds(30);
                    using var handlerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    handlerCts.CancelAfter(handlerBudget);
                    response = await _handler(req, handlerCts.Token).ConfigureAwait(false);
                }

                using var writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                writeCts.CancelAfter(TimeSpan.FromSeconds(5));
                var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(response, JsonOptions) + "\n");
                await pipe.WriteAsync(payload, writeCts.Token).ConfigureAwait(false);
            }
            catch
            {
                // Cliente desconectado, timeout o payload malformado; no afecta el servidor.
            }
        }
    }

    // Stream de pipe -> lee bytes hasta '\n' con techo estricto maxBytes -> previene agotamiento de memoria
    private static async Task<string?> ReadBoundedLineAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[1024];
        while (ms.Length <= maxBytes)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            var newlineIndex = Array.IndexOf(buffer, (byte)'\n', 0, read);
            if (newlineIndex >= 0)
            {
                if (ms.Length + newlineIndex > maxBytes)
                {
                    return null;
                }

                ms.Write(buffer, 0, newlineIndex);
                return Encoding.UTF8.GetString(ms.ToArray());
            }

            ms.Write(buffer, 0, read);
            if (ms.Length > maxBytes)
            {
                return null;
            }
        }

        return ms.Length > 0 && ms.Length <= maxBytes
            ? Encoding.UTF8.GetString(ms.ToArray())
            : null;
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_listenLoopTask is not null)
        {
            try
            {
                await _listenLoopTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Ignorar cancelación al detener servidor IPC.
            }
        }

        _cts.Dispose();
    }
}

public static class ResidentIpcClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    // Comando IPC local -> conecta al Named Pipe del usuario con timeouts acotados -> IpcResponse o null si offline
    public static async Task<IpcResponse?> SendAsync(
        string pipeName,
        IpcRequest request,
        int connectTimeoutMs = 2000,
        int readTimeoutSeconds = 35,
        CancellationToken cancellationToken = default)
    {
        await using var client = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        try
        {
            await client.ConnectAsync(connectTimeoutMs, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        try
        {
            using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ioCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(readTimeoutSeconds, 5, 180)));

            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, JsonOptions) + "\n");
            await client.WriteAsync(bytes, ioCts.Token).ConfigureAwait(false);

            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
            var line = await reader.ReadLineAsync(ioCts.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(line))
            {
                return new IpcResponse(false, "El residente cerró la conexión sin respuesta.");
            }

            return JsonSerializer.Deserialize<IpcResponse>(line, JsonOptions);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new IpcResponse(false, "Timeout esperando respuesta IPC del residente.");
        }
        catch (IOException ex)
        {
            return new IpcResponse(false, $"Error de comunicación IPC con el residente: {ex.Message}");
        }
    }
}
