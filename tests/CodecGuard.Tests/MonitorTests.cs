using CodecGuard.Core;
using CodecGuard.Tray;

internal static class MonitorTests
{
    internal static void Run(Action<bool, string> check)
    {
        int launches = 0;
        using var retry = new MonitorRetry(() => launches++);
        check(!retry.Pending && retry.Schedule(0) == 3 && retry.Schedule(1) == 3,
            "duplicate failure schedules a single retry");
        var delays = new List<int>();
        for (int i = 1; i <= 8; i++)
        {
            retry.Ready(i * 1000);
            delays.Add(retry.Schedule(i * 1000 + 1));
        }
        check(delays.SequenceEqual([6, 15, 30, 60, 120, 300, 300, 300]),
            "repeated helper failures back off without permanently stopping");
        retry.Ready(10000);
        retry.Ready(69000);
        check(!retry.Pending && retry.Schedule(70000) == 3, "stable monitoring resets backoff");
        retry.Stop();
        check(!retry.Pending && launches == 0, "suspend cancels the pending retry");

        using var app = new MonitorContext(demo: true);
        var device = app.Devices[1];
        var now = DateTimeOffset.Now;
        app.TraceReady();
        app.TraceUnavailable("Simulated pipe closure");
        check(!app.TraceAvailable && device.Latest == null, "lost helper invalidates the displayed codec");
        app.LiveSample(new(1, Codec.Aac, 48000, now));
        check(device.Latest == null, "ignores events while tracing is down");
        app.TraceReady();
        check(app.Activity[0].Message.Contains("restored") && app.Activity[1].Message.Contains("interrupted"),
            "activity records interruptions and restoration");
        app.LiveSample(new(1, Codec.Sbc, 44100, now));
        check(device.Latest?.Codec == Codec.Sbc, "events resume after trace reconnection");
        app.SuspendMonitoring();
        app.LiveSample(new(1, Codec.Aac, 48000, now.AddSeconds(1)));
        check(device.Latest?.Codec == Codec.Sbc, "no codec updates during suspend");
        app.ResumeMonitoring(now.AddSeconds(2));
        app.LiveSample(new(1, Codec.Sbc, 44100, now.AddSeconds(1)));
        check(device.Latest == null, "resume clears stale state and rejects queued pre-sleep events");
        app.LiveSample(new(1, Codec.Aac, 48000, now.AddSeconds(3)));
        check(device.Latest?.Codec == Codec.Aac && !app.Recovering,
            "fresh post-resume events can update the device");
        var report = DiagnosticReport.Capture(app, DriverSnapshot.Simulation).Text;
        check(report.Contains("Trace connections restored in Activity: 1") &&
            report.Contains("Trace connection lost") && report.Contains("Monitoring resumed") &&
            report.Contains("Negotiated AAC at 48000 Hz") && !report.Contains("Simulated pipe closure"),
            "monitor reports trace restoration and resume without free-form helper errors");
    }
}
