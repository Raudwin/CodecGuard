using CodecGuard.Core;
using CodecGuard.Trace;
using CodecGuard.Tray;

internal static class CodecTests
{
    internal static void Run(Action<bool, string> check)
    {
        bool experimental = CodecCatalog.Experimental;
        check(Enum.GetValues<Codec>().Length == (experimental ? 8 : 3) &&
            TraceProtocol.Ready.SequenceEqual(experimental ? "CGX1"u8 : "CG01"u8) &&
            ProfileStore.FileName == (experimental ? "profiles.experimental.json" : "profiles.json"),
            experimental ? "experimental catalog, handshake and profiles" : "standard catalog, handshake and profiles");

        var start = DateTimeOffset.UtcNow;
        Negotiation? Decode(object? vendor, object? code, int standard = 255, int result = 0) =>
            BluetoothTrace.Decode(field => field switch
            {
                "BTDeviceAddressRemote" => 1UL,
                "ResultCode" => result,
                "A2dpStandardCodecId" => standard,
                "A2dpVendorId" => vendor,
                "A2dpVendorCodecId" => code,
                "SampleRate" => 96000,
                _ => null
            }, start);

        check(Decode(null, 1)?.Codec == Codec.Unknown && Decode(79, null)?.Codec == Codec.Unknown &&
            Decode(-1, 1)?.Codec == Codec.Unknown && Decode("bad", 1)?.Codec == Codec.Unknown &&
            Decode(0x10000004fUL, 1)?.Codec == Codec.Unknown && Decode(79, 0x10001)?.Codec == Codec.Unknown &&
            Decode(79, 0x24)?.Codec == Codec.Unknown && Decode(79, 1, 4)?.Codec == Codec.Unknown,
            "missing, malformed, oversized and mismatched codec IDs stay unknown");
        check(Decode(79, 1, 0)?.Codec == Codec.Sbc && Decode(79, 1, 2)?.Codec == Codec.Aac &&
            Decode(79, 1, result: 1) == null, "standard IDs and failed negotiations take priority");
        check(DiagnosticReport.ReleaseVersion("0.1.0-experimental.1+local") == "0.1.0-experimental.1" &&
            DiagnosticReport.ReleaseVersion("0.1.0-experimental.foo") == "custom",
            "experimental diagnostics use a numeric release identifier");

        (int Vendor, int Id, string Label)[] cases =
        [
            (79, 1, "aptX"), (215, 36, "aptX HD"), (10, 2, "aptX LL"),
            (215, 2, "aptX LL"), (215, 173, "aptX Adaptive"), (301, 170, "LDAC")
        ];
        var temp = Directory.CreateTempSubdirectory("CodecCatalog-");
        try
        {
            string path = Path.Combine(temp.FullName, ProfileStore.FileName);
            foreach (var (vendor, id, label) in cases)
            {
                var sample = Decode(vendor, id)!.Value;
                var target = sample.Codec;
                check((experimental ? target.Label() == label : target == Codec.Unknown) &&
                    TraceProtocol.Decode(TraceProtocol.Encode(sample)) == sample, $"codec mapping and pipe for {label}");
                if (!experimental) continue;
                var store = new ProfileStore(path);
                store.Save(1, target);
                using var item = new DeviceMenu("Test", 1, store);
                item.UpdateDevice("Test", true);
                check(!item.RecoveryEnabled && item.Preferred == target && !item.NeedsRetry,
                    $"{label} preference starts passive");
                item.ConfirmRecovery = () => true;
                item.ToggleRecovery();
                check(item.RetryLabel == $"Reconnect for {label}" && item.NeedsRetry &&
                    new ProfileStore(path).RecoveryEnabled(1), $"{label} opt-in and manual retry");
                item.Choose(Codec.Aac);
                check(!new ProfileStore(path).RecoveryEnabled(1), $"{label} consent cleared on target change");

                int disconnects = 0, reconnects = 0, successes = 0;
                var engine = new RecoveryEngine(device =>
                {
                    if (device != 1) throw new Exception("Wrong device");
                    disconnects++;
                    return () => reconnects++;
                }, (_, _) => { });
                engine.Recovered += _ => successes++;
                engine.Observe(sample with { Codec = Codec.Unknown }, target, start);
                check(!engine.Pending, $"unknown input cannot trigger {label} recovery");
                engine.Observe(new(1, Codec.Aac, 48000, start.AddSeconds(1)), target, start.AddSeconds(1));
                engine.Tick(start.AddSeconds(5));
                engine.Tick(start.AddSeconds(10));
                engine.Observe(sample with { At = start.AddSeconds(11) }, target, start.AddSeconds(11));
                check(disconnects == 1 && reconnects == 1 && successes == 1 && !engine.Pending,
                    $"simulated {label} retry verified once");
                using var demo = new MonitorContext(true);
                demo.AddSample(sample with { At = DateTimeOffset.Now.AddSeconds(1) });
                var report = DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text;
                check(report.Contains(label + " at 96000 Hz") && !report.Contains("A2dpVendor"),
                    $"{label} diagnostics use recognized labels");
            }
        }
        finally { temp.Delete(true); }
    }
}
