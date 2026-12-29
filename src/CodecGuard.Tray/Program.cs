using System.Security.Principal;
namespace CodecGuard.Tray;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool demo = args.Contains("--demo");
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            if (!args.Contains("--tray"))
                MessageBox.Show("Open CodecGuard normally. Only its trace helper runs as administrator.", "CodecGuard");
            Environment.ExitCode = 1;
            return;
        }
        bool silent = args.Contains("--tray");
        string name = demo ? @"Local\CodecGuardDemo" : @"Local\CodecGuard";
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".OpenDashboard");
        using var single = new Mutex(true, name, out bool first);
        if (!first)
        {
            if (!silent) open.Set();
            return;
        }
        try
        {
            using var app = new MonitorContext(demo, allowRecovery: !demo);
            if (!demo) app.StartTrace();
            if (!silent) app.OpenDashboard();
            var listener = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => app.RequestDashboard(),
                null, Timeout.Infinite, executeOnlyOnce: false);
            try { Application.Run(app); }
            finally { listener.Unregister(null); }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not start CodecGuard.\n{ex.Message}",
                "CodecGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
