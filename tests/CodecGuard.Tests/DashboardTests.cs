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
        void Press(string name) =>
            Items().First(c => c.AccessibleName == name && c.TabStop).PerformClick();
        void Click(string name)
        {
            Press(name);
            Application.DoEvents();
        }
        void Key(Control input, Keys key)
        {
            var message = Message.Create(input.Handle, 0x100, (IntPtr)key, IntPtr.Zero);
            input.PreProcessMessage(ref message);
        }

        check(Items().Any(c => c.AccessibleName!.StartsWith("Demo 1, Connected")), "dashboard shows demo devices");
        Click("Devices");
        Items().First(c => c.AccessibleName!.StartsWith("Demo 1, Connected")).PerformClick();
        Application.DoEvents();
        foreach (var codec in Enum.GetValues<Codec>())
        {
            string label = codec == Codec.Unknown ? "Monitor only" : codec.Label();
            var trayChoice = demo.Devices[1].DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Tag is Codec c && c == codec);
            check(trayChoice.Text == label && Items().Any(i => i.AccessibleName == label ||
                i.AccessibleName == label + ", selected"), $"tray and dashboard show the plain {label} option");
        }
        Click("AAC");
        form.RequestUpdate();
        Application.DoEvents();
        check(demo.Devices[1].Preferred == Codec.Aac &&
            Items().Any(c => c.AccessibleName == "AAC, selected"), "dashboard updates tray preference");
        demo.Devices[1].Choose(Codec.Sbc);
        form.RequestUpdate();
        Application.DoEvents();
        check(Items().Any(c => c.AccessibleName == "SBC, selected"), "tray updates dashboard selection");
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
        check(AppearanceStore.Parse(["Dark", "Grayscale"]) == Appearance.Dark &&
            AppearanceStore.Parse(["Light", "ClearType"]) == Appearance.Light &&
            AppearanceStore.Parse(["System"]) == Appearance.System,
            "legacy smoothing preferences do not change the theme");
        check(!Items().Any(c => c.AccessibleName == "Text smoothing"), "settings omit the smoothing selector");
        using (var probe = new Surface(form))
        using (var image = new Bitmap(probe.Width, probe.Height))
        {
            bool clearType = false;
            probe.Bind("Render test", c => clearType =
                c.G.TextRenderingHint == System.Drawing.Text.TextRenderingHint.ClearTypeGridFit, null);
            probe.DrawToBitmap(image, probe.ClientRectangle);
            check(clearType, "custom controls always request ClearType");
        }
        // Picker actions are synchronous. Pumping unrelated window messages mid-edit
        // can deactivate the dashboard and dispose the editor before we inspect it.
        Press("Maximum attempts, 2");
        check(form.Controls.OfType<ValuePicker>().Single().BackColor == form.Colors.Card,
            "open themed picker");
        Press("Maximum attempts, 2");
        check(!form.Controls.OfType<ValuePicker>().Any(), "second click closes the picker");
        Press("Cooldown after failure, 3 min");
        var picker = form.Controls.OfType<ValuePicker>().Single();
        check(form.GetChildAtPoint(new Point(picker.Left + 8, picker.Top + 8)) == picker &&
            form.ClientRectangle.Contains(picker.Bounds), "picker is on top and inside the window");
        Snapshot(picker, "picker");
        check(picker.Controls.Cast<Surface>().Select(c => c.AccessibleName)
            .SequenceEqual(["1 min", "3 min, selected", "5 min", "10 min", "Custom"]),
            "cooldown uses the original presets and Custom");
        Press("Custom");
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
        Press("Cooldown after failure, 17 min");
        Press("Custom, selected");
        editor = form.Controls.OfType<ValuePicker>().Single().Controls.OfType<TextBox>().Single();
        editor.Text = "8";
        Key(editor, Keys.Escape);
        check(!form.Controls.OfType<ValuePicker>().Any() && demo.Settings.CooldownMinutes == 17,
            "Escape retains the previous custom value");
        Press("Wait before disconnecting, 4 s");
        Press("Custom");
        editor = form.Controls.OfType<ValuePicker>().Single().Controls.OfType<TextBox>().Single();
        editor.Text = "13";
        Press("Apply");
        check(demo.Settings.GraceSeconds == 13, "checkmark applies a custom delay");
        form.RequestUpdate();
        Application.DoEvents();
        Press("Wait before disconnecting, 13 s");
        Click("4 s");
        check(demo.Settings.GraceSeconds == 4, "preset restores the default delay");
        SendMessage(form.Handle, 0x0006, (IntPtr)1, IntPtr.Zero); // WM_ACTIVATE, WA_ACTIVE
        Press("Cooldown after failure, 17 min");
        Press("Custom, selected");
        editor = form.Controls.OfType<ValuePicker>().Single().Controls.OfType<TextBox>().Single();
        editor.Text = "8";
        SendMessage(form.Handle, 0x0006, IntPtr.Zero, IntPtr.Zero); // WM_ACTIVATE, WA_INACTIVE
        check(editor.IsDisposed && !form.Controls.OfType<ValuePicker>().Any() &&
            demo.Settings.CooldownMinutes == 17, "deactivation closes the editor without saving");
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
        check(Items().Any(c => c.AccessibleName == "CodecGuard by Raudwin" &&
                c.AccessibleDescription == "https://github.com/Raudwin/CodecGuard" && c.TabStop) &&
            Items().Any(c => c.AccessibleName == "CodecGuard, MIT license" && c.TabStop &&
                File.ReadAllText(c.AccessibleDescription!).Contains("Copyright (c) 2026 Raudwin")),
            "About links to CodecGuard and its MIT license");
        check(Items().Any(c => c.AccessibleName == "Credits") &&
            Items().Any(c => c.AccessibleName == "Bluetooth Audio Switch by Chris Poulter" && c.TabStop &&
                c.AccessibleDescription == "https://github.com/chrispoulter/bluetooth-audio-switch") &&
            Items().Any(c => c.AccessibleName == "Bluetooth Audio Switch, MIT license" && c.TabStop &&
                File.ReadAllText(c.AccessibleDescription!).Contains("Copyright (c) 2026 Chris Poulter")),
            "Credits links to Bluetooth Audio Switch and its original MIT notice");
        void CheckProjectLinks()
        {
            var repo = Items().Single(c => c.AccessibleName == "CodecGuard by Raudwin");
            var license = Items().Single(c => c.AccessibleName == "CodecGuard, MIT license");
            var credit = Items().Single(c => c.AccessibleName == "Bluetooth Audio Switch, MIT license");
            var support = Items().Single(c => c.AccessibleName == "Support on Ko-fi");
            check(support.TabStop && support.AccessibleDescription == "https://ko-fi.com/raudwin" &&
                support.Left == license.Left && support.Right == license.Right && support.Bottom <= license.Top &&
                support.Left > Items().Single(c => c.AccessibleName == "Project").Right,
                "About keeps the keyboard-accessible Ko-fi link beside Project at width " + form.ClientSize.Width);
            check(repo.Top == license.Top && repo.Right < license.Left && repo.Height == license.Height &&
                license.Left == credit.Left && license.Width == credit.Width && license.Right <= repo.Parent!.Width,
                "project and credits align license buttons at width " + form.ClientSize.Width);
        }
        CheckProjectLinks();
        scroll.MoveTo(scroll.Maximum);
        Snapshot(form, "about-small");
        form.ClientSize = new Size(1600, 860);
        Application.DoEvents();
        CheckProjectLinks();
        Snapshot(form, "about-wide");
        form.ClientSize = new Size(910, 685);
        Application.DoEvents();
        CheckProjectLinks();
        Snapshot(form, "about");
        demo.Devices[2].Choose(Codec.Aac);
        demo.AddSample(new(2, Codec.Aac, 48000, DateTimeOffset.Now));
        Click("Diagnostics");
        string PreviewText() => string.Join("\r\n\r\n", Items().Select(c => c.AccessibleName!)
            .Where(s => s.Contains("\r\n"))) + "\r\n";
        var snapshot = PreviewText();
        check(snapshot == DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text && snapshot.Contains("Simulation") &&
            Items().Any(c => c.AccessibleName == "Save as text…" && c.TabStop),
            "About opens a complete diagnostic preview before saving");
        Snapshot(form, "diagnostics");
        scroll.MoveTo(scroll.Maximum);
        Snapshot(form, "diagnostics-bottom");
        demo.AddSample(new(1, Codec.Sbc, 32000, DateTimeOffset.Now.AddSeconds(5)));
        form.RequestUpdate();
        Application.DoEvents();
        check(PreviewText() == snapshot && !snapshot.Contains("32000"), "events cannot silently change the preview");
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        try
        {
            form.ExportPreview(() => null);
            check(!File.Exists(path) && PreviewText() == snapshot, "canceling export keeps the preview");
            form.ExportPreview(() => Path.Combine(path, "missing.txt"));
            Application.DoEvents();
            check(Items().Any(c => c.AccessibleName!.StartsWith("Couldn’t save")) && PreviewText() == snapshot,
                "failed export offers a retry without showing paths or raw errors");
            form.ExportPreview(() => path);
            Application.DoEvents();
            check(Items().Any(c => c.AccessibleName == "Report saved.") &&
                File.ReadAllBytes(path).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(snapshot)),
                "export writes only the exact preview in UTF-8 after live changes");
            form.ExportPreview(() => { form.Navigate(Page.Diagnostics); return path; });
            Application.DoEvents();
            check(File.ReadAllText(path) == snapshot, "changing preview during file selection cancels export");
            Click("Refresh preview");
            check(PreviewText().Contains("32000") && !Items().Any(c => c.AccessibleName == "Report saved."),
                "refresh explicitly takes a new snapshot");
        }
        finally { File.Delete(path); }
        Click("Back");
        bool prompted = false;
        form.ExportPreview(() => { prompted = true; return path; });
        check(!prompted && Items().Any(c => c.AccessibleName == "Credits"), "leaving diagnostics discards the snapshot");
        Click("Settings");
        foreach (bool dark in new[] { true, false })
        {
            using var dialog = new RecoveryPrompt("soundcore Q20i", Codec.Aac, new(Attempts: 5), new Palette(dark))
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
        Click("Diagnostics");
        form.Size = form.MinimumSize;
        Application.DoEvents();
        Snapshot(form, "diagnostics-light-small");
        check(PreviewText() == DiagnosticReport.Capture(demo, DriverSnapshot.Simulation).Text, "light preview keeps all sections at minimum size");
        Click("Back");
        check(Items().Any(c => c.AccessibleName == "Quick start"), "diagnostics returns to Settings when opened there");
        form.ClientSize = new Size(910, 685);
        form.Navigate(Page.Devices, demo.Devices[1]);
        Application.DoEvents();
        Snapshot(form, "device");
        if (CodecCatalog.Experimental)
        {
            // The snapshot test above left a deliberately future-dated observation.
            demo.Devices[1].ClearSession();
            Click("aptX Adaptive");
            Click("Simulate aptX Adaptive");
            check(demo.Devices[1].Latest?.Codec == demo.Devices[1].Preferred &&
                demo.Devices[1].Preferred.Label() == "aptX Adaptive" && !demo.Recovering,
                "experimental dashboard preference and simulation agree without radio access");
            form.RequestUpdate();
            Application.DoEvents();
            Snapshot(form, "experimental");
            Click("SBC");
        }
        else check(!Items().Any(c => c.AccessibleName!.Contains("aptX")), "standard UI hides vendor targets");
        var offline = demo.Devices[1];
        offline.Report("Attempt 1", RecoveryEvent.Disconnected);
        check(offline.Latest == null, "starting a disconnect invalidates the previous codec");
        offline.Report("Failed", RecoveryEvent.ReconnectFailed);
        offline.UpdateDevice(offline.DeviceName, false);
        form.RequestUpdate();
        Application.DoEvents();
        bool HasHelp(string reason) => Items().Any(item => item.TabStop &&
            item.AccessibleName!.Contains(reason) && item.AccessibleName.Contains("Open Bluetooth settings"));
        check(HasHelp("couldn’t reconnect"), "offline recovery failure offers Windows Bluetooth settings");
        Snapshot(form, "recovery-failure");
        Click("Dashboard");
        check(HasHelp("couldn’t reconnect"), "reconnect warning survives device navigation");
        offline.Report("No confirmation", RecoveryEvent.ConfirmationTimeout);
        form.RequestUpdate();
        Application.DoEvents();
        check(HasHelp("Codec unconfirmed"), "missing codec confirmation is distinct from a failed request");
        offline.UpdateDevice(offline.DeviceName, true);
        check(offline.ConnectionWarning == null && offline.Latest == null,
            "a new connection removes old warnings without inventing a codec");
        offline.Report("No confirmation", RecoveryEvent.ConfirmationTimeout);
        demo.AddSample(new(1, Codec.Aac, 48000, DateTimeOffset.Now));
        form.RequestUpdate();
        Application.DoEvents();
        check(offline.ConnectionWarning == null && !HasHelp("Codec unconfirmed"),
            "new negotiation clears stale recovery guidance");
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
