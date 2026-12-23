using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Fliquora.Core.Services;

/// <summary>One tray process per user; later launches forward their selection to it.</summary>
public sealed class SingleInstanceService : IDisposable
{
    private readonly string _name;
    private readonly CancellationTokenSource _stop = new();
    private Mutex? _mutex;
    private bool _ownsMutex;
    public SingleInstanceService(string? scope = null) => _name = "Fliquora.Windows." + (scope ?? WindowsIdentity.GetCurrent().User!.Value);

    public bool Start(string[] args, Action<string[]> received, Func<string?>? updateBlockReason = null)
    {
        // Keep a named kernel-object handle alive; no thread-affine mutex ownership is needed.
        _mutex = new Mutex(false, "Local\\" + _name, out _ownsMutex);
        if (!_ownsMutex)
        {
            using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.Out);
            pipe.Connect(3000);
            using var writer = new StreamWriter(pipe) { AutoFlush = true };
            writer.WriteLine(JsonSerializer.Serialize(args));
            return false;
        }
        _ = ListenAsync(received, updateBlockReason);
        return true;
    }

    private async Task ListenAsync(Action<string[]> received, Func<string?>? updateBlockReason)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var reader = new StreamReader(pipe);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                string? json = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
                if (json is { Length: < 1048576 } && JsonSerializer.Deserialize<string[]>(json) is { } args)
                {
                    if (args is ["--update-status"])
                    {
                        using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                        await writer.WriteLineAsync(JsonSerializer.Serialize(updateBlockReason?.Invoke()).AsMemory(), timeout.Token).ConfigureAwait(false);
                    }
                    else received(args);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (JsonException) { }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _ownsMutex = false;
        _mutex?.Dispose();
    }
}

