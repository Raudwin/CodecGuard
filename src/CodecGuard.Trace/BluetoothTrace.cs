using CodecGuard.Core;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace CodecGuard.Trace;

internal static class BluetoothTrace
{
    private static readonly Guid Provider = new("8776ad1e-5022-4451-a566-f47e708b9075");

    public static void Subscribe(TraceEventSource source, Action<Negotiation> publish)
    {
        source.Dynamic.All += e =>
        {
            if (e.ProviderGuid != Provider || e.EventName != "AvdtpSetConfigInfo") return;

            bool Read(string name, out ulong value) =>
                ulong.TryParse(e.PayloadByName(name)?.ToString(), out value);

            if (Read("BTDeviceAddressRemote", out var address) &&
                Read("ResultCode", out var result) &&
                Read("A2dpStandardCodecId", out var codec) &&
                Read("SampleRate", out var rate) &&
                Negotiation.FromEvent(address, result, codec, rate, e.TimeStamp) is { } sample)
                publish(sample);
        };
    }

    public static TraceEventSession Start(Action<Negotiation> publish, Action<string> stopped)
    {
        var session = new TraceEventSession("CodecGuard-A2DP", TraceEventSessionOptions.Create)
        {
            StopOnDispose = true
        };
        try
        {
            var source = session.Source;
            Subscribe(source, publish);
            session.EnableProvider(Provider, TraceEventLevel.Verbose, matchAnyKeywords: 0);
            _ = Task.Run(() =>
            {
                try { source.Process(); }
                catch (Exception ex) { stopped(ex.Message); return; }
                stopped("Trace ended.");
            });
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }
}
