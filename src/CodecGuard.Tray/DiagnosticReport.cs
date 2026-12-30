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

    internal static DiagnosticReport Capture(MonitorContext app, DriverSnapshot drivers)
    {
        var settings = app.Settings;
        string tracing = app.Demo ? "Simulation" : app.Suspended ? "Suspended" :
            app.TraceAvailable ? "Active" : app.TraceRetrying ? "Retrying" : "Unavailable";
        string discovery = app.Demo ? "Simulation" : app.Suspended ? "Suspended" :
            app.InventoryReady ? "Ready" : app.DiscoveryRetrying ? "Retrying" : "Waiting";
        string recovery = app.Demo || !app.RecoveryAllowed ? "Disabled" :
            !app.HasAutomatic ? "Monitor only" : app.LegacyActive ? "Paused by another guard" :
            app.Suspended || !app.TraceAvailable || !app.InventoryReady ? "Paused" :
            app.Recovering ? "In progress" :
            app.Devices.Values.Where(d => d.RecoveryEnabled).All(d => app.CooldownUntil(d) != null)
                ? "Cooldown" : "Ready";

        var devices = new List<string>();
        var numbers = new Dictionary<object, int>();
        int Number(object key)
        {
            if (numbers.TryGetValue(key, out int number)) return number;
            number = numbers.Count + 1;
            numbers.Add(key, number);
            return number;
        }
        foreach (var device in app.Devices.Values.OrderByDescending(d => d.Connected))
        {
            string connection = device.Connected switch { true => "Connected", false => "Offline", _ => "Unconfirmed" };
            string observed = device.Latest is { } sample
                ? $"{CodecName(sample.Codec)}{Rate(sample.SampleRate)}" : "Not observed";
            string preference = device.Preferred == Codec.Unknown ? "Monitor only" : $"Prefer {CodecName(device.Preferred)}";
            devices.Add($"Device {Number(device.TimelineKey)}  ·  {connection}  ·  {observed}");
            var automatic = device.RecoveryEnabled && app.CooldownUntil(device) != null
                ? "In cooldown" : Toggle(device.RecoveryEnabled);
            devices.Add($"    {preference}  ·  Automatic recovery: {automatic}");
        }
        var timeline = Timeline(app.Activity, Number);
        int restorations = app.Activity.Count(e => e.Detail.Kind == EventKind.TraceRestored);
        return new DiagnosticReport(
            new("CodecGuard diagnostics", string.Join(Environment.NewLine,
                $"Version {ReleaseVersion(Dashboard.Build)}  ·  .NET {Environment.Version}  ·  {RuntimeInformation.ProcessArchitecture}",
                $"Windows build {Environment.OSVersion.Version.Build}")),
            new("Bluetooth hardware and drivers", drivers.Text),
            new("Monitoring", string.Join(Environment.NewLine,
                $"Trace helper: {tracing}  ·  Device discovery: {discovery}",
                $"Recovery: {recovery}  ·  Profiles: {(app.Demo ? "Temporary" : app.CanSave ? "Available" : "Read-only")}",
                $"Trace connections restored in Activity: {restorations}")),
            new("Recovery settings", string.Join(Environment.NewLine,
                $"Max attempts: {settings.Attempts}  ·  Cooldown: {settings.CooldownMinutes} min",
                $"Disconnect delay: {settings.GraceSeconds} s  ·  Reconnect delay: {settings.ReconnectSeconds} s",
                $"Exit after recovery: {Toggle(settings.ExitOnRecovery)}")),
            new("Bluetooth audio devices", string.Join(Environment.NewLine, devices.DefaultIfEmpty("No devices found"))),
            new("Event timeline (elapsed time, oldest first)",
                string.Join(Environment.NewLine, timeline.DefaultIfEmpty("No events to show"))));
    }

    // Only monotonic differences are visible. Never read the log's message, name or clock time.
    private static IEnumerable<string> Timeline(IReadOnlyList<ActivityEntry> activity, Func<object, int> number)
    {
        long? start = null;
        var scheduled = new Dictionary<object, long>();
        foreach (var entry in activity.Where(e => e.Detail.Kind != EventKind.Private).Take(30).Reverse())
        {
            var detail = entry.Detail;
            string? label = detail.Kind switch
            {
                EventKind.Connected => "Connected",
                EventKind.Disconnected => "Disconnected",
                EventKind.Negotiation => $"Negotiated {CodecName(detail.Codec)}{Rate(detail.SampleRate)}",
                EventKind.Preference => detail.Codec == Codec.Unknown ? "Monitor only" :
                    $"Prefer {CodecName(detail.Codec)}  ·  Recovery {Toggle(detail.Automatic)}",
                EventKind.Recovery when detail.Recovery is { } kind => Describe(kind),
                EventKind.TraceLost => "Trace connection lost",
                EventKind.TraceRestored => "Trace connection restored",
                EventKind.Suspended => "Monitoring suspended",
                EventKind.Resumed => "Monitoring resumed",
                EventKind.DiscoveryStopped => "Discovery stopped",
                _ => null
            };
            if (label == null) continue;
            if (entry.DeviceKey is { } key && detail.Kind == EventKind.Recovery)
            {
                label += ErrorCode(detail.Error);
                if (detail.Recovery == RecoveryEvent.Scheduled) scheduled.TryAdd(key, entry.Tick);
                else if (detail.Recovery is not (RecoveryEvent.Disconnected or RecoveryEvent.ReconnectRequested or RecoveryEvent.ReconnectRetryScheduled) &&
                    scheduled.Remove(key, out long began))
                    label += FormattableString.Invariant($"  ·  {(entry.Tick - began) / 1000d:0.0} s total");
            }
            start ??= entry.Tick;
            string elapsed = FormattableString.Invariant($"+{(entry.Tick - start.Value) / 1000d:0.0} s");
            string source = entry.DeviceKey == null ? "Monitor" : $"Device {number(entry.DeviceKey)}";
            yield return $"{elapsed}  ·  {source}  ·  {label}";
        }
    }

    // Only well-known HRESULTs are shareable. No arbitrary numbers or exception strings.
    private static string ErrorCode(int? error) => (uint?)error switch
    {
        0x80070005 or 0x80004005 or 0x8007048F or 0x80070057 or 0x80070490 or 0x8007001F or 0x88890004
            => $" (0x{error:X8})",
        _ => ""
    };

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
        RecoveryEvent.ReconnectRetryScheduled => "Reconnect rejected · Connection retry scheduled",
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
