using CodecGuard.Core;
using Microsoft.Diagnostics.Tracing.Session;

namespace CodecGuard.Tray;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool demo = args.Contains("--demo");
        using var single = new Mutex(true, demo ? @"Local\CodecGuardDemo" : @"Local\CodecGuard", out bool first);
        if (!first) return;
        try
        {
            using var app = new MonitorContext(demo);
            Application.Run(app);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not start monitoring.\n{ex.Message}\n\nLive tracing needs ETW permissions. Use --demo to try simulated events.",
                "CodecGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}

internal sealed class MonitorContext : ApplicationContext
{
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon tray = new();
    private readonly Dictionary<ulong, DeviceMenu> devices = [];
    private readonly ToolStripMenuItem status;
    private readonly TraceEventSession? trace;
    private readonly bool demo;

    public MonitorContext(bool demo)
    {
        this.demo = demo;
        status = new(demo ? "CodecGuard · Simulation" : "CodecGuard · Listening for new connections") { Enabled = false };
        menu.Items.Add(status);
        menu.Items.Add("Preview only · Audio stays connected").Enabled = false;
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        tray.Icon = SystemIcons.Information;
        tray.Text = status.Text!;
        tray.ContextMenuStrip = menu;
        if (demo)
        {
            AddSample(new(1, Codec.Sbc, 44100, DateTimeOffset.Now));
            AddSample(new(2, Codec.Aac, 48000, DateTimeOffset.Now));
        }
        else
        {
            // Create a UI handle before the trace thread can publish events.
            _ = menu.Handle;
            trace = BluetoothTrace.Start(sample => Post(() => AddSample(sample)),
                message => Post(() =>
                {
                    status.Text = "Monitoring stopped · " + message;
                    tray.Text = "CodecGuard · Monitoring stopped";
                    tray.Icon = SystemIcons.Warning;
                }));
        }
        tray.Visible = true;
    }

    private void Post(Action callback)
    {
        try { menu.BeginInvoke(callback); }
        catch (InvalidOperationException) when (menu.IsDisposed || menu.Disposing) { }
    }

    private void AddSample(Negotiation sample)
    {
        if (!devices.TryGetValue(sample.Device, out var item))
        {
            string label = demo ? $"Demo {sample.Device}" : $"Device {devices.Count + 1} · …{sample.Device & 0xFFFF:X4}";
            item = new DeviceMenu(label);
            devices.Add(sample.Device, item);
            menu.Items.Insert(menu.Items.Count - 1, item);
            if (demo)
            {
                item.DropDownItems.Add(new ToolStripSeparator());
                foreach (var codec in new[] { Codec.Sbc, Codec.Aac, Codec.Unknown })
                    item.DropDownItems.Add($"Simulate {codec.ToString().ToUpperInvariant()}", null,
                        (_, _) => AddSample(new(sample.Device, codec, 48000, DateTimeOffset.Now)));
            }
        }

        item.Record(sample);
        if (!demo) status.Text = "CodecGuard · Last observed negotiations";
        tray.Text = (demo ? "Simulation · " : "CodecGuard · ") + item.Text;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tray.Visible = false;
            trace?.Dispose();
            tray.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class DeviceMenu : ToolStripMenuItem
{
    private readonly RecoveryPolicy policy = new();
    private readonly ToolStripItem verdict;
    private readonly string label;

    public DeviceMenu(string label)
    {
        this.label = label;
        verdict = DropDownItems.Add("Waiting for data");
        verdict.Enabled = false;
        DropDownItems.Add(new ToolStripSeparator());
        foreach (var mode in Enum.GetValues<Codec>())
        {
            string name = mode == Codec.Unknown ? "Monitor only" : $"Prefer {mode.ToString().ToUpperInvariant()}";
            var choice = new ToolStripMenuItem(name) { Checked = mode == Codec.Unknown, Tag = mode };
            choice.Click += (_, _) =>
            {
                policy.SetPreference(mode);
                foreach (var option in DropDownItems.OfType<ToolStripMenuItem>())
                    if (option.Tag is Codec value) option.Checked = value == mode;
                verdict.Text = "Waiting for next negotiation";
            };
            DropDownItems.Add(choice);
        }
    }

    public void Record(Negotiation sample)
    {
        Text = $"{label} · {sample.Codec.ToString().ToUpperInvariant()} · {sample.SampleRate} Hz · {sample.At:HH:mm:ss}";
        verdict.Text = policy.Observe(sample, DateTimeOffset.Now) switch
        {
            Decision.Preferred => "Preferred codec observed",
            Decision.WouldRetry => "Would retry · Preview only",
            Decision.LimitReached => "Retry limit reached · Preview only",
            Decision.Cooldown => "Cooldown · Preview only",
            _ => "Observed only"
        };
    }
}
