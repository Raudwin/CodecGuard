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

        IEnumerable<Surface> Items() => form.Controls.OfType<Panel>()
            .SelectMany(p => p.Controls.OfType<Surface>());
        void Click(string name)
        {
            Items().First(c => c.AccessibleName == name && c.TabStop).PerformClick();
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
        Click("Exit after successful recovery, off");
        check(demo.Settings.ExitOnRecovery, "exit-after-recovery switch changes the session option");
        Click("Dark");
        form.ApplyTheme();
        Application.DoEvents();
        check(form.Colors.Dark, "dark mode");
        Click("Light");
        form.ApplyTheme();
        Application.DoEvents();
        check(!form.Colors.Dark, "light mode");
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
