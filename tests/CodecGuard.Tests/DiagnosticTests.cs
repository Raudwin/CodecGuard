using CodecGuard.Core;
using CodecGuard.Tray;

internal static class DiagnosticTests
{
    internal static void Run(Action<bool, string> check)
    {
        const ulong address = 0xDEADBEEF1234;
        const string privateText = "Alice@example.org\r\nC:\\Users\\Alice\\audio  DE:AD:BE:EF:12:34";
        var container = Guid.NewGuid();
        using var demo = new MonitorContext(true);
        demo.ApplyInventory([]);
        check(DiagnosticReport.Capture(demo).Text.Contains("No devices found"), "diagnostics with empty inventory");
        demo.ApplyInventory([new(address, privateText, true, container), new(address + 1, privateText, false)]);
        demo.Devices[address].Choose(Codec.Aac);
        demo.AddSample(new(address, Codec.Sbc, 44100, new DateTimeOffset(2025, 1, 1, 12, 34, 56, TimeSpan.Zero)));
        demo.Devices[address].Report(privateText);
        demo.TraceUnavailable(privateText);
        var activity = (List<ActivityEntry>)demo.Activity;
        activity.Insert(0, new(DateTimeOffset.Now, privateText, privateText, RecoveryEvent.ReconnectFailed));
        var report = DiagnosticReport.Capture(demo);
        check(report.Text.Contains("Device 1  ·  Connected  ·  SBC at 44100 Hz") &&
            report.Text.Contains("Prefer AAC") && report.Text.Contains("Device 2  ·  Offline") &&
            report.Text.Contains("Reconnect request failed"), "diagnostics include useful device and outcome data");
        string[] secrets = ["Alice", "example.org", "Users", "DE:AD", "DEADBEEF", "1234", container.ToString(),
            address.ToString(), "12:34:56", "2025-01-01", "Demo 1"];
        check(!secrets.Any(s => report.Text.Contains(s, StringComparison.OrdinalIgnoreCase)),
            "names, disambiguation suffixes, addresses, IDs, paths, errors and timestamps are excluded");
        demo.ApplyInventory([new(address, "Renamed", true, Guid.NewGuid()), new(address + 1, "", false)]);
        check(report.Text == DiagnosticReport.Capture(demo).Text, "renaming and changing container IDs cannot change output");
        activity.InsertRange(0, Enumerable.Repeat(
            new ActivityEntry(DateTimeOffset.Now, privateText, privateText, RecoveryEvent.Verified), 5));
        string recent = DiagnosticReport.Capture(demo).Text;
        check(!recent.Contains("Reconnect request failed") && recent.Split("Preferred codec verified").Length == 6,
            "only the latest five recovery events are included");
        demo.ClearActivity();
        check(!DiagnosticReport.Capture(demo).Text.Contains("Reconnect request failed"), "clear history drops recovery events");
        demo.AddSample(new(address, (Codec)1234567, 987654321, DateTimeOffset.Now));
        string unknown = DiagnosticReport.Capture(demo).Text;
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
