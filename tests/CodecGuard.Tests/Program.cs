using CodecGuard.Core;
using CodecGuard.Tray;
using Microsoft.Diagnostics.Tracing;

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

foreach (var path in args.Where(arg => arg != "--discover"))
{
    using var source = new ETWTraceEventSource(path);
    var counts = new Dictionary<Codec, int>();
    BluetoothTrace.Subscribe(source, e => counts[e.Codec] = counts.GetValueOrDefault(e.Codec) + 1);
    source.Process();
    Console.WriteLine("Replay totals · " + string.Join(", ", counts.Select(k => $"{k.Key} {k.Value}")));
    Check(counts.Count > 0, "observed successful negotiation in trace");
}


Exception? failure = null;
var ui = new Thread(() =>
{
    try
    {
        ProfileTests.Run(Check);
        DashboardTests.Run(Check);
        if (args.Contains("--discover"))
        {
            using var live = new MonitorContext(demo: false);
            using var wait = new System.Windows.Forms.Timer { Interval = 100 };
            var deadline = Environment.TickCount64 + 15000;
            wait.Tick += (_, _) =>
            {
                if (live.Devices.Count > 0 || Environment.TickCount64 >= deadline) live.ExitThread();
            };
            wait.Start();
            System.Windows.Forms.Application.Run(live);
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
if (failure != null) throw failure;
Console.WriteLine($"{passed} checks passed");
