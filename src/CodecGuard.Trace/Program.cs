using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Channels;
using CodecGuard.Core;

namespace CodecGuard.Trace;

internal static class Program
{
    private static async Task<int> Main()
    {
        // This helper only runs from the administrator-installed location.
        if (!string.Equals(Environment.ProcessPath, PipePeer.HelperPath, StringComparison.OrdinalIgnoreCase)) return 1;
        int phase = 2;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 1;
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.Read | PipeAccessRights.Synchronize,
                AccessControlType.Allow));
            using var pipe = NamedPipeServerStreamAcl.Create(PipePeer.PipeName, PipeDirection.Out, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 4096, acl);
            phase = 3;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await pipe.WaitForConnectionAsync(timeout.Token);
            phase = 4;
            using var tray = PipePeer.Verify(pipe);
            using var lifetime = new CancellationTokenSource();
            tray.EnableRaisingEvents = true;
            tray.Exited += (_, _) => lifetime.Cancel();
            if (tray.HasExited) return 0;

            phase = 5;
            var events = Channel.CreateBounded<Negotiation>(32);
            using var trace = BluetoothTrace.Start(e => events.Writer.TryWrite(e),
                error => events.Writer.TryComplete(new IOException(error)));
            phase = 6;
            await pipe.WriteAsync(TraceProtocol.Ready.ToArray(), lifetime.Token);
            await foreach (var sample in events.Reader.ReadAllAsync(lifetime.Token))
                await pipe.WriteAsync(TraceProtocol.Encode(sample), lifetime.Token);
            return 0;
        }
        catch (OperationCanceledException) { return 0; }
        catch (Exception) { return phase; }
    }
}
