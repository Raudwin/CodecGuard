using CodecGuard.Core;
using CodecGuard.Tray;

internal static class DiagnosticTests
{
    internal static void Run(Action<bool, string> check)
    {
        const ulong address = 0xDEADBEEF1234;
        const string privateText = "Alice@example.org\r\nC:\\Users\\Alice\\audio  DE:AD:BE:EF:12:34";
        check(DriverSnapshot.Radio("Mediatek Inc.", [@"USB\VID_13D3&PID_3622&REV_0100&MI_00"], "1.1042.0.499")
            == "Adapter: MediaTek USB 13D3:3622  ·  Driver: 1.1042.0.499",
            "USB model and numeric driver version only");
        check(DriverSnapshot.Radio("Intel Corporation", [@"PCI\VEN_8086&DEV_123A&SUBSYS_12345678"], "2.3.4.5")
            == "Adapter: Intel PCI 8086:123A  ·  Driver: 2.3.4.5",
            "PCI subsystem and revision are suppressed");
        check(DriverSnapshot.Radio("Intel " + privateText,
            [@"USB\VID_1234&PID_BEEF\Alice", @"BTHENUM\DEV_DEADBEEF1234", privateText], "1.2.3.4" + privateText)
            == "Adapter: Unknown vendor  ·  Driver: Unavailable", "reject instance paths, custom vendor and version strings");
        check(DriverSnapshot.A2dpVersion("10.0.26100.10068 (" + privateText + ")") == "10.0.26100.10068" &&
            DriverSnapshot.A2dpVersion(privateText) == "Unavailable", "A2DP excludes free-form build strings");
        check(DriverSnapshot.ReadAsync(new CancellationToken(true)).GetAwaiter().GetResult() == DriverSnapshot.Unavailable,
            "cancelled lookups return no hardware data");
        var container = Guid.NewGuid();
        using var demo = new MonitorContext(true);
        demo.ApplyInventory([]);
        check(DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text.Contains("No devices found"), "diagnostics with empty inventory");
        demo.ApplyInventory([new(address, privateText, true, container), new(address + 1, privateText, false)]);
        demo.Devices[address].Choose(Codec.Aac);
        demo.AddSample(new(address, Codec.Sbc, 44100, new DateTimeOffset(2025, 1, 1, 12, 34, 56, TimeSpan.Zero)));
        demo.Devices[address].Report(privateText);
        demo.TraceUnavailable(privateText);
        var activity = (List<ActivityEntry>)demo.Activity;
        var key = demo.Devices[address].TimelineKey;
        long tick = Environment.TickCount64;
        ActivityEntry Entry(long ms, TimelineEvent detail, object? device = null) =>
            new(DateTimeOffset.Now, privateText, privateText, device ?? key, tick + ms, detail);
        activity.Insert(0, Entry(100, new(EventKind.Recovery, Recovery: RecoveryEvent.ReconnectFailed)));
        var report = DiagnosticReport.Capture(demo, DriverSnapshot.Simulation);
        check(report.Text.Contains("Device 1  ·  Connected  ·  SBC at 44100 Hz") &&
            report.Text.Contains("Target · AAC") && report.Text.Contains("Device 2  ·  Offline") &&
            report.Text.Contains("Reconnect request failed"), "diagnostics include useful device and outcome data");
        string[] secrets = ["Alice", "example.org", "Users", "DE:AD", "DEADBEEF", "1234", container.ToString(),
            address.ToString(), "12:34:56", "2025-01-01", "Demo 1"];
        check(!secrets.Any(s => report.Text.Contains(s, StringComparison.OrdinalIgnoreCase)),
            "names, disambiguation suffixes, addresses, IDs, paths, errors and timestamps are excluded");
        demo.ApplyInventory([new(address, "Renamed", true, Guid.NewGuid()), new(address + 1, "", false)]);
        check(report.Text == DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text, "renaming and changing container IDs cannot change output");
        activity.InsertRange(0, Enumerable.Repeat(
            Entry(200, new(EventKind.Recovery, Recovery: RecoveryEvent.Verified)), 30));
        string recent = DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text;
        check(!recent.Contains("Reconnect request failed") && recent.Split("Preferred codec verified").Length == 31,
            "only the latest 30 safe events are included");
        demo.ClearActivity();
        check(DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text.Contains("No events to show"), "clear history drops timeline");
        var other = demo.Devices[address + 1].TimelineKey;
        activity.AddRange([
            Entry(10200, new(EventKind.Recovery, Recovery: RecoveryEvent.Verified)),
            Entry(10000, new(EventKind.Negotiation, Codec.Aac, 48000)),
            Entry(9000, new(EventKind.Recovery, Recovery: RecoveryEvent.ReconnectRequested)),
            Entry(6000, new(EventKind.Recovery, Recovery: RecoveryEvent.ReconnectRetryScheduled,
                Error: unchecked((int)0x80004005))),
            Entry(4000, new(EventKind.Recovery, Recovery: RecoveryEvent.Disconnected)),
            Entry(2500, new(EventKind.Recovery, Recovery: RecoveryEvent.ReconnectFailed,
                Error: unchecked((int)0x80070005)), other),
            Entry(2000, new(EventKind.Recovery, Recovery: RecoveryEvent.Skipped,
                Error: unchecked((int)0xDEADBEEF)), other),
            Entry(0, new(EventKind.Recovery, Recovery: RecoveryEvent.Scheduled)),
            Entry(0, new(EventKind.Negotiation, Codec.Sbc, 44100)),
            Entry(-1000, default)
        ]);
        string timeline = DiagnosticReport.Capture(demo, DriverSnapshot.Unavailable).Sections.Last().Body;
        check(timeline.StartsWith("+0.0 s  ·  Device 1  ·  Negotiated SBC at 44100 Hz") &&
            timeline.Contains("+2.5 s  ·  Device 2  ·  Reconnect request failed (0x80070005)") &&
            timeline.EndsWith("+10.2 s  ·  Device 1  ·  Preferred codec verified  ·  10.2 s total"),
            "timeline isolates devices, orders by observation and measures recovery with elapsed time");
        check(!secrets.Any(s => timeline.Contains(s, StringComparison.OrdinalIgnoreCase)) &&
            !timeline.Contains("DEADBEEF") && timeline.Contains("Connection retry scheduled (0x80004005)") && timeline.Split(Environment.NewLine).Length == 9,
            "private events, raw errors, unknown codes and absolute timestamps are omitted");
        demo.ClearActivity();
        demo.AddSample(new(address, (Codec)1234567, 987654321, DateTimeOffset.Now));
        string unknown = DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text;
        check(unknown.Contains("Unknown codec") && !unknown.Contains("987654321") && !unknown.Contains("1234567"),
            "unexpected numeric codec and rate data do not pass through");
        check(DiagnosticReport.ReleaseVersion("1.2.3-beta.42+" + privateText) == "1.2.3-beta.42" &&
            DiagnosticReport.ReleaseVersion("1.2.3-Alice") == "custom", "untrusted build metadata is excluded");
        check(Enum.GetValues<RecoveryEvent>().All(kind => DiagnosticReport.Describe(kind) != "Unknown recovery event"),
            "all recovery categories have safe descriptions");
        check(!report.TrySave(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")),
            "diagnostics cannot overwrite a non-text settings file");
    }
}
