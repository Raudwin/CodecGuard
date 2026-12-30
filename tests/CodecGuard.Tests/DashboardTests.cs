using CodecGuard.Core;
using CodecGuard.Tray;
using System.Reflection;
using System.Runtime.InteropServices;
using Appearance = CodecGuard.Tray.Appearance;

internal static class DashboardTests
{
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr param, IntPtr data);

    internal static void Run(Action<bool, string> check)
    {
        using var demo = new MonitorContext(true);
        using var form = new Dashboard(demo)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-16000, -16000),
            ShowInTaskbar = false
        };
        form.Show();

        void Snapshot(Control window, string name)
        {
            if (Environment.GetEnvironmentVariable("CODECGUARD_PREVIEWS") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            using var image = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
            image.Save(Path.Combine(directory, name + ".png"));
        }

        IEnumerable<Surface> Items() => form.Controls.OfType<Panel>()
            .SelectMany(p => p.Controls.OfType<Surface>());
        void Click(string name)
        {
            Items().First(c => c.AccessibleName == name && c.TabStop).PerformClick();
            Application.DoEvents();
        }
        void Key(Control input, Keys key)
        {
            var message = Message.Create(input.Handle, 0x100, (IntPtr)key, IntPtr.Zero);
            input.PreProcessMessage(ref message);
            Application.DoEvents();
        }

        check(Items().Any(c => c.AccessibleName!.StartsWith("Demo 1, Connected")), "dashboard shows demo devices");
        Click("Devices");
        Items().First(c => c.AccessibleName!.StartsWith("Demo 1, Connected")).PerformClick();
        Application.DoEvents();
        Click("Prefer AAC");
        form.RequestUpdate();
        Application.DoEvents();
        check(demo.Devices[1].Preferred == Codec.Aac &&
            Items().Any(c => c.AccessibleName == "Prefer AAC, selected"), "dashboard updates tray preference");
        demo.Devices[1].Choose(Codec.Sbc);
        form.RequestUpdate();
        Application.DoEvents();
        check(Items().Any(c => c.AccessibleName == "Prefer SBC, selected"), "tray updates dashboard selection");
        Click("Simulate AAC");
        check(demo.Devices[1].Latest?.Codec == Codec.Aac && demo.Activity[0].Message.Contains("Would retry"),
            "simulation records a preview without reconnecting");
        Click("Activity");
        Click("Clear history");
        check(demo.Activity.Count == 0, "clear session activity");
        Click("Settings");
        var toggle = Items().First(c => c.AccessibleName == "Exit after successful recovery, off");
        var handle = toggle.Handle;
        toggle.Focus();
        Click("Exit after successful recovery, off");
        form.RequestUpdate();
        Application.DoEvents();
        check(!toggle.IsDisposed && toggle.Handle == handle && toggle.Focused &&
            toggle.AccessibleName == "Exit after successful recovery, on" && toggle.AccessibleDescription?.Length > 0,
            "toggle retains its window, focus and help while updating");
        check(demo.Settings.ExitOnRecovery, "exit-after-recovery switch changes the session option");
        Click("Dark");
        form.ApplyTheme();
        Application.DoEvents();
        check(form.Colors.Dark, "dark mode");
        Snapshot(form, "settings");
        check(AppearanceStore.Parse(["Dark"]) == (Appearance.Dark, TextSmoothing.ClearType) &&
            AppearanceStore.Parse(["Light", "Grayscale"]) == (Appearance.Light, TextSmoothing.Grayscale),
            "old themes load with ClearType and saved grayscale mode is restored");
        Click("Grayscale");
        form.ApplyTheme();
        Application.DoEvents();
        check(form.Colors.Smoothing == TextSmoothing.Grayscale && form.Colors.Dark &&
            Items().Any(c => c.AccessibleName == "Grayscale, selected"), "grayscale applies without changing theme");
        Snapshot(form, "settings-grayscale");
        // Drawing centered buttons must not change subsequent paragraph layout.
        using (var sample = new Bitmap(160, 80))
        using (var graphics = Graphics.FromImage(sample))
        {
            var font = form.Fonts.At("Segoe UI", 14);
            graphics.Clear(Color.Black);
            form.Colors.DrawText(graphics, "First line\nSecond line", font, new Rectangle(0, 0, 160, 80),
                Color.White, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            var ink = (from y in Enumerable.Range(0, sample.Height)
                       from x in Enumerable.Range(0, sample.Width)
                       let pixel = sample.GetPixel(x, y)
                       where pixel.R > 0
                       select (x, y, pixel)).ToArray();
            check(ink.Any(p => p.x < 10 && p.y < 17) && ink.Any(p => p.x < 10 && p.y > 20),
                "grayscale paragraphs wrap and retain left alignment");
            check(ink.Any(p => p.pixel.R < 255) && ink.All(p => p.pixel.R == p.pixel.G && p.pixel.G == p.pixel.B),
                "grayscale smooths edges without colored subpixels");
        }
        Click("Light");
        form.ApplyTheme();
        Application.DoEvents();
        check(!form.Colors.Dark && form.Colors.Smoothing == TextSmoothing.Grayscale, "switching theme keeps text smoothing");
        Snapshot(form, "light-grayscale");
        Click("Dark");
        Click("ClearType");
        form.ApplyTheme();
        Application.DoEvents();
        check(form.Colors.Smoothing == TextSmoothing.ClearType && form.Colors.Dark, "restore ClearType");
        Click("Maximum attempts, 2");
        check(form.Controls.OfType<ValuePicker>().Single().BackColor == form.Colors.Card,
            "open themed picker");
        Click("Maximum attempts, 2");
        check(!form.Controls.OfType<ValuePicker>().Any(), "second click closes the picker");
        Click("Cooldown after failure, 3 min");
        var picker = form.Controls.OfType<ValuePicker>().Single();
        check(form.GetChildAtPoint(new Point(picker.Left + 8, picker.Top + 8)) == picker &&
            form.ClientRectangle.Contains(picker.Bounds), "picker is on top and inside the window");
        Snapshot(picker, "picker");
        check(picker.Controls.Cast<Surface>().Select(c => c.AccessibleName)
            .SequenceEqual(["1 min", "3 min, selected", "5 min", "10 min", "Custom"]),
            "cooldown uses the original presets and Custom");
        Click("Custom");
        var editor = picker.Controls.OfType<TextBox>().Single();
        check(editor.Focused && editor.SelectedText == "3" && picker.Source.Width > picker.Width,
            "custom replaces choices with a focused inline field");
        editor.Text = "17";
        Snapshot(picker, "custom");
        foreach (var invalid in new[] { "", "-1", "3.5", "abc", "0", "31", "99999999999" })
        {
            editor.Text = invalid;
            Key(editor, Keys.Enter);
            check(demo.Settings.CooldownMinutes == 3 && !picker.IsDisposed &&
                !picker.Controls.OfType<Surface>().Single(c => c.AccessibleName == "Apply").Enabled,
                "custom rejects invalid input without saving");
        }
        editor.Text = "17";
        Key(editor, Keys.Enter);
        form.RequestUpdate();
        Application.DoEvents();
        check(demo.Settings.CooldownMinutes == 17 && !form.Controls.OfType<ValuePicker>().Any(),
            "Enter saves custom minutes and dismisses");
        Click("Cooldown after failure, 17 min");
        Click("Custom, selected");
        editor = form.Controls.OfType<ValuePicker>().Single().Controls.OfType<TextBox>().Single();
        editor.Text = "8";
        Key(editor, Keys.Escape);
        check(!form.Controls.OfType<ValuePicker>().Any() && demo.Settings.CooldownMinutes == 17,
            "Escape retains the previous custom value");
        Click("Wait before disconnecting, 4 s");
        Click("Custom");
        editor = form.Controls.OfType<ValuePicker>().Single().Controls.OfType<TextBox>().Single();
        editor.Text = "13";
        Click("Apply");
        check(demo.Settings.GraceSeconds == 13, "checkmark applies a custom delay");
        form.RequestUpdate();
        Application.DoEvents();
        Click("Wait before disconnecting, 13 s");
        Click("4 s");
        check(demo.Settings.GraceSeconds == 4, "preset restores the default delay");
        form.ClientSize = new Size(1600, 860);
        Application.DoEvents();
        check(toggle.Right < Items().Single(c => c.AccessibleName == "Maximum attempts, 2").Left,
            "wide settings use separate columns");
        Snapshot(form, "wide");
        form.Size = form.MinimumSize;
        Application.DoEvents();
        var scroll = form.Controls.OfType<PageScroll>().Single();
        SendMessage(toggle.Handle, 0x020A, new IntPtr(-120 << 16), IntPtr.Zero); // WM_MOUSEWHEEL
        check(SystemInformation.MouseWheelScrollLines == 0 || scroll.Offset > 0, "wheel over a toggle scrolls the page");
        scroll.MoveTo(int.MaxValue);
        check(scroll.Visible && scroll.Offset == scroll.Maximum && scroll.Offset > 0, "themed scroll reaches page bottom");
        Click("Show recovery notifications, off");
        form.RequestUpdate();
        Application.DoEvents();
        check(scroll.Offset == scroll.Maximum, "settings change preserves scrolling");
        Snapshot(form, "scrolled");
        Click("About");
        check(Items().Any(c => c.AccessibleName!.StartsWith("CodecGuard, Version " + Dashboard.Build.Split('+')[0])) &&
            Items().Any(c => c.AccessibleName == "Monitoring, Simulation") &&
            Items().Any(c => c.AccessibleName == "Recovery, Disabled in simulation"),
            "About shows the running build and monitoring status");
        check(Items().Any(c => c.AccessibleDescription == "https://github.com/Raudwin/CodecGuard" && c.TabStop) &&
            Items().Any(c => c.AccessibleName == "CodecGuard license, No project license specified") &&
            Items().Any(c => c.AccessibleName == "Bluetooth Audio Switch, MIT license" &&
                             File.Exists(c.AccessibleDescription) && c.TabStop),
            "About links to the repository and separates the third-party license");
        Snapshot(form, "about-small");
        form.ClientSize = new Size(910, 685);
        Application.DoEvents();
        Snapshot(form, "about");
        Click("Settings");
        foreach (bool dark in new[] { true, false })
        {
            using var dialog = new RecoveryPrompt("soundcore Q20i", Codec.Aac, new(Attempts: 5),
                new Palette(dark, dark ? TextSmoothing.ClearType : TextSmoothing.Grayscale))
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-16000, -16000)
            };
            dialog.Show();
            Application.DoEvents();
            check(dialog.Controls.OfType<Surface>().Any(c => c.AccessibleName!.Contains("switch to speakers") &&
                c.AccessibleName.Contains("Microphone checks can miss calls")),
                "recovery confirmation retains playback and microphone warnings");
            check(dialog.BackColor == dialog.Colors.Background && dialog.ActiveControl == dialog.CancelButton,
                "recovery dialog uses the selected theme and defaults to Cancel");
            Snapshot(dialog, dark ? "prompt-dark" : "prompt-light");
            dialog.Close();
            using var confirm = new RecoveryPrompt("Studio", Codec.Sbc, new(Attempts: 1), new Palette(dark))
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-16000, -16000)
            };
            confirm.Shown += (_, _) => confirm.BeginInvoke(() =>
            {
                if (dark) confirm.CancelButton!.PerformClick();
                else confirm.Controls.OfType<Surface>().Single(c => c.AccessibleName == "Enable recovery").PerformClick();
            });
            check(confirm.ShowDialog(form) == (dark ? DialogResult.Cancel : DialogResult.OK),
                "recovery dialog returns the chosen consent");
        }
        form.ClientSize = new Size(910, 685);
        Click("Light");
        form.ApplyTheme();
        Application.DoEvents();
        check(!form.Colors.Dark, "light mode");
        Snapshot(form, "light");
        form.Navigate(Page.Devices, demo.Devices[1]);
        Application.DoEvents();
        Snapshot(form, "device");
        Click("Dashboard");
        form.Size = form.MinimumSize;
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        form.Close();
        check(form.IsDisposed && demo.Devices.Count == 2, "closing the window keeps the monitor alive");

        // Exercise the real tray event handlers without interacting with Explorer.
        const BindingFlags nonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        var tray = (NotifyIcon)typeof(MonitorContext).GetField("tray", nonPublic)!.GetValue(demo)!;
        void LeftClick() => typeof(NotifyIcon).GetMethod("OnMouseClick", nonPublic)!.Invoke(tray,
            [new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)]);
        void OpenFromMenu() => tray.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>()
            .Single(item => item.Text == "Open CodecGuard").PerformClick();
        LeftClick();
        var dashboard = Application.OpenForms.OfType<Dashboard>().Single();
        check(IsWindowVisible(dashboard.Handle), "tray left-click opens a visible dashboard");
        ShowWindow(dashboard.Handle, 0); // SW_HIDE, as supplied by a hidden launcher
        check(!IsWindowVisible(dashboard.Handle), "dashboard hidden at native window level");
        OpenFromMenu();
        check(IsWindowVisible(dashboard.Handle), "tray menu restores a hidden dashboard");
        ShowWindow(dashboard.Handle, 0);
        LeftClick();
        check(IsWindowVisible(dashboard.Handle), "tray left-click restores a hidden dashboard");
        dashboard.WindowState = FormWindowState.Minimized;
        demo.RequestDashboard();
        Application.DoEvents();
        check(dashboard.WindowState == FormWindowState.Normal && IsWindowVisible(dashboard.Handle),
            "a dashboard request restores a minimized window");
        dashboard.Close();
        OpenFromMenu();
        var reopened = Application.OpenForms.OfType<Dashboard>().Single();
        check(reopened != dashboard && IsWindowVisible(reopened.Handle), "tray menu reopens a closed dashboard");
        reopened.Close();
    }
}
