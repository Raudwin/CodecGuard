using CodecGuard.Trace;
using CodecGuard.Core;
using CodecGuard.Tray;
using Microsoft.Diagnostics.Tracing;

if (args.Contains("--drivers"))
{
    Console.WriteLine(DriverSnapshot.ReadAsync(CancellationToken.None).GetAwaiter().GetResult().Text);
    return;
}

if (args.Contains("--benchmark"))
{
    var benchmark = new Thread(() => ResourceBenchmark.Run(args.Where(arg => arg != "--benchmark")));
    benchmark.SetApartmentState(ApartmentState.STA);
    benchmark.Start();
    benchmark.Join();
    return;
}

int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"FAIL {name}");
    Console.WriteLine($"PASS {name}");
    passed++;
}

var protocolEvent = new Negotiation(1, Codec.Aac, 48000, DateTimeOffset.Now);
var bytes = TraceProtocol.Encode(protocolEvent);
Check(TraceProtocol.Decode(bytes) == protocolEvent, "event pipe round trip");
foreach (var bad in new[] { bytes[..^1], new byte[24], TraceProtocol.Encode(protocolEvent with { Codec = (Codec)99 }) })
{
    try { TraceProtocol.Decode(bad); throw new Exception("accepted invalid packet"); }
    catch (InvalidDataException) { Check(true, "invalid helper record rejected"); }
}
RecoveryTests.Run(Check);
MicrophoneTests.Run(Check);
var start = DateTimeOffset.UnixEpoch;
var a = new RecoveryPolicy();
var b = new RecoveryPolicy();
Decision Feed(RecoveryPolicy policy, Codec codec, int second, int age = 0)
{
    var time = start.AddSeconds(second);
    return policy.Observe(new(policy == a ? 1UL : 2UL, codec, 48000, time), time.AddSeconds(age));
}

Check(Negotiation.FromEvent(1, 0, 0, 44100, start)?.Codec == Codec.Sbc, "SBC decode");
Check(Negotiation.FromEvent(1, 0, 2, 48000, start)?.Codec == Codec.Aac, "AAC decode");
Check(Negotiation.FromEvent(1, 0, 255, 48000, start)?.Codec == Codec.Unknown, "unidentified vendor");
Check(Negotiation.FromEvent(1, 1, 0, 44100, start) == null, "failed negotiation");
Check(Negotiation.FromEvent(0, 0, 0, 44100, start) == null, "missing address");
Check(Feed(a, Codec.Sbc, 0) == Decision.Observe, "monitor by default");
a.SetPreference(Codec.Aac);
Check(Feed(a, Codec.Sbc, 1, 31) == Decision.Observe, "stale");
Check(Feed(a, Codec.Unknown, 32) == Decision.Observe, "unknown");
Check(Feed(a, Codec.Sbc, 33) == Decision.WouldRetry, "first fallback");
Check(Feed(a, Codec.Sbc, 33) == Decision.Observe, "duplicate");
Check(Feed(a, Codec.Sbc, 31) == Decision.Observe, "out of order");
Check(Feed(b, Codec.Sbc, 34) == Decision.Observe, "independent second device");
Check(Feed(a, Codec.Sbc, 42) == Decision.WouldRetry, "second fallback");
Check(Feed(a, Codec.Sbc, 52) == Decision.LimitReached, "bounded attempts");
Check(Feed(a, Codec.Sbc, 65) == Decision.Cooldown, "cooldown");
Check(Feed(a, Codec.Sbc, 232) == Decision.WouldRetry, "cooldown expires");
Check(Feed(a, Codec.Aac, 240) == Decision.Preferred, "recovery confirmed");
b.SetPreference(Codec.Sbc);
Check(Feed(b, Codec.Aac, 241) == Decision.WouldRetry, "opposite preference");
Check(Feed(b, Codec.Sbc, 242) == Decision.Preferred, "SBC preference");

Check(DeviceDiscovery.Parse("00:11:22:33:44:55") == 0x001122334455 &&
      DeviceDiscovery.Parse("001122334455") == 0x001122334455, "match paired and audio sink addresses");
Check(DeviceDiscovery.Parse("invalid") == 0 && DeviceDiscovery.Parse(null) == 0, "missing or invalid addresses");

var recordings = new Dictionary<(ulong, Codec), Negotiation>();
foreach (var path in args.Where(arg => arg is not ("--discover" or "--probe")))
{
    using var source = new ETWTraceEventSource(path);
    var counts = new Dictionary<Codec, int>();
    BluetoothTrace.Subscribe(source, e =>
    {
        counts[e.Codec] = counts.GetValueOrDefault(e.Codec) + 1;
        recordings.TryAdd((e.Device, e.Codec), e);
    });
    source.Process();
    Console.WriteLine("Replay totals · " + string.Join(", ", counts.Select(k => $"{k.Key} {k.Value}")));
    Check(counts.Count > 0, "observed successful negotiation in trace");
}


// Exercise the real event decoder with synthetic timing and a fake radio.
foreach (var sbc in recordings.Values.Where(e => e.Codec == Codec.Sbc))
{
    if (!recordings.TryGetValue((sbc.Device, Codec.Aac), out var aac)) continue;
    int restores = 0;
    string result = "";
    var engine = new RecoveryEngine(id =>
    {
        if (id != sbc.Device) throw new InvalidOperationException();
        return () => restores++;
    }, (_, message) => result = message);
    engine.Observe(sbc, Codec.Aac, sbc.At);
    engine.Tick(sbc.At.AddSeconds(4));
    engine.Tick(sbc.At.AddSeconds(9));
    var confirmed = sbc.At.AddSeconds(11);
    engine.Observe(aac with { At = confirmed }, Codec.Aac, confirmed);
    Check(restores == 1 && !engine.Pending && result.Contains("verified"),
        "recorded SBC and AAC identify the same device and verify simulated recovery");
}

if (args.Contains("--probe"))
{
    var ready = new TaskCompletionSource<Headphones[]>(TaskCreationOptions.RunContinuationsAsynchronously);
    using var watcher = new DeviceDiscovery(list => ready.TrySetResult(list), () => ready.TrySetResult([]));
    watcher.Start();
    var inventory = ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
    using var capture = new CaptureWatcher(new MicrophoneGuard());
    Check(SpinWait.SpinUntil(() => capture.Ready || capture.Completion.IsCompleted, 5000) && capture.Ready,
        "Core Audio capture notifications registered");
    capture.Dispose();
    Check(capture.Completion.Wait(5000) && capture.Error is null, "capture notifications unregistered");
    var audio = new WindowsAudio();
    var connected = inventory.Where(d => d.Connected).ToList();
    foreach (var device in connected) audio.Probe(device.Address, device.Container);
    Check(connected.Count > 0, "read-only A2DP endpoint and control lookup succeeded");
    Console.WriteLine($"Active microphone session: {audio.CaptureActive()}, legacy guard running: {WindowsAudio.LegacyRunning()}");
}

Exception? failure = null;
var ui = new Thread(() =>
{
    try
    {
        CodecTests.Run(Check);
        ProfileTests.Run(Check);
        DashboardTests.Run(Check);
        DiagnosticTests.Run(Check);
        QuickStartTests.Run(Check);
        MonitorTests.Run(Check);
        if (args.Contains("--discover"))
        {
            using var live = new MonitorContext(demo: false);
            using var form = new Dashboard(live)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-16000, -16000),
                ShowInTaskbar = false
            };
            form.Show();
            form.Navigate(Page.Diagnostics);
            form.Navigate(Page.About);
            form.Navigate(Page.Diagnostics);
            string? hardware = null;
            string? Hardware() => form.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<Surface>())
                .Select(s => s.AccessibleName).FirstOrDefault(name => name?.StartsWith("Bluetooth hardware and drivers") == true);
            using var wait = new System.Windows.Forms.Timer { Interval = 100 };
            var deadline = Environment.TickCount64 + 15000;
            wait.Tick += (_, _) =>
            {
                hardware = Hardware();
                if ((live.Devices.Count > 0 && hardware != null) || Environment.TickCount64 >= deadline)
                    live.ExitThread();
            };
            wait.Start();
            System.Windows.Forms.Application.Run(live);
            Check(hardware is { } info && !info.Contains("Simulation") && !info.Contains("Driver information unavailable"),
                "live diagnostics completes after leaving and reopening the preview");
            foreach (var device in live.Devices.Values) Console.WriteLine(device.Text);
            Check(live.Devices.Count > 0 && live.Devices.Values.All(d => d.Discovered),
                "live paired audio devices reached the tray");
        }
        using var first = new DeviceMenu("Demo A");
        using var second = new DeviceMenu("Demo B");
        var preferAac = first.DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>()
            .Single(option => option.Tag is Codec.Aac);
        preferAac.PerformClick();
        var sample = new Negotiation(1, Codec.Sbc, 44100, DateTimeOffset.Now);
        first.Record(sample);
        second.Record(sample with { Device = 2 });
        Check(preferAac.Checked && first.DropDownItems[0].Text!.StartsWith("Would retry"),
            "tray preference previews fallback");
        Check(second.DropDownItems[0].Text == "Observed only", "second tray device remains passive");
        using var app = new MonitorContext(demo: true);
        using var timer = new System.Windows.Forms.Timer { Interval = 200 };
        timer.Tick += (_, _) => app.ExitThread();
        timer.Start();
        System.Windows.Forms.Application.Run(app);
        Check(true, "demo tray starts and exits");
    }
    catch (Exception ex) { failure = ex; }
});
ui.SetApartmentState(ApartmentState.STA);
ui.Start();
ui.Join();
if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
Console.WriteLine($"{passed} checks passed");
