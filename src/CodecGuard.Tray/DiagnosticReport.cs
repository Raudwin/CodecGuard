using CodecGuard.Core;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CodecGuard.Tray;

// Only the finished text survives capture. Never serialize the monitor, devices, activity
// or settings objects. Even a friendly name or exception message can contain personal data.
internal sealed class DiagnosticReport
{
    internal sealed record Section(string Heading, string Body)
    {
        public override string ToString() => Heading + Environment.NewLine + Body;
    }

    internal IReadOnlyList<Section> Sections { get; }
    internal string Text { get; }

    private DiagnosticReport(params Section[] sections)
    {
        Sections = Array.AsReadOnly(sections);
        Text = string.Join(Environment.NewLine + Environment.NewLine, Sections) + Environment.NewLine;
    }

    internal static DiagnosticReport Capture(MonitorContext app)
    {
        var settings = app.Settings;
        string tracing = app.Demo ? "Simulation" : app.Suspended ? "Suspended" :
            app.TraceAvailable ? "Active" : app.TraceRetrying ? "Retrying" : "Unavailable";
        string discovery = app.Demo ? "Simulation" : app.Suspended ? "Suspended" :
            app.InventoryReady ? "Ready" : app.DiscoveryRetrying ? "Retrying" : "Waiting";
        string recovery = app.Demo || !app.RecoveryAllowed ? "Disabled" :
            !app.HasAutomatic ? "Monitor only" : app.LegacyActive ? "Paused by another guard" :
            app.Suspended || !app.TraceAvailable || !app.InventoryReady ? "Paused" :
            app.Recovering ? "In progress" : "Ready";

        var devices = new List<string>();
        int index = 0;
        foreach (var device in app.Devices.Values.OrderByDescending(d => d.Connected))
        {
            string connection = device.Connected switch { true => "Connected", false => "Offline", _ => "Unconfirmed" };
            string observed = device.Latest is { } sample
                ? $"{CodecName(sample.Codec)}{Rate(sample.SampleRate)}" : "Not observed";
            string preference = device.Preferred == Codec.Unknown ? "Monitor only" : $"Prefer {CodecName(device.Preferred)}";
            devices.Add($"Device {++index}  ·  {connection}  ·  {observed}");
            devices.Add($"    {preference}  ·  Automatic recovery: {Toggle(device.RecoveryEnabled)}");
        }
        var events = app.Activity.Select(entry => entry.RecoveryEvent).OfType<RecoveryEvent>().Take(5).Select(Describe);
        return new DiagnosticReport(
            new("CodecGuard diagnostics", string.Join(Environment.NewLine,
                $"Version {ReleaseVersion(Dashboard.Build)}  ·  .NET {Environment.Version}  ·  {RuntimeInformation.ProcessArchitecture}",
                $"Windows build {Environment.OSVersion.Version.Build}")),
            new("Monitoring", string.Join(Environment.NewLine,
                $"Trace helper: {tracing}  ·  Device discovery: {discovery}",
                $"Recovery: {recovery}  ·  Profiles: {(app.Demo ? "Temporary" : app.CanSave ? "Available" : "Read-only")}")),
            new("Recovery settings", string.Join(Environment.NewLine,
                $"Max attempts: {settings.Attempts}  ·  Cooldown: {settings.CooldownMinutes} min",
                $"Disconnect delay: {settings.GraceSeconds} s  ·  Reconnect delay: {settings.ReconnectSeconds} s",
                $"Exit after recovery: {Toggle(settings.ExitOnRecovery)}")),
            new("Bluetooth audio devices", string.Join(Environment.NewLine, devices.DefaultIfEmpty("No devices found"))),
            new("Recent recovery events (newest first)",
                string.Join(Environment.NewLine, events.DefaultIfEmpty("No recovery events in Activity"))));
    }

    // Informational versions can contain arbitrary local tags and source metadata.
    internal static string ReleaseVersion(string build) =>
        Regex.Match(build, @"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}(?:-(?:alpha|beta|rc)\.[0-9]{1,5})?(?=\+|\z)")
            is { Success: true } match ? match.Value : "custom";

    private static string Toggle(bool value) => value ? "On" : "Off";

    private static string CodecName(Codec codec) => codec switch
    {
        Codec.Aac => "AAC", Codec.Sbc => "SBC", _ => "Unknown codec"
    };

    private static string Rate(int hz) => hz switch
    {
        16000 or 22050 or 24000 or 32000 or 44100 or 48000 or 88200 or 96000 or 176400 or 192000 => $" at {hz} Hz",
        _ => ""
    };

    internal static string Describe(RecoveryEvent kind) => kind switch
    {
        RecoveryEvent.Scheduled => "Retry scheduled",
        RecoveryEvent.Disconnected => "Disconnect requested",
        RecoveryEvent.ReconnectRequested => "Reconnect requested",
        RecoveryEvent.Verified => "Preferred codec verified",
        RecoveryEvent.Canceled => "Retry canceled",
        RecoveryEvent.Skipped => "Retry skipped",
        RecoveryEvent.Cooldown => "Cooldown active",
        RecoveryEvent.ControlUnavailable => "Audio control unavailable or blocked",
        RecoveryEvent.ReconnectFailed => "Reconnect request failed",
        RecoveryEvent.ConfirmationTimeout => "Codec confirmation timed out",
        RecoveryEvent.RetryLimit => "Retry limit reached",
        _ => "Unknown recovery event"
    };

    internal bool TrySave(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            File.WriteAllText(path, Text);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
