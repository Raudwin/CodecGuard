using CodecGuard.Core;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Win32;

namespace CodecGuard.Tray;

internal sealed class MonitorContext : ApplicationContext
{
    private readonly ContextMenuStrip menu = new();
    private readonly Control dispatcher = new();
    private readonly NotifyIcon tray = new();
    private readonly Dictionary<ulong, DeviceMenu> devices = [];
    private readonly ToolStripMenuItem status;
    private readonly ToolStripMenuItem tracing = new("Codec monitoring paused") { Enabled = false };
    private TraceEventSession? trace;
    private readonly ProfileStore? profiles;
    private DeviceDiscovery? discovery;
    private readonly bool demo;
    private int generation;
    private volatile bool closing;

    public MonitorContext(bool demo)
    {
        this.demo = demo;
        status = new(demo ? "CodecGuard · Simulation" : "CodecGuard · Finding headphones…") { Enabled = false };
        menu.Items.Add(status);
        if (!demo) menu.Items.Add(tracing);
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
            _ = dispatcher.Handle;
            profiles = new ProfileStore(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "CodecGuard", "profiles.json"));
            if (!profiles.CanSave)
                menu.Items.Insert(2, new ToolStripMenuItem("Profiles unreadable · Saved file preserved") { Enabled = false });

            menu.Items.Insert(menu.Items.Count - 1, new ToolStripMenuItem("Refresh devices", null, (_, _) => RefreshDevices()));
            SystemEvents.PowerModeChanged += PowerChanged;
            RefreshDevices();
        }
        tray.Visible = true;
    }

    internal IReadOnlyDictionary<ulong, DeviceMenu> Devices => devices;

    public void StartTrace()
    {
        try
        {
            trace = BluetoothTrace.Start(sample => Post(() => AddSample(sample)),
                message => Post(() => TraceUnavailable(message)));
            tracing.Text = "Codec monitoring active";
        }
        catch (Exception ex)
        {
            // Enumeration and settings are useful without ETW permissions.
            TraceUnavailable(ex.Message);
        }
    }

    private void TraceUnavailable(string message)
    {
        tracing.Text = "Codec monitoring unavailable · Check ETW permissions";
        tracing.ToolTipText = message;
        tray.Icon = SystemIcons.Warning;
    }

    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Post(() => RefreshDevices(reset: true));
    }

    private void RefreshDevices(bool reset = false)
    {
        int current = ++generation;
        discovery?.Dispose();
        if (reset) foreach (var item in devices.Values) item.ClearSession();
        SetStatus("Finding headphones…");
        void Failed()
        {
            if (generation == current) SetStatus("Discovery stopped · Refresh devices");
        }
        try
        {
            discovery = new DeviceDiscovery(
                list => Post(() => { if (generation == current) ApplyInventory(list); }),
                () => Post(Failed));
            discovery.Start();
        }
        catch (Exception)
        {
            discovery?.Dispose();
            Failed();
        }
    }

    private void SetStatus(string text) => tray.Text = status.Text = "CodecGuard · " + text;

    internal void ApplyInventory(Headphones[] list)
    {
        var paired = list.Select(d => d.Address).ToHashSet();
        foreach (var address in devices.Keys.Where(id => !paired.Contains(id) && devices[id].Discovered).ToArray())
        {
            var item = devices[address];
            devices.Remove(address);
            menu.Items.Remove(item);
            item.Dispose();
        }

        // Include a short suffix only when two identical names need disambiguation.
        var duplicates = list.GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var d in list)
        {
            string label = string.IsNullOrWhiteSpace(d.Name) ? Fallback(d.Address) :
                duplicates.Contains(d.Name) ? $"{d.Name} · …{d.Address & 0xFFFF:X4}" : d.Name;
            GetDevice(d.Address).UpdateDevice(label, d.Connected);
        }
        SetStatus(list.Length == 0 ? "No paired audio devices found" :
            $"{list.Count(d => d.Connected)} connected · {list.Length} paired");
    }

    private void Post(Action callback)
    {
        if (closing) return;
        try { dispatcher.BeginInvoke(() => { if (!closing) callback(); }); }
        catch (InvalidOperationException) when (closing) { }
    }

    private static string Fallback(ulong address) => $"Bluetooth audio · …{address & 0xFFFF:X4}";

    private DeviceMenu GetDevice(ulong address)
    {
        if (devices.TryGetValue(address, out var item)) return item;
        item = new DeviceMenu(demo ? $"Demo {address}" : Fallback(address), address, profiles);
        devices.Add(address, item);
        menu.Items.Insert(menu.Items.Count - (demo ? 1 : 2), item);
        if (demo)
        {
            item.DropDownItems.Add(new ToolStripSeparator());
            foreach (var codec in new[] { Codec.Sbc, Codec.Aac, Codec.Unknown })
                item.DropDownItems.Add($"Simulate {codec.ToString().ToUpperInvariant()}", null,
                    (_, _) => AddSample(new(address, codec, 48000, DateTimeOffset.Now)));
        }
        return item;
    }

    private void AddSample(Negotiation sample) => GetDevice(sample.Device).Record(sample);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closing)
        {
            closing = true;
            if (!demo) SystemEvents.PowerModeChanged -= PowerChanged;
            tray.Visible = false;
            discovery?.Dispose();
            trace?.Dispose();
            dispatcher.Dispose();
            tray.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
