using System.Drawing.Drawing2D;
using CodecGuard.Core;

namespace CodecGuard.Tray;

internal enum Page { Dashboard, Devices, Activity, Settings, About, QuickStart, Diagnostics }

internal sealed partial class Dashboard : Form, IStyledWindow
{
    private readonly MonitorContext app;
    private readonly Panel rail = new();
    private readonly Panel body = new();
    private readonly PageScroll scroll;
    private readonly ToolTip tips = new() { OwnerDraw = true, InitialDelay = 480, ReshowDelay = 150, AutoPopDelay = 9000 };
    private ValuePicker? picker;
    private int used, x, width;
    private bool rendering;
    private Page page;
    private DeviceMenu? selected;
    private bool pending;
    private bool resetScroll;
    private int y;
    private const int PaddingX = 28;
    private const int RailWidth = 188;
    public WindowFonts Fonts { get; } = new();
    public Palette Colors { get; private set; }

    internal Dashboard(MonitorContext app, QuickStart? progress = null)
    {
        this.app = app;
        guide = progress ?? app.Guide;
        if (guide.Pending) page = Page.QuickStart;
        Text = (CodecCatalog.Experimental ? "CodecGuard  •  Experimental codecs" : "CodecGuard")
            + (app.Demo ? "  •  Simulation" : "");
        Icon = AppMark.Icon;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        Colors = new Palette(Palette.IsDark(app.Appearance));
        ClientSize = new Size(Px(910), Math.Min(Px(685), Screen.PrimaryScreen!.WorkingArea.Height - Px(65)));
        scroll = new PageScroll(this, body) { TabStop = false, AccessibleRole = AccessibleRole.ScrollBar, AccessibleName = "Page" };
        Controls.AddRange([rail, body, scroll]);
        DoubleBuffered = true;
        tips.Popup += (_, e) =>
        {
            if (e.AssociatedControl == null) return;
            var size = TextRenderer.MeasureText(tips.GetToolTip(e.AssociatedControl), Fonts.At("Segoe UI", Px(13)),
                new Size(Px(320), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            e.ToolTipSize = new Size(size.Width + Px(20), size.Height + Px(16));
        };
        tips.Draw += (_, e) =>
        {
            e.Graphics.Clear(Colors.Card);
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            ControlPaint.DrawBorder(e.Graphics, e.Bounds, Colors.Border, ButtonBorderStyle.Solid);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, Fonts.At("Segoe UI", Px(13)),
                Rectangle.Inflate(e.Bounds, -Px(10), -Px(8)), Colors.Ink,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
        };
        Deactivate += (_, _) => ClosePicker(false);
        BackColor = body.BackColor = Colors.Background;
        rail.BackColor = Colors.Sidebar;
        Resize += (_, _) =>
        {
            ClosePicker(false);
            if (!rendering && Visible && WindowState != FormWindowState.Minimized)
            {
                LayoutFrame();
                RenderPage();
            }
        };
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
        int bar = Px(15);
        scroll.Bounds = new Rectangle(ClientSize.Width - bar, 0, bar, ClientSize.Height);
        body.Left = rail.Width;
        body.Width = Math.Max(0, ClientSize.Width - rail.Width - bar);
    }

    internal void ClosePicker(bool restoreFocus = true)
    {
        if (picker == null) return;
        var old = picker;
        picker = null;
        if (restoreFocus && old.Source.CanFocus) old.Source.Focus();
        old.Source.Invalidate();
        old.Dispose();
        tips.Active = true;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (picker != null) return;
        int lines = SystemInformation.MouseWheelScrollLines;
        int amount = lines < 0 ? ClientSize.Height : Px(22 * lines);
        scroll.MoveTo(scroll.Offset - (int)Math.Round(e.Delta * amount / 120d));
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (picker == null)
        {
            int? to = keyData switch
            {
                Keys.PageDown => scroll.Offset + ClientSize.Height - Px(40),
                Keys.PageUp => scroll.Offset - ClientSize.Height + Px(40),
                Keys.Home => 0, Keys.End => scroll.Maximum,
                _ => null
            };
            if (to.HasValue) { scroll.MoveTo(to.Value); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Reveal(Control item)
    {
        if (rendering) return;
        if (item.Top < scroll.Offset) scroll.MoveTo(item.Top - Px(8));
        else if (item.Bottom > scroll.Offset + ClientSize.Height)
            scroll.MoveTo(item.Bottom - ClientSize.Height + Px(8));
    }

    private void RenderFrame()
    {
        MinimumSize = SizeFromClientSize(new Size(Px(780), Px(475)));
        LayoutFrame();
        rail.SuspendLayout();
        used = 0;
        Add(rail, "CodecGuard", 14, 19, RailWidth - 28, 44, c =>
        {
            c.G.DrawIcon(AppMark.Icon, c.Rect(4, 6, 32, 32));
            c.Text("CodecGuard", 45, 0, c.W - 45, c.H, 18, c.P.Ink, true);
        });
        string[] glyphs = ["\uE80F", "\uE7F6", "\uE81C", "\uE713", "\uE946"];
        foreach (var target in Enum.GetValues<Page>())
        {
            if (target is Page.QuickStart or Page.Diagnostics) continue;
            int top = target == Page.About ? (int)(rail.Height * 96d / DeviceDpi) - 58 : 87 + (int)target * 48;
            var button = Add(rail, target.ToString(), 10, top, RailWidth - 20, 42, c =>
            {
                bool active = target == page || (page == Page.QuickStart && target == Page.Dashboard) ||
                    (page == Page.Diagnostics && target == diagnosticsOrigin);
                if (active || c.Hot) c.Box(0, 0, c.W, c.H, 7, active ? c.P.Tint : c.P.Card);
                if (active) c.Box(0, 10, 4, 22, 2, c.P.Accent);
                c.Symbol(glyphs[(int)target], 9, 5, 32, 17, active ? c.P.Accent : c.P.Ink);
                c.Text(target.ToString(), 48, 0, c.W - 52, c.H, 14, c.P.Ink, active);
            }, () => Navigate(target));
            if (target == Page.About)
            {
                button.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                Hint(button, "Build, monitoring status, diagnostics, credits, licenses and repository");
            }
        }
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
        ClosePicker(false);
        if (destination == Page.Diagnostics && page != Page.Diagnostics)
            diagnosticsOrigin = page == Page.Settings ? Page.Settings : Page.About;
        page = destination;
        ResetPreview();
        selected = device;
        resetScroll = true;
        rail.Invalidate(true);
        RequestUpdate();
    }

    // Rebind existing buffered surfaces in place. Recreating child windows here
    // causes a visible flash and loses keyboard focus on every settings change.
    private Surface Add(Panel parent, string label, int left, int top, int w, int height,
        Action<Canvas> draw, Action? click = null, string? tip = null)
    {
        bool create = used == parent.Controls.Count;
        var item = create ? new Surface(this) : (Surface)parent.Controls[used];
        item.TabIndex = used++;
        item.Bounds = new Rectangle(Px(left), Px(top), Px(w), Px(height));
        item.Bind(label, draw, click);
        if (create)
        {
            parent.Controls.Add(item);
            if (parent == body) item.GotFocus += (_, _) => { if (MouseButtons == MouseButtons.None) Reveal(item); };
        }
        Hint(item, tip);
        return item;
    }

    private void Hint(Surface item, string? tip)
    {
        if (item.AccessibleDescription == tip) return;
        item.AccessibleDescription = tip;
        tips.SetToolTip(item, tip);
    }

    private Surface Row(string label, int height, Action<Canvas> draw, Action? click = null, int gap = 9, string? tip = null)
    {
        var row = Add(body, label, x, y, width, height, draw, click, tip);
        y += height + gap;
        return row;
    }

    private void Columns(Action first, Action second, int threshold = 856, int gap = 24)
    {
        if (width < threshold) { first(); second(); return; }
        int start = y, left = x, full = width;
        width = (full - gap) / 2;
        first();
        int bottom = y;
        y = start;
        x = left + width + gap;
        second();
        x = left;
        width = full;
        y = Math.Max(bottom, y);
    }

    private void Across<T>(T[] choices, Action<T> add)
    {
        int left = x, top = y, full = width;
        width = (full - (choices.Length - 1) * 8) / choices.Length;
        foreach (var choice in choices)
        {
            y = top;
            add(choice);
            x += width + 8;
        }
        x = left;
        width = full;
    }

    private void Header(string title, string? action = null, Action? click = null, string? tip = null)
    {
        Add(body, title, x, y, width - (click == null ? 0 : 132), 45,
            c => c.Text(title, 0, 0, c.W, c.H, 28, c.P.Ink, true), tip: tip);
        if (action != null && click != null)
            Add(body, action, x + width - 120, y + 5, 120, 35, c =>
            {
                c.Card();
                c.Text(action, 0, 0, c.W, c.H, 13, c.P.Ink, true, true);
            }, click);
        y += 59;
    }

    private void Section(string title, string? tip = null)
    {
        y += 7;
        Row(title, 30, c => c.Text(title, 0, 0, c.W, c.H, 16, c.P.Ink, true), gap: 7, tip: tip);
    }

    private void Note(string line, bool warning = false, string? tip = null)
    {
        Row(line, 34, c =>
        {
            var color = warning ? c.P.Warning : c.P.Muted;
            c.Symbol(warning ? "\uE7BA" : "\uE946", 0, 3, 28, 15, color);
            c.Text(line, 33, 0, c.W - 33, c.H, 13, color);
        }, gap: 5, tip: tip ?? line);
    }

    private void RenderPage()
    {
        if (rendering || body.Width <= 0) return;
        rendering = true;
        rail.Invalidate(true);
        if (selected?.IsDisposed == true) selected = null;
        if (app.Recovering || resetScroll || page != Page.Settings) ClosePicker(false);
        cooldownRefresh?.Stop();
        int offset = resetScroll ? 0 : scroll.Offset;
        resetScroll = false;
        int available = (int)(body.Width * 96d / DeviceDpi);
        width = Math.Min(1120, available - PaddingX * 2);
        x = (available - width) / 2;
        body.SuspendLayout();
        try
        {
            used = 0;
            y = 21;
            switch (page)
            {
                case Page.Dashboard: Overview(); break;
                case Page.Devices: DevicePage(); break;
                case Page.Activity: History(); break;
                case Page.Settings: Settings(); break;
                case Page.About: About(); break;
                case Page.QuickStart: GuidePage(); break;
                case Page.Diagnostics: Diagnostics(); break;
            }
            while (body.Controls.Count > used)
            {
                var old = body.Controls[^1];
                tips.SetToolTip(old, null);
                old.Dispose();
            }
            body.Height = Math.Max(ClientSize.Height, Px(y + 16));
            scroll.Visible = scroll.Maximum > 0;
            scroll.MoveTo(offset);
        }
        finally
        {
            body.ResumeLayout();
            rendering = false;
        }
    }

    private IEnumerable<DeviceMenu> Ordered => app.Devices.Values.OrderByDescending(d => d.Connected)
        .ThenByDescending(d => d.Latest?.At).ThenBy(d => d.DeviceName);

    private void Overview()
    {
        if (app.Recovering) Header("Dashboard", "Cancel retry", () => app.StopRecovery("Recovery canceled"));
        else if (app.Demo) Header("Dashboard");
        else Header("Dashboard", "Refresh", () => app.RefreshDevices());
        if (CodecCatalog.Experimental) Note("Experimental codecs · Windows chooses the final codec.", true);
        if (guide.Pending) Command("Resume quick start", () => Navigate(Page.QuickStart));
        if (guide.SaveFailed) Note("Could not save quick start progress on this PC.", true);
        var main = Ordered.FirstOrDefault(d => d.Connected != false);
        Hero(main);
        foreach (var device in Ordered.Where(d => d.ConnectionWarning != null))
            ConnectionHelp(device);
        if (!app.Demo && !app.TraceAvailable)
            Note(app.TraceStatus, true);
        else if (app.LegacyActive && app.HasAutomatic) Note("Recovery paused while AAC Guard is running.", true);
        else if (!app.Demo && app.InventoryStatus.Contains("stopped")) Note(app.InventoryStatus, true);
        Columns(() =>
        {
            Section("Audio devices", "Select a device to set its preferred codec.");
            foreach (var device in Ordered.Take(3)) DeviceRow(device);
            if (app.Devices.Count == 0) Note(app.InventoryStatus);
            if (app.Devices.Count > 3)
                Row("All devices", 36, c => c.Text("View all devices  →", 0, 0, c.W, c.H, 14, c.P.Accent, true), () => Navigate(Page.Devices));
        }, () =>
        {
            Section("Recent activity");
            if (app.Activity.Count == 0) Note("No events yet");
            foreach (var entry in app.Activity.Take(2)) ActivityRow(entry);
        }, CodecCatalog.Experimental ? 1100 : 960);
    }

    private void Hero(DeviceMenu? device)
    {
        string title = device?.DeviceName ?? "No connected headphones";
        var sample = device?.Latest;
        string codec = sample?.Codec.Label() ?? (device == null ? "Waiting for a connection" : device.Connected == false ? "Offline" : "Codec unknown");
        string subtitle = sample is { } n ? $"{n.SampleRate / 1000d:0.#} kHz   ·   Last observed at {n.At:HH:mm:ss}"
            : device == null ? "Connect a paired Bluetooth audio device." : device.Connected == false ? "Preferences apply when connected." : "Waiting for a Bluetooth negotiation";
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
            c.Text(codec, 24, 52, start - 22, 59, sample.HasValue ? (codec.Length > 8 ? 30 : 42) : 24, Color.White, true);
            c.Text(subtitle, 25, 115, start - 5, 30, 14, soft);
        }, tip: sample == null ? "Windows reports the codec when Bluetooth audio connects. Play audio or reconnect to get a new reading." : $"{title} · {codec} · {subtitle}");
    }

    private void DeviceRow(DeviceMenu d, Action? choose = null)
    {
        var state = d.Connected switch { true => "Connected", false => "Offline", _ => "Observed" };
        if (d.Latest is { } n) state += $"   ·   {n.Codec.Label()}   ·   {n.SampleRate / 1000d:0.#} kHz";
        string pref = choose != null ? "Choose" : d.RecoveryEnabled ? $"Auto · {d.Preferred.Label()}" :
            d.Preferred == Codec.Unknown ? "Monitor only" : $"Target · {d.Preferred.Label()}";
        Row($"{d.DeviceName}, {state}, {pref}", 76, c =>
        {
            c.Card();
            c.Box(15, 16, 44, 44, 11, c.Hot ? c.P.Card : c.P.Tint);
            c.Symbol("\uE7F6", 15, 16, 44, 21, c.P.Accent);
            int prefWidth = pref.Length > 16 ? 156 : 118;
            c.Text(d.DeviceName, 74, 11, c.W - 126 - prefWidth, 27, 15, c.P.Ink, true);
            c.Text(state, 74, 37, c.W - 126 - prefWidth, 25, 13, d.Connected == true ? c.P.Good : c.P.Muted);
            c.Text(pref, c.W - 42 - prefWidth, 0, prefWidth, c.H, 13, c.P.Muted, center: true);
            c.Symbol("\uE76C", c.W - 40, 23, 30, 13, c.P.Muted);
        }, choose ?? (() => Navigate(Page.Devices, d)), tip: $"{d.DeviceName} · {state} · {pref}");
    }

    private void Option(string name, bool chosen, Action select, bool enabled = true, string? tip = null)
    {
        Row(name + (chosen ? ", selected" : ""), 46, c =>
        {
            if (chosen) c.Box(0, 0, c.W, c.H, 9, c.P.Tint, c.P.Accent);
            else c.Card();
            c.Symbol(chosen ? "\uE73E" : "\uEA3A", 9, 7, 32, 16, chosen ? c.P.Accent : c.P.Muted);
            c.Text(name, 44, 0, c.W - 49, c.H, 14, enabled ? c.P.Ink : c.P.Muted, chosen);
        }, enabled ? select : null, 5, tip);
    }

    private void Command(string name, Action click, string? tip = null, bool primary = false)
    {
        Row(name, 42, c =>
        {
            if (primary) c.Box(0, 0, c.W, c.H, 9, c.P.Accent, c.Hot ? c.P.Ink : c.P.Accent);
            else c.Card();
            c.Text(name, 8, 0, c.W - 16, c.H, 14, primary ? c.P.Background : c.P.Accent, true, true);
        }, click, 6, tip);
    }

    private System.Windows.Forms.Timer? cooldownRefresh;

    private void ConnectionHelp(DeviceMenu device)
    {
        const string action = "Open Bluetooth settings";
        string warning = device.ConnectionWarning!;
        string text = $"{device.DeviceName} · {warning}";
        Row($"{text} {action}", 66, c =>
        {
            c.Card();
            c.Symbol("\uE7BA", 10, 17, 32, 17, c.P.Warning);
            c.Text(device.DeviceName, 50, 7, c.W - 220, 24, 14, c.P.Ink, true);
            c.Text(warning, 50, 31, c.W - 220, 25, 13, c.P.Warning);
            c.Text("Bluetooth settings", c.W - 160, 0, 122, c.H, 13, c.P.Accent, true, true);
            c.Symbol("\uE8A7", c.W - 38, 18, 30, 14, c.P.Accent);
        }, () => OpenLink("ms-settings:bluetooth"), tip: $"{action}\n{text}");
    }

    private bool ShowCooldown(DeviceMenu device)
    {
        if (app.CooldownUntil(device) is not { } end) return false;
        Note($"Retries paused until {end.LocalDateTime:T}", tip: "Only this device is paused. Expiry never disconnects it.");
        // One wake-up only while this page is visible. No background polling.
        if (cooldownRefresh == null)
        {
            cooldownRefresh = new();
            cooldownRefresh.Tick += (_, _) => { cooldownRefresh.Stop(); RequestUpdate(); };
        }
        cooldownRefresh.Interval = (int)Math.Clamp((end - DateTimeOffset.Now).TotalMilliseconds + 100, 100, int.MaxValue);
        cooldownRefresh.Start();
        return true;
    }

    private void DevicePage()
    {
        if (selected == null)
        {
            if (app.Demo) Header("Devices");
            else Header("Devices", "Refresh", () => app.RefreshDevices());
            var devices = Ordered.ToArray();
            if (devices.Length == 0) Note(app.InventoryStatus);
            for (int i = 0; i < devices.Length; i += 2)
                Columns(() => DeviceRow(devices[i]), () =>
                {
                    if (i + 1 < devices.Length) DeviceRow(devices[i + 1]);
                }, CodecCatalog.Experimental ? 1100 : 960);
            return;
        }
        var device = selected;
        Header("Device preferences", "All devices", () => Navigate(Page.Devices));
        Hero(device);
        if (device.ConnectionWarning != null) ConnectionHelp(device);
        Columns(() =>
        {
            Section("Codec preference", "Choosing a codec alone only previews recovery. Windows picks the codec.");
            CodecOptions(device);
        }, () =>
        {
            if (app.Demo)
            {
                Section("Simulate negotiation", "These sample events never affect real headphones.");
                CodecGrid(codec =>
                    Command($"Simulate {codec.Label()}",
                        () => device.Record(new(device.Address, codec, 48000, DateTimeOffset.Now))));
            }
            else if (app.CanSave)
            {
                Section("Recovery");
                Switch("Automatic recovery", device.RecoveryEnabled, device.ToggleRecovery, device.Preferred != Codec.Unknown,
                    device.Preferred == Codec.Unknown ? "Choose a preferred codec first." :
                    "Retry future fallback connections for this device. Playback may switch to speakers.");
                if (app.Recovering) Command("Cancel retry", () => app.StopRecovery("Recovery canceled"));
                else if (device.RecoveryEnabled && !ShowCooldown(device) && app.CanRetry(device))
                    Command(device.RetryLabel, () => app.RequestRetry(device),
                        "Retry now using your recovery settings. This interrupts audio. Windows chooses the final codec.", true);
                if (device.RecoveryEnabled && !app.TraceAvailable) Note("Monitoring unavailable", true, app.TraceStatus);
                else if (device.RecoveryEnabled && app.LegacyActive) Note("AAC Guard is running", true);
            }
            if (device.ConnectionWarning == null && device.Verdict is not ("Waiting for next negotiation" or "Observed only" or "Observed" or "Waiting for data"))
                Note(device.Verdict);
        }, 1020);
    }

    private void CodecGrid(Action<Codec> add)
    {
        var codecs = Enum.GetValues<Codec>();
        foreach (var row in codecs.Chunk(CodecCatalog.Experimental ? 2 : 3))
            Across(row, add);
    }

    private void CodecOptions(DeviceMenu device)
    {
        if (CodecCatalog.Experimental)
            Note("Experimental targets · A retry cannot force a codec.", true,
                "The additional codecs lack hardware testing. Only try codecs supported by your headset and Windows driver.");
        CodecGrid(codec =>
            Option(codec.OptionLabel(), codec == device.Preferred, () => device.Choose(codec), app.CanSave,
                codec == Codec.Unknown ? "Observe connections without retries." :
                "Preview this preference. Changing codecs turns off automatic recovery until you opt in again."));
        if (!app.CanSave) Note("Profiles unreadable. Editing is disabled.", true);
    }

    private void ActivityRow(ActivityEntry entry)
    {
        Row($"{entry.Time:T}, {entry.Device}, {entry.Message}", 58, c =>
        {
            c.Card();
            c.Text(entry.Time.ToString("HH:mm:ss"), 15, 0, 73, c.H, 13, c.P.Muted);
            c.Text(entry.Device, 99, 5, c.W - 116, 23, 14, c.P.Ink, true);
            c.Text(entry.Message, 99, 28, c.W - 116, 23, 13, c.P.Muted);
        }, gap: 5, tip: $"{entry.Device}\n{entry.Message}");
    }

    private void History()
    {
        const string tip = "The last 100 events stay in memory until you exit CodecGuard.";
        if (app.Activity.Count == 0)
        {
            Header("Activity", tip: tip);
            Note("No events yet");
        }
        else Header("Activity", "Clear history", app.ClearActivity, tip);
        foreach (var entry in app.Activity) ActivityRow(entry);
    }

    private void Switch(string name, bool enabled, Action toggle, bool available = true, string? tip = null)
    {
        Row(name + (enabled ? ", on" : ", off"), 46, c =>
        {
            c.Card();
            c.Text(name, 16, 0, c.W - 122, c.H, 14, available ? c.P.Ink : c.P.Muted);
            c.Text(enabled ? "On" : "Off", c.W - 98, 0, 32, c.H, 13, c.P.Muted, center: true);
            c.Box(c.W - 54, 13, 39, 21, 10, enabled ? c.P.Accent : c.P.Background, enabled ? c.P.Accent : c.P.Muted);
            c.Box(c.W - (enabled ? 36 : 50), 17, 14, 13, 6, enabled ? c.P.Card : c.P.Muted);
        }, available ? toggle : null, 5, tip);
    }

    private void Pick(string name, int current, int[] presets, int defaultValue, int min, int max,
        string unit, Action<int> save, string tip)
    {
        Surface? row = null;
        row = Row($"{name}, {current}{unit}", 46, c =>
        {
            c.Card();
            c.Text(name, 16, 0, c.W - 122, c.H, 14, app.Recovering ? c.P.Muted : c.P.Ink);
            c.Text($"{current}{unit}", c.W - 110, 0, 72, c.H, 14, c.P.Accent, true, true);
            c.Symbol(picker?.Source == row ? "\uE70E" : "\uE70D", c.W - 41, 10, 26, 12, c.P.Muted);
        }, app.Recovering ? null : () =>
        {
            bool closing = picker?.Source == row;
            ClosePicker(false);
            if (closing || app.Recovering) return;
            Reveal(row!);
            tips.Active = false;
            picker = new ValuePicker(this, row!, presets, defaultValue, min, max, current, unit, save);
            row!.Invalidate();
        }, 5, tip);
    }

    private void Settings()
    {
        Header("Settings", "Exit CodecGuard", app.ExitThread);
        var settings = app.Settings;
        var defaults = new Preferences();
        Columns(() =>
        {
            Section("Startup and exit");
            if (Login.Installed && !app.Demo)
                Switch("Start silently at sign-in", app.StartupEnabled, app.ToggleStartup,
                    tip: "Start monitoring in the system tray when you sign in.");
            Switch("Exit after successful recovery", settings.ExitOnRecovery,
                () => app.UpdateSettings(settings with { ExitOnRecovery = !settings.ExitOnRecovery }), !app.Recovering,
                "Exit after a verified reconnect. All monitoring stops until you reopen CodecGuard.");
            Switch("Show recovery notifications", settings.Notify,
                () => app.UpdateSettings(settings with { Notify = !settings.Notify }), !app.Recovering,
                "Show a Windows notification for retries and verified recoveries.");
            Section("Appearance");
            Across(Enum.GetValues<Appearance>(), theme =>
                Option(theme == Appearance.System ? "System" : theme.ToString(),
                    theme == app.Appearance, () => app.SetAppearance(theme),
                    tip: theme == Appearance.System ? "Follow the Windows app theme." : $"Always use the {theme.ToString().ToLowerInvariant()} theme."));
        }, () =>
        {
            Section("Automatic recovery", "Shared by devices with recovery enabled. Microphone use blocks retries for another 15 seconds after capture ends.");
            if (app.Recovering) Note("Recovery settings are locked during a retry.");
            Pick("Maximum attempts", settings.Attempts, [1, 2], defaults.Attempts, 1, Preferences.MaxAttempts, "",
                v => app.UpdateSettings(settings with { Attempts = v }), "Each reconnect request counts, including a retry after Windows rejects a connection.");
            Pick("Wait before disconnecting", settings.GraceSeconds, [2, 4, 8], defaults.GraceSeconds,
                Preferences.MinGrace, Preferences.MaxDelay, " s",
                v => app.UpdateSettings(settings with { GraceSeconds = v }), "Time to cancel a retry before Bluetooth audio disconnects.");
            Pick("Wait before reconnecting", settings.ReconnectSeconds, [3, 5, 8], defaults.ReconnectSeconds,
                Preferences.MinReconnect, Preferences.MaxDelay, " s",
                v => app.UpdateSettings(settings with { ReconnectSeconds = v }), "How long to leave the audio connection closed before requesting a reconnect.");
            Pick("Cooldown after failure", settings.CooldownMinutes, [1, 3, 5, 10], defaults.CooldownMinutes,
                1, Preferences.MaxCooldown, " min",
                v => app.UpdateSettings(settings with { CooldownMinutes = v }), "Block retries for this device after a failed recovery.");
            if (app.Recovering) Command("Cancel retry", () => app.StopRecovery("Recovery canceled"));
            Section("Monitoring");
            Note(app.Demo ? "Simulation mode" : app.TraceStatus, !app.TraceAvailable && !app.Demo,
                app.Demo ? "Sample devices and temporary preferences only." :
                "Choose a device to enable automatic recovery. Closing this window keeps monitoring active.");
            Columns(() => Command("Quick start", () => GuideGo(GuideStep.Find), "Walk through device setup and monitoring."),
                () => Command("Diagnostics", () => Navigate(Page.Diagnostics), "Preview a report before saving it as a text file."), 0, 8);
        }, 960);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ClosePicker(false);
            driverQuery?.Cancel();
            cooldownRefresh?.Dispose();
            tips.Dispose();
            Fonts.Dispose();
        }
        base.Dispose(disposing);
    }
}
