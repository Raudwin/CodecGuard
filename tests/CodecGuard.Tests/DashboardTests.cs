using CodecGuard.Core;
using CodecGuard.Tray;
using Appearance = CodecGuard.Tray.Appearance;

internal static class DashboardTests
{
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
    }
}
