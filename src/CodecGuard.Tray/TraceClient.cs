using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using CodecGuard.Core;

namespace CodecGuard.Tray;

internal sealed class TraceClient : IDisposable
{
    private readonly CancellationTokenSource stop = new();

    internal void Start(Action ready, Action<Negotiation> publish, Action<string> stopped)
    {
        var token = stop.Token;
        _ = Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 3 && !token.IsCancellationRequested; attempt++)
            {
                try
                {
                    if (attempt > 0) await Task.Delay(TimeSpan.FromSeconds(3 * attempt), token);
                    using var pipe = new NamedPipeClientStream(".", PipePeer.PipeName, PipeDirection.In,
                        PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(12));
                    using var launch = Process.Start(new ProcessStartInfo
                    {
                        FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
                        Arguments = "/Run /TN \"CodecGuard Trace\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    }) ?? throw new IOException("Cannot start the trace task.");
                    await launch.WaitForExitAsync(timeout.Token);
                    if (launch.ExitCode != 0) throw new IOException("The CodecGuard Trace task was not available.");
                    await pipe.ConnectAsync(timeout.Token);
                    using var peer = PipePeer.Verify(pipe);
                    var record = new byte[TraceProtocol.Length];
                    await pipe.ReadExactlyAsync(record.AsMemory(0, 4), timeout.Token);
                    if (!record.AsSpan(0, 4).SequenceEqual(TraceProtocol.Ready))
                        throw new InvalidDataException("Incompatible trace helper.");
                    timeout.CancelAfter(Timeout.Infinite);
                    ready();
                    while (!token.IsCancellationRequested)
                    {
                        await pipe.ReadExactlyAsync(record, token);
                        publish(TraceProtocol.Decode(record));
                    }
                }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested) return;
                    stopped(ex.Message);
                }
            }
        });
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
