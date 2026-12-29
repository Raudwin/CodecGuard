using System.Drawing.Drawing2D;
using CodecGuard.Core;

namespace CodecGuard.Tray;

internal enum Page { Dashboard, Devices, Activity, Settings }

internal sealed class Dashboard : Form
{
    private readonly MonitorContext app;
    private readonly Panel rail = new();
    private readonly Panel body = new() { AutoScroll = true };
    private Page page;
    private DeviceMenu? selected;
    private bool pending;
    private bool resetScroll;
    private int y;
    private const int PaddingX = 28;
    private const int RailWidth = 188;
    internal WindowFonts Fonts { get; } = new();
    internal Palette Colors { get; private set; }

    internal Dashboard(MonitorContext app)
    {
        this.app = app;
        Text = app.Demo ? "CodecGuard  •  Simulation" : "CodecGuard";
        Icon = AppMark.Icon;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        Colors = new Palette(Palette.IsDark(app.Appearance));
        ClientSize = new Size(Px(910), Math.Min(Px(685), Screen.PrimaryScreen!.WorkingArea.Height - Px(65)));
        Controls.AddRange([rail, body]);
        BackColor = body.BackColor = Colors.Background;
        rail.BackColor = Colors.Sidebar;
        Resize += (_, _) => LayoutFrame();
        DpiChanged += (_, _) => RequestUpdate(full: true);
        Activated += (_, _) =>
        {
            if (Colors.Dark != Palette.IsDark(app.Appearance)) ApplyTheme();
        };
    }

    private int Px(int units) => (int)Math.Round(units * DeviceDpi / 96d);

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Colors.SetCaption(Handle);
        RenderFrame();
    }

    internal void ApplyTheme()
    {
        Colors = new Palette(Palette.IsDark(app.Appearance));
        Colors.SetCaption(Handle);
        BackColor = body.BackColor = Colors.Background;
        rail.BackColor = Colors.Sidebar;
        RequestUpdate(full: true);
    }

    private void LayoutFrame()
    {
        if (WindowState == FormWindowState.Minimized) return;
        rail.Bounds = new Rectangle(0, 0, Px(RailWidth), ClientSize.Height);
        body.Bounds = new Rectangle(rail.Width, 0, Math.Max(0, ClientSize.Width - rail.Width), ClientSize.Height);
    }

    private static void Clear(Panel panel)
    {
        while (panel.Controls.Count != 0) panel.Controls[^1].Dispose();
    }

    private void RenderFrame()
    {
        MinimumSize = SizeFromClientSize(new Size(Px(780), Px(475)));
        LayoutFrame();
        rail.SuspendLayout();
        Clear(rail);
        Add(rail, "CodecGuard", 14, 19, RailWidth - 28, 44, c =>
        {
            c.G.DrawIcon(AppMark.Icon, c.Rect(4, 6, 32, 32));
            c.Text("CodecGuard", 45, 0, c.W - 45, c.H, 18, c.P.Ink, true);
        });
        string[] glyphs = ["\uE80F", "\uE7F6", "\uE81C", "\uE713"];
        foreach (var target in Enum.GetValues<Page>())
        {
            Add(rail, target.ToString(), 10, 87 + (int)target * 48, RailWidth - 20, 42, c =>
            {
                bool active = target == page;
                if (active || c.Hot) c.Box(0, 0, c.W, c.H, 7, active ? c.P.Tint : c.P.Card);
                if (active) c.Box(0, 10, 4, 22, 2, c.P.Accent);
                c.Symbol(glyphs[(int)target], 9, 5, 32, 17, active ? c.P.Accent : c.P.Ink);
                c.Text(target.ToString(), 48, 0, c.W - 52, c.H, 14, c.P.Ink, active);
            }, () => Navigate(target));
        }
        var mode = Add(rail, app.Mode, 12,
            (int)(rail.Height * 96d / DeviceDpi) - 70, RailWidth - 24, 52, c =>
            {
                c.Symbol("\uE946", 2, 0, 32, 15, c.P.Muted);
                c.Text(app.Mode, 37, 0, c.W - 38, 32, 13, c.P.Muted, true);
                c.Text(app.ModeDetail, 10, 28, c.W - 12, 21, 12, c.P.Muted);
            });
        mode.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        rail.ResumeLayout();
        RenderPage();
    }

    private bool rebuild;
    internal void RequestUpdate(bool full = false)
    {
        rebuild |= full;
        if (pending || !IsHandleCreated || IsDisposed) return;
        pending = true;
        BeginInvoke(() =>
        {
            pending = false;
            if (IsDisposed) return;
            if (rebuild) RenderFrame();
            else RenderPage();
            rebuild = false;
        });
    }

    internal void Navigate(Page destination, DeviceMenu? device = null)
    {
        page = destination;
        selected = device;
        resetScroll = true;
        rail.Invalidate(true);
        RequestUpdate();
    }

    private Surface Add(Panel parent, string label, int x, int top, int width, int height,
        Action<Canvas> draw, Action? click = null)
    {
        var item = new Surface(this, label, draw, click)
        {
            Bounds = new Rectangle(Px(x), Px(top), Px(width), Px(height))
        };
        parent.Controls.Add(item);
        return item;
    }

    private int WidthUnits => (int)(body.ClientSize.Width * 96d / DeviceDpi) - PaddingX * 2;

    private void Row(string label, int height, Action<Canvas> draw, Action? click = null, int gap = 9)
    {
        var row = Add(body, label, PaddingX, y, WidthUnits, height, draw, click);
        row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        y += height + gap;
    }

    private void Header(string title, string? action = null, Action? click = null)
    {
        var heading = Add(body, title, PaddingX, y, WidthUnits - (click == null ? 0 : 132), 45,
            c => c.Text(title, 0, 0, c.W, c.H, 28, c.P.Ink, true));
        heading.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        if (action != null && click != null)
        {
            var button = Add(body, action, PaddingX + WidthUnits - 120, y + 5, 120, 35, c =>
            {
                c.Card();
                c.Text(action, 0, 0, c.W, c.H, 13, c.P.Ink, true, true);
            }, click);
            button.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        }
        y += 61;
    }

    private void Section(string title)
    {
        y += 7;
        Row(title, 30, c => c.Text(title, 0, 0, c.W, c.H, 16, c.P.Ink, true), gap: 7);
    }

    private void Note(string line, bool warning = false)
    {
        Row(line, 34, c =>
        {
            var color = warning ? c.P.Warning : c.P.Muted;
            c.Symbol(warning ? "\uE7BA" : "\uE946", 0, 3, 28, 15, color);
            c.Text(line, 33, 0, c.W - 33, c.H, 13, color);
        }, gap: 5);
    }

    private void RenderPage()
    {
        rail.Invalidate(true);
        if (selected?.IsDisposed == true) selected = null;
        int offset = resetScroll ? 0 : -body.AutoScrollPosition.Y;
        var focus = resetScroll ? null : body.Controls.Cast<Control>().FirstOrDefault(c => c.Focused)?.AccessibleName;
        resetScroll = false;
        body.SuspendLayout();
        body.AutoScrollPosition = Point.Empty;
        Clear(body);
        y = 21;
        switch (page)
        {
            case Page.Dashboard: Overview(); break;
            case Page.Devices: DevicePage(); break;
            case Page.Activity: History(); break;
            case Page.Settings: Settings(); break;
        }
        body.AutoScrollMinSize = new Size(0, Px(y + 16));
        body.ResumeLayout(true);
        if (focus != null) body.Controls.Cast<Control>().FirstOrDefault(c => c.AccessibleName == focus)?.Focus();
        body.AutoScrollPosition = new Point(0, offset);
    }

    private IEnumerable<DeviceMenu> Ordered => app.Devices.Values.OrderByDescending(d => d.Connected)
        .ThenByDescending(d => d.Latest?.At).ThenBy(d => d.DeviceName);

    private void Overview()
    {
        if (app.Recovering) Header("Dashboard", "Cancel retry", () => app.StopRecovery("Recovery canceled"));
        else if (app.Demo) Header("Dashboard");
        else Header("Dashboard", "Refresh", () => app.RefreshDevices());
        var main = Ordered.FirstOrDefault(d => d.Connected != false);
        Hero(main);
        if (!app.Demo && !app.TraceAvailable)
            Note(app.TraceStatus, true);
        else if (app.LegacyActive && app.HasAutomatic) Note("Recovery paused while AAC Guard is running.", true);
        else if (!app.Demo && app.InventoryStatus.Contains("stopped")) Note(app.InventoryStatus, true);
        else if (main is { Latest: null }) Note("The codec appears after the next Bluetooth audio negotiation.");
        Section("Audio devices");
        foreach (var device in Ordered.Take(3)) DeviceRow(device);
        if (app.Devices.Count == 0) Note(app.InventoryStatus);
        if (app.Devices.Count > 3)
            Row("All devices", 36, c => c.Text("View all devices  →", 0, 0, c.W, c.H, 14, c.P.Accent, true), () => Navigate(Page.Devices));
        Section("Recent activity");
        if (app.Activity.Count == 0) Note("Connection and codec changes will appear here.");
        foreach (var entry in app.Activity.Take(2)) ActivityRow(entry);
    }

    private void Hero(DeviceMenu? device)
    {
        string title = device?.DeviceName ?? "No connected headphones";
        var sample = device?.Latest;
        string codec = sample?.Codec.ToString().ToUpperInvariant() ?? (device == null ? "Waiting for a connection" : device.Connected == false ? "Offline" : "Codec unknown");
        string subtitle = sample is { } n ? $"{n.SampleRate / 1000d:0.#} kHz   ·   Last observed at {n.At:HH:mm:ss}"
            : device == null ? "Connect a paired Bluetooth audio device." : device.Connected == false ? "Preferences apply when connected." : "No negotiation observed in this session";
        Row($"{title}, {codec}, {subtitle}", 168, c =>
        {
            var rect = c.Rect(0, 0, c.W, c.H);
            using var shape = new GraphicsPath();
            shape.AddRoundedRectangle(rect, new Size(c.Px(13), c.Px(13)));
            using var brush = new LinearGradientBrush(rect, Palette.Hex(0x10294D), Palette.Hex(0x1559B0), 12f);
            c.G.FillPath(brush, shape);
            var state = c.G.Save();
            c.G.SetClip(shape);
            // Static waveform. No animation clock or background rendering.
            int start = (int)(c.W * .56);
            for (int x = start; x < c.W; x += 6)
            {
                double t = (x - start) / (double)(c.W - start);
                double envelope = 7 + 63 * Math.Exp(-Math.Pow((t - .56) * 4.3, 2)) + 25 * Math.Exp(-Math.Pow((t - .9) * 8, 2));
                int amplitude = (int)(envelope * (.65 + .22 * Math.Sin(t * 61) + .13 * Math.Cos(t * 92)));
                using var pen = new Pen(Color.FromArgb((int)(210 * Math.Min(t * 3, 1)), 108, 225, 255), c.Px(3))
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                c.G.DrawLine(pen, c.Px(x), c.Px(84 - amplitude), c.Px(x), c.Px(84 + amplitude));
            }
            c.G.Restore(state);
            var soft = Palette.Hex(0xD5EAFF);
            c.Symbol("\uE7F6", 19, 18, 30, 18, soft);
            c.Text(title, 55, 17, start - 60, 32, 16, Color.White, true);
            c.Text(codec, 24, 52, start - 22, 59, sample.HasValue ? 42 : 24, Color.White, true);
            c.Text(subtitle, 25, 115, start - 5, 30, 14, soft);
        });
    }

    private static string Preference(Codec mode) => mode == Codec.Unknown ? "Monitor only" : $"Prefer {mode.ToString().ToUpperInvariant()}";

    private void DeviceRow(DeviceMenu d)
    {
        var state = d.Connected switch { true => "Connected", false => "Offline", _ => "Observed" };
        if (d.Latest is { } n) state += $"   ·   {n.Codec.ToString().ToUpperInvariant()}   ·   {n.SampleRate / 1000d:0.#} kHz";
        string pref = d.RecoveryEnabled ? $"Auto · {d.Preferred.ToString().ToUpperInvariant()}" : Preference(d.Preferred);
        Row($"{d.DeviceName}, {state}, {pref}", 76, c =>
        {
            c.Card();
            c.Box(15, 16, 44, 44, 11, c.Hot ? c.P.Card : c.P.Tint);
            c.Symbol("\uE7F6", 15, 16, 44, 21, c.P.Accent);
            c.Text(d.DeviceName, 74, 11, c.W - 244, 27, 15, c.P.Ink, true);
            c.Text(state, 74, 37, c.W - 244, 25, 13, d.Connected == true ? c.P.Good : c.P.Muted);
            c.Text(pref, c.W - 160, 0, 118, c.H, 13, c.P.Muted, center: true);
            c.Symbol("\uE76C", c.W - 40, 23, 30, 13, c.P.Muted);
        }, () => Navigate(Page.Devices, d));
    }

    private void Option(string name, bool chosen, Action select, bool enabled = true)
    {
        Row(name + (chosen ? ", selected" : ""), 46, c =>
        {
            c.Card();
            c.Symbol(chosen ? "\uE73E" : "\uEA3A", 12, 7, 32, 16, chosen ? c.P.Accent : c.P.Muted);
            c.Text(name, 54, 0, c.W - 64, c.H, 14, enabled ? c.P.Ink : c.P.Muted, chosen);
        }, enabled ? select : null, 5);
    }

    private void DevicePage()
    {
        if (selected == null)
        {
            if (app.Demo) Header("Devices");
            else Header("Devices", "Refresh", () => app.RefreshDevices());
            Note("Select a device to choose its preferred codec.");
            foreach (var d in Ordered) DeviceRow(d);
            if (app.Devices.Count == 0) Note(app.InventoryStatus);
            return;
        }
        var device = selected;
        Header("Device preferences", "All devices", () => Navigate(Page.Devices));
        Hero(device);
        Section("Codec preference");
        foreach (var codec in Enum.GetValues<Codec>())
            Option(Preference(codec), codec == device.Preferred, () => device.Choose(codec), app.CanSave);
        if (!app.CanSave) Note("Profiles could not be loaded. Editing is disabled to protect the saved file.", true);
        else if (app.Demo) Note("Simulation only. Your real preferences stay unchanged.");
        else
        {
            Option("Automatic recovery", device.RecoveryEnabled, device.ToggleRecovery, device.Preferred != Codec.Unknown);
            if (device.Preferred == Codec.Unknown) Note("Choose a codec to enable automatic recovery.");
            else if (!device.RecoveryEnabled) Note("Preview only. Enable recovery to retry on the next fallback.");
            else if (!app.TraceAvailable) Note("Recovery paused. The trace helper is unavailable.", true);
            else if (app.LegacyActive) Note("Recovery paused while AAC Guard is running.", true);
            else Note("Automatic recovery can briefly switch audio to speakers.");
        }
        if (app.Demo)
        {
            Section("Simulate negotiation");
            foreach (var codec in new[] { Codec.Sbc, Codec.Aac, Codec.Unknown })
                Row($"Simulate {codec.ToString().ToUpperInvariant()}", 40, c =>
                {
                    c.Card();
                    c.Text($"Simulate {codec.ToString().ToUpperInvariant()}", 16, 0, c.W - 32, c.H, 14, c.P.Accent, true);
                }, () => device.Record(new(device.Latest?.Device ?? 1, codec, 48000, DateTimeOffset.Now)));
        }
        Note(device.Verdict);
    }

    private void ActivityRow(ActivityEntry entry)
    {
        Row($"{entry.Time:T}, {entry.Device}, {entry.Message}", 58, c =>
        {
            c.Card();
            c.Text(entry.Time.ToString("HH:mm:ss"), 15, 0, 73, c.H, 13, c.P.Muted);
            c.Text(entry.Device, 99, 5, c.W - 116, 23, 14, c.P.Ink, true);
            c.Text(entry.Message, 99, 28, c.W - 116, 23, 13, c.P.Muted);
        }, gap: 5);
    }

    private void History()
    {
        if (app.Activity.Count == 0) Header("Activity");
        else Header("Activity", "Clear history", app.ClearActivity);
        Note("The last 100 events stay in memory until you exit CodecGuard.");
        foreach (var entry in app.Activity) ActivityRow(entry);
    }

    private void Switch(string name, bool enabled, Action toggle, bool available = true)
    {
        Row(name + (enabled ? ", on" : ", off"), 46, c =>
        {
            c.Card();
            c.Text(name, 16, 0, c.W - 122, c.H, 14, available ? c.P.Ink : c.P.Muted);
            c.Text(enabled ? "On" : "Off", c.W - 98, 0, 32, c.H, 13, c.P.Muted, center: true);
            c.Box(c.W - 54, 13, 39, 21, 10, enabled ? c.P.Accent : c.P.Background, enabled ? c.P.Accent : c.P.Muted);
            c.Box(c.W - (enabled ? 36 : 50), 17, 14, 13, 6, enabled ? c.P.Card : c.P.Muted);
        }, available ? toggle : null, 5);
    }

    private void Pick(string name, int current, int[] choices, string suffix, Action<int> save)
    {
        var label = $"{name}, {current}{suffix}";
        Row(label, 45, c =>
        {
            c.Card();
            c.Text(name, 16, 0, c.W - 125, c.H, 14, app.Recovering ? c.P.Muted : c.P.Ink);
            c.Text($"{current}{suffix}", c.W - 111, 0, 72, c.H, 14, c.P.Accent, true, true);
            c.Symbol("\uE70D", c.W - 41, 9, 26, 12, c.P.Muted);
        }, app.Recovering ? null : () =>
        {
            var list = new ContextMenuStrip();
            foreach (var value in choices)
            {
                var choice = new ToolStripMenuItem($"{value}{suffix}") { Checked = value == current };
                choice.Click += (_, _) => save(value);
                list.Items.Add(choice);
            }
            list.Closed += (_, _) => BeginInvoke(list.Dispose);
            var row = body.Controls.OfType<Surface>().FirstOrDefault(c => c.AccessibleName == label);
            if (row != null) list.Show(row, row.Width - Px(110), row.Height);
            else list.Dispose();
        }, 5);
    }

    private void Settings()
    {
        Header("Settings");
        var settings = app.Settings;
        Section("Startup and exit");
        if (Login.Installed && !app.Demo)
            Switch("Start silently at sign-in", app.StartupEnabled, app.ToggleStartup);
        Switch("Exit after successful recovery", settings.ExitOnRecovery,
            () => app.UpdateSettings(settings with { ExitOnRecovery = !settings.ExitOnRecovery }), !app.Recovering);
        Note("After a verified retry, both processes exit. Reopen to monitor later connections.");
        Switch("Show recovery notifications", settings.Notify,
            () => app.UpdateSettings(settings with { Notify = !settings.Notify }), !app.Recovering);
        Section("Automatic recovery");
        Note("Retries are blocked during microphone use and for 15 seconds afterward.");
        if (app.Recovering) Note("Recovery settings are locked until the current attempt finishes.");
        Pick("Maximum attempts", settings.Attempts, [1, 2], "", v => app.UpdateSettings(settings with { Attempts = v }));
        Pick("Wait before disconnecting", settings.GraceSeconds, [2, 4, 8], " s", v => app.UpdateSettings(settings with { GraceSeconds = v }));
        Pick("Wait before reconnecting", settings.ReconnectSeconds, [3, 5, 8], " s", v => app.UpdateSettings(settings with { ReconnectSeconds = v }));
        Pick("Cooldown after failure", settings.CooldownMinutes, [1, 3, 5, 10], " min", v => app.UpdateSettings(settings with { CooldownMinutes = v }));
        Section("Appearance");
        foreach (var theme in Enum.GetValues<Appearance>())
            Option(theme == Appearance.System ? "Use Windows theme" : theme.ToString(),
                theme == app.Appearance, () => app.SetAppearance(theme));
        Section("Monitoring");
        Note(app.Demo ? "Simulation uses sample devices and temporary preferences." :
            app.TraceAvailable ? "Listening for Bluetooth codec negotiations." : app.TraceStatus, !app.TraceAvailable && !app.Demo);
        if (!app.Demo)
        {
            Note(app.HasAutomatic ? $"{app.Mode} · {app.ModeDetail}" : "Recovery is off. Enable it separately in each device’s preferences.");
            if (app.Recovering)
                Row("Cancel retry", 42, c =>
                {
                    c.Card();
                    c.Text("Cancel current recovery", 16, 0, c.W - 32, c.H, 14, c.P.Accent, true);
                }, () => app.StopRecovery("Recovery canceled"));
        }
        Section("System tray");
        Note("Closing this window keeps CodecGuard running. Choose Exit in the tray to quit.");
        Row("Exit CodecGuard", 44, c =>
        {
            c.Card();
            c.Text("Exit CodecGuard", 16, 0, c.W - 32, c.H, 14, c.P.Ink, true);
        }, app.ExitThread);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Fonts.Dispose();
        base.Dispose(disposing);
    }
}
