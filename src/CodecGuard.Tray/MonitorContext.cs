using CodecGuard.Core;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace CodecGuard.Tray;

internal sealed class MonitorContext : ApplicationContext
{
    private readonly ContextMenuStrip menu = new();
    private readonly Control dispatcher = new();
    private readonly NotifyIcon tray = new();
    private readonly Dictionary<ulong, DeviceMenu> devices = [];
    private readonly ToolStripMenuItem status;
    private readonly ToolStripMenuItem tracing = new("Codec monitoring paused") { Enabled = false };
    private TraceClient? trace;
    private readonly MonitorRetry traceRetry;
    private readonly MonitorRetry discoveryRetry;
    private bool suspended, traceInterrupted;
    private DateTimeOffset acceptAfter;
    internal string TraceStatus => tracing.Text ?? "";
    private readonly ProfileStore? profiles;
    private DeviceDiscovery? discovery;
    private readonly bool demo;
    private readonly RecoveryEngine recovery;
    private readonly MicrophoneGuard microphone = new();
    private CaptureWatcher? captureWatcher;
    private readonly MonitorRetry captureRetry;
    private readonly bool allowRecovery;
    private readonly System.Windows.Forms.Timer retryTimer = new() { Interval = 250 };
    private IReadOnlyDictionary<ulong, Headphones> inventory = new Dictionary<ulong, Headphones>();
    private bool inventoryReady;
    private Guid disconnectedContainer;
    private readonly ToolStripMenuItem recoveryStatus = new() { Enabled = false };
    private readonly ToolStripMenuItem cancelRetry = new("Cancel current recovery") { Visible = false };
    public bool LegacyActive { get; private set; }
    public bool HasAutomatic => devices.Values.Any(d => d.RecoveryEnabled);
    public bool Recovering => recovery.Pending;
    public string Mode => Demo ? "Simulation" : !HasAutomatic ? "Preview mode" :
        suspended || !TraceAvailable || LegacyActive || !inventoryReady || !allowRecovery ? "Recovery paused" :
        Recovering ? "Recovering" : "Auto recovery";
    public string ModeDetail => !HasAutomatic ? "No automatic retries" :
        LegacyActive ? "AAC Guard running" : !TraceAvailable ? "Tracing unavailable" :
        !inventoryReady ? "Waiting for devices" : Settings.Attempts == 1 ? "One retry" : $"Up to {Settings.Attempts} retries";
    private int generation;
    private volatile bool closing;
    private readonly List<ActivityEntry> activity = [];
    private Dashboard? dashboard;
    private QuickStart? guide;
    // Silent launches do not read or write guide state until the dashboard opens.
    internal QuickStart Guide => guide ??= QuickStart.Open(!demo && Login.Installed
        ? Path.GetDirectoryName(SettingsPath) : null);
    public bool Demo => demo;
    public string InventoryStatus => status.Text ?? "";
    public bool CanSave => profiles?.CanSave ?? true;
    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "CodecGuard", "settings.json");
    public Preferences Settings { get; private set; }
    public bool StartupEnabled { get; private set; }
    public bool TraceAvailable { get; private set; }
    public IReadOnlyList<ActivityEntry> Activity => activity;
    internal bool InventoryReady => inventoryReady;
    internal bool DiscoveryRetrying => discoveryRetry.Pending;
    internal bool TraceRetrying => traceRetry.Pending;
    internal bool Suspended => suspended;
    internal bool RecoveryAllowed => allowRecovery;
    public Appearance Appearance { get; private set; }

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    internal void RequestDashboard() => Post(() => OpenDashboard());

    internal Dashboard OpenDashboard()
    {
        if (dashboard is null || dashboard.IsDisposed)
        {
            dashboard = new Dashboard(this);
            dashboard.FormClosed += (_, _) => dashboard = null;
        }
        if (!dashboard.Visible) dashboard.Show();
        if (dashboard.WindowState == FormWindowState.Minimized)
            dashboard.WindowState = FormWindowState.Normal;

        // A launcher can supply SW_HIDE for the first ShowWindow call even when
        // WinForms considers the form visible. Check the actual window as well.
        const int SW_SHOW = 5;
        if (!IsWindowVisible(dashboard.Handle)) ShowWindow(dashboard.Handle, SW_SHOW);
        dashboard.Activate();
        return dashboard;
    }

    public void SetAppearance(Appearance value)
    {
        if (!demo && !AppearanceStore.Save(value)) return;
        Appearance = value;
        dashboard?.ApplyTheme();
    }

    public void ClearActivity()
    {
        activity.Clear();
        dashboard?.RequestUpdate();
    }

    private void Log(DeviceMenu? device, string message, TimelineEvent detail = default)
    {
        activity.Insert(0, new(DateTimeOffset.Now, device?.DeviceName ?? "CodecGuard", message,
            device?.TimelineKey, Environment.TickCount64, detail));
        if (activity.Count > 100) activity.RemoveAt(100);
        dashboard?.RequestUpdate();
    }

    public MonitorContext(bool demo, bool allowRecovery = false)
    {
        this.demo = demo;
        traceRetry = new(StartTrace);
        discoveryRetry = new(StartDiscovery);
        captureRetry = new(SyncCapture);
        Settings = demo ? new() : Preferences.Load(SettingsPath);
        StartupEnabled = !demo && Login.Installed && Login.Enabled;
        this.allowRecovery = allowRecovery && !demo;
        recovery = new RecoveryEngine(Disconnect, OnRecoveryStatus,
            () => microphone.BlockReason(new WindowsAudio().CaptureActive()), CanRepeatReconnect);
        recovery.Configure(Settings);
        recovery.Recovered += OnRecovered;
        retryTimer.Tick += (_, _) =>
        {
            retryTimer.Stop();
            recovery.Tick(DateTimeOffset.Now);
            if (recovery.Pending) retryTimer.Start();
            else SyncRecovery();
        };
        Appearance = demo ? Appearance.System : AppearanceStore.Load();
        status = new(demo ? "CodecGuard · Simulation" : "CodecGuard · Finding headphones…") { Enabled = false };
        menu.Items.Add(status);
        if (!demo) menu.Items.Add(tracing);
        recoveryStatus.Text = Mode;
        menu.Items.Add(recoveryStatus);
        cancelRetry.Click += (_, _) => StopRecovery("Recovery canceled");
        menu.Items.Add(cancelRetry);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        menu.Items.Insert(0, new ToolStripMenuItem("Open CodecGuard", null, (_, _) => OpenDashboard()));
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenDashboard(); };
        tray.Icon = AppMark.Icon;
        tray.Text = status.Text!;
        tray.ContextMenuStrip = menu;
        _ = dispatcher.Handle;
        if (demo)
        {
            GetDevice(1).UpdateDevice("Demo 1", true);
            GetDevice(2).UpdateDevice("Demo 2", true);
            AddSample(new(2, Codec.Aac, 48000, DateTimeOffset.Now));
            AddSample(new(1, Codec.Sbc, 44100, DateTimeOffset.Now));
        }
        else
        {
            profiles = new ProfileStore(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "CodecGuard", "profiles.json"));
            if (!profiles.CanSave)
                menu.Items.Insert(2, new ToolStripMenuItem("Profiles unreadable · Saved file preserved") { Enabled = false });

            menu.Items.Insert(menu.Items.Count - 1, new ToolStripMenuItem("Refresh devices", null, (_, _) => RefreshDevices()));
            SystemEvents.PowerModeChanged += PowerChanged;
            StartDiscovery();
        }
        tray.Visible = true;
    }

    internal IReadOnlyDictionary<ulong, DeviceMenu> Devices => devices;

    public void UpdateSettings(Preferences next)
    {
        if (Recovering) return;
        try
        {
            if (!demo) next.Save(SettingsPath);
            recovery.Configure(next);
            foreach (var device in devices.Values) device.SetPreviewSettings(next);
            Settings = next;
            SyncRecovery();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Could not save settings");
        }
    }

    public void ToggleStartup()
    {
        if (demo || !Login.Installed) return;
        try
        {
            Login.Set(!StartupEnabled);
            StartupEnabled = Login.Enabled;
            dashboard?.RequestUpdate();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not change startup"); }
    }

    private void OnRecovered(ulong address)
    {
        if (!allowRecovery || demo) return;
        if (Settings.Notify && !Settings.ExitOnRecovery)
            tray.ShowBalloonTip(3000, "CodecGuard", "Preferred codec verified after reconnect.", ToolTipIcon.Info);
        if (Settings.ExitOnRecovery) Post(() =>
        {
            if (!Recovering && Settings.ExitOnRecovery) ExitThread();
        });
    }

    public void StartTrace()
    {
        if (closing || suspended || trace != null) return;
        traceRetry.Stop();
        if (demo || !Login.Installed)
        {
            TraceUnavailable("Use the installed tray and helper to monitor live events.");
            return;
        }
        tracing.Text = "Connecting to trace helper";
        dashboard?.RequestUpdate();
        var client = trace = new TraceClient();
        client.Start(() => Post(() =>
        {
            if (trace == client) TraceReady();
        }), sample => Post(() =>
        {
            if (trace == client) LiveSample(sample);
        }), message => Post(() =>
        {
            if (trace != client) return;
            trace = null;
            client.Dispose();
            TraceUnavailable(message);
        }));
    }

    internal void TraceReady()
    {
        traceRetry.Ready(Environment.TickCount64);
        TraceAvailable = true;
        if (traceInterrupted) Log(null, "Codec monitoring restored", new(EventKind.TraceRestored));
        traceInterrupted = false;
        tracing.Text = "Codec monitoring active";
        tracing.ToolTipText = "";
        tray.Text = InventoryStatus;
        SyncRecovery();
    }

    internal void TraceUnavailable(string message)
    {
        if (TraceAvailable)
        {
            traceInterrupted = true;
            Log(null, "Codec monitoring interrupted", new(EventKind.TraceLost));
            foreach (var item in devices.Values) item.ClearSession();
        }
        TraceAvailable = false;
        StopRecovery("Codec monitoring stopped");
        tracing.Text = !demo && Login.Installed && !suspended
            ? $"Monitoring paused · Retrying in {traceRetry.Schedule(Environment.TickCount64)} s"
            : "Codec monitoring unavailable · Check trace helper";
        tracing.ToolTipText = message;
        tray.Text = "CodecGuard · Codec tracing unavailable";
    }

    internal void LiveSample(Negotiation sample)
    {
        if (suspended || sample.At <= acceptAfter || !TraceAvailable) return;
        AddSample(sample);
        if (!allowRecovery) return;
        var item = devices[sample.Device];
        if (!item.RecoveryEnabled) return;
        UpdateLegacy();
        if (LegacyActive)
        {
            StopRecovery("AAC Guard is running");
            OnRecoveryStatus(sample.Device, RecoveryEvent.Skipped, "Recovery paused while AAC Guard is running");
            return;
        }
        recovery.Observe(sample, item.Preferred, DateTimeOffset.Now);
        SyncRecovery();
    }

    private void UpdateLegacy()
    {
        if (!allowRecovery) return;
        try { LegacyActive = WindowsAudio.LegacyRunning(); }
        catch { LegacyActive = true; }
    }

    private bool CanRepeatReconnect(ulong address)
    {
        UpdateLegacy();
        // The target may be offline after our disconnect. The captured filter is the
        // only endpoint the engine can reconnect, even if discovery has refreshed.
        return allowRecovery && !closing && !suspended && TraceAvailable && inventoryReady && !LegacyActive &&
            inventory.TryGetValue(address, out var current) && current.Container == disconnectedContainer &&
            devices.TryGetValue(address, out var item) && item.RecoveryEnabled;
    }

    internal DateTimeOffset? CooldownUntil(DeviceMenu device) =>
        recovery.CooldownUntil(device.Address, DateTimeOffset.Now);

    internal bool CanRetry(DeviceMenu device) =>
        allowRecovery && !closing && !suspended && !Recovering && TraceAvailable && inventoryReady &&
        device.NeedsRetry && CooldownUntil(device) == null && devices.GetValueOrDefault(device.Address) == device &&
        inventory.TryGetValue(device.Address, out var current) && current.Connected;

    internal void RequestRetry(DeviceMenu device)
    {
        if (!CanRetry(device)) return;
        UpdateLegacy();
        if (LegacyActive) OnRecoveryStatus(device.Address, RecoveryEvent.Skipped, "Recovery paused while AAC Guard is running");
        else recovery.RequestRetry(device.Address, device.Preferred, DateTimeOffset.Now);
        SyncRecovery();
    }

    private Action Disconnect(ulong address)
    {
        if (suspended || !allowRecovery || !TraceAvailable || !inventoryReady ||
            !inventory.TryGetValue(address, out var d) || !d.Connected ||
            !devices.TryGetValue(address, out var item) || !item.RecoveryEnabled)
            throw new InvalidOperationException("Device or monitoring unavailable.");
        var reconnect = new WindowsAudio().Disconnect(address, d.Container, microphone);
        disconnectedContainer = d.Container;
        return reconnect;
    }

    private void SyncCapture()
    {
        if (!allowRecovery || !HasAutomatic || suspended || closing)
        {
            captureRetry.Stop();
            captureWatcher?.Dispose();
            captureWatcher = null;
            return;
        }
        if (captureWatcher != null || captureRetry.Pending) return;

        var watcher = captureWatcher = new CaptureWatcher(microphone);
        captureRetry.Ready(Environment.TickCount64);
        _ = watcher.Completion.ContinueWith(_ => Post(() =>
        {
            if (watcher != captureWatcher) return;
            captureWatcher = null;
            watcher.Dispose();
            int seconds = captureRetry.Schedule(Environment.TickCount64);
            Log(null, $"Microphone history unavailable · Live checks only · Retrying in {seconds} s");
        }), TaskScheduler.Default);
    }

    private void SyncRecovery()
    {
        SyncCapture();
        retryTimer.Enabled = recovery.Pending;
        cancelRetry.Visible = recovery.Pending;
        recoveryStatus.Text = Mode + " · " + ModeDetail;
        dashboard?.RequestUpdate();
    }

    private void OnRecoveryStatus(ulong address, RecoveryEvent kind, string message, int? error = null)
    {
        if (!devices.TryGetValue(address, out var item)) return;
        item.Report(message, kind);
        if (!recovery.Pending && kind != RecoveryEvent.Cooldown && CooldownUntil(item) is { } end)
            message += $" · Paused until {end.LocalDateTime:T}";
        Log(item, message, new(EventKind.Recovery, Recovery: kind, Error: error));
        if (Settings.Notify && recovery.Pending && kind == RecoveryEvent.Scheduled)
            tray.ShowBalloonTip(3000, "CodecGuard", message, ToolTipIcon.Info);
        if (!closing && Settings.Notify && kind is (RecoveryEvent.ReconnectFailed or RecoveryEvent.ConfirmationTimeout))
            tray.ShowBalloonTip(5000, "CodecGuard", message, ToolTipIcon.Warning);
    }

    public void StopRecovery(string reason)
    {
        recovery.Cancel(reason);
        SyncRecovery();
    }

    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Post(SuspendMonitoring);
        if (e.Mode == PowerModes.Resume)
        {
            var resumed = DateTimeOffset.Now;
            Post(() => ResumeMonitoring(resumed));
        }
    }

    internal void SuspendMonitoring()
    {
        Log(null, "Monitoring suspended", new(EventKind.Suspended));
        suspended = true;
        traceRetry.Stop();
        discoveryRetry.Stop();
        ++generation;
        inventoryReady = false;
        StopRecovery("Computer suspending");
        discovery?.Dispose();
        discovery = null;
    }

    internal void ResumeMonitoring(DateTimeOffset resumed)
    {
        Log(null, "Monitoring resumed", new(EventKind.Resumed));
        suspended = false;
        acceptAfter = resumed;
        StopRecovery("Resumed from sleep");
        foreach (var item in devices.Values) item.ClearSession();
        RefreshDevices();
    }

    public void RefreshDevices()
    {
        if (closing || suspended || demo) return;
        if (!TraceAvailable && Login.Installed) StartTrace();
        StartDiscovery();
    }

    private void StartDiscovery()
    {
        if (closing || suspended || demo) return;
        discoveryRetry.Stop();
        int current = ++generation;
        inventoryReady = false;
        UpdateLegacy();
        discovery?.Dispose();
        discovery = null;
        SetStatus("Finding headphones…");
        void Failed()
        {
            if (generation != current) return;
            ++generation;
            inventoryReady = false;
            Log(null, "Device discovery stopped", new(EventKind.DiscoveryStopped));
            StopRecovery("Device discovery stopped");
            discovery?.Dispose();
            discovery = null;
            int seconds = discoveryRetry.Schedule(Environment.TickCount64);
            SetStatus($"Discovery stopped · Retrying in {seconds} s");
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
            Failed();
        }
    }

    private void SetStatus(string text)
    {
        status.Text = "CodecGuard · " + text;
        tray.Text = traceRetry.Pending ? "CodecGuard · Codec tracing unavailable" : status.Text;
        dashboard?.RequestUpdate();
    }

    internal void ApplyInventory(Headphones[] list)
    {
        discoveryRetry.Ready(Environment.TickCount64);
        inventory = list.ToDictionary(d => d.Address);
        inventoryReady = true;
        if (recovery.Active is ulong active)
        {
            if (!inventory.TryGetValue(active, out var current)) StopRecovery("Device removed");
            else if (!current.Connected) recovery.Offline(active);
        }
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
            var item = GetDevice(d.Address);
            bool? previous = item.Connected;
            item.UpdateDevice(label, d.Connected);
            if (previous.HasValue && previous != d.Connected)
                Log(item, d.Connected ? "Connected" : "Disconnected",
                    new(d.Connected ? EventKind.Connected : EventKind.Disconnected));
        }
        SyncRecovery();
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
        item.ConfirmRecovery = () =>
        {
            using var prompt = new RecoveryPrompt(item.DeviceName, item.Preferred, Settings,
                new Palette(Palette.IsDark(Appearance)));
            return prompt.ShowDialog(dashboard is { Visible: true } ? dashboard : null) == DialogResult.OK;
        };
        if (allowRecovery)
        {
            var retry = new ToolStripMenuItem { Visible = false };
            retry.Click += (_, _) => RequestRetry(item);
            item.DropDownItems.Add(retry);
            item.DropDownOpening += (_, _) =>
            {
                var until = CooldownUntil(item);
                retry.Text = until.HasValue ? $"Retry after {until.Value.LocalDateTime:T}" : item.RetryLabel;
                retry.Enabled = until == null;
                retry.Visible = (until.HasValue && item.NeedsRetry) || CanRetry(item);
            };
        }
        item.SetPreviewSettings(Settings);
        item.PreferenceChanged += () =>
        {
            if (recovery.Active == address) StopRecovery("Recovery canceled by preference change");
            UpdateLegacy();
            SyncRecovery();
            Log(item, item.Preferred == Codec.Unknown ? "Monitor only" :
                $"Prefer {item.Preferred.ToString().ToUpperInvariant()} · Recovery {(item.RecoveryEnabled ? "on" : "off")}",
                new(EventKind.Preference, item.Preferred, Automatic: item.RecoveryEnabled));
        };
        item.Observed += sample => Log(item,
            $"{sample.Codec.ToString().ToUpperInvariant()} · {sample.SampleRate / 1000d:0.#} kHz · {item.Verdict}",
            new(EventKind.Negotiation, sample.Codec, sample.SampleRate));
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

    internal void AddSample(Negotiation sample) => GetDevice(sample.Device).Record(sample);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closing)
        {
            closing = true;
            recovery.Cancel("Exiting");
            captureWatcher?.Dispose();
            retryTimer.Dispose();
            captureRetry.Dispose();
            traceRetry.Dispose();
            discoveryRetry.Dispose();
            if (!demo) SystemEvents.PowerModeChanged -= PowerChanged;
            dashboard?.Close();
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

internal sealed record ActivityEntry(DateTimeOffset Time, string Device, string Message,
    object? DeviceKey, long Tick, TimelineEvent Detail);

internal enum EventKind
{
    Private, Connected, Disconnected, Negotiation, Preference, Recovery,
    TraceLost, TraceRestored, Suspended, Resumed, DiscoveryStopped
}

// Default is private. New log messages stay out of exports unless explicitly classified.
internal readonly record struct TimelineEvent(EventKind Kind, Codec Codec = Codec.Unknown,
    int SampleRate = 0, bool Automatic = false, RecoveryEvent? Recovery = null, int? Error = null);
