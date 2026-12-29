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
            using var app = new MonitorContext(demo, allowRecovery: !demo);
            if (!demo) app.StartTrace();
            if (!args.Contains("--tray")) app.OpenDashboard();
            Application.Run(app);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not start CodecGuard.\n{ex.Message}",
                "CodecGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
