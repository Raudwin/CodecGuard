using CodecGuard.Trace;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CodecGuard.Tray;
using Microsoft.Diagnostics.Tracing;

internal static class ResourceBenchmark
{
    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool QueryWorkingSet(IntPtr process, [Out] nuint[] buffer, int bytes);

    private static readonly nuint[] Pages = new nuint[65536];

    private static double PrivateMiB(Process process)
    {
        if (!QueryWorkingSet(process.Handle, Pages, Pages.Length * IntPtr.Size))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        int count = 0;
        // PSAPI_WORKING_SET_BLOCK bit 8 indicates a shareable page.
        for (int i = 1; i <= (int)Pages[0]; i++)
            if ((Pages[i] & 0x100) == 0) count++;
        return count * Environment.SystemPageSize / 1048576d;
    }

    public static void Run(IEnumerable<string> paths)
    {
        Application.EnableVisualStyles();
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        using var single = new Mutex(true, @"Local\CodecGuard", out bool fresh);
        if (!fresh) throw new InvalidOperationException("Exit CodecGuard before benchmarking.");
        using var app = new MonitorContext(false);
        app.StartTrace();
        Console.WriteLine($"Live codec tracing: {app.TraceAvailable}. Logical CPUs: {Environment.ProcessorCount}");
        if (!app.TraceAvailable)
        {
            foreach (string path in paths)
            {
                using var replay = new ETWTraceEventSource(path);
                int events = 0;
                BluetoothTrace.Subscribe(replay, sample =>
                {
                    app.AddSample(sample with { At = DateTimeOffset.Now });
                    events++;
                });
                replay.Process();
                Console.WriteLine($"Replayed {events} negotiations before sampling.");
            }
        }

        using var process = Process.GetCurrentProcess();
        using var timer = new System.Windows.Forms.Timer();
        string[] names = ["Tray", "Dashboard", "After close"];
        var elapsed = new Stopwatch();
        TimeSpan cpu = default, jit = default;
        Dashboard? window = null;
        int phase = 0;
        timer.Tick += (_, _) =>
        {
            if (!elapsed.IsRunning)
            {
                process.Refresh();
                _ = PrivateMiB(process);
                cpu = process.TotalProcessorTime;
                jit = System.Runtime.JitInfo.GetCompilationTime();
                elapsed.Restart();
                timer.Interval = 20000;
                return;
            }

            elapsed.Stop();
            process.Refresh();
            double cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds;
            double percent = 100 * cpuMs / elapsed.Elapsed.TotalMilliseconds / Environment.ProcessorCount;
            Console.WriteLine($"{names[phase]} ({elapsed.Elapsed.TotalSeconds:F2}s, {app.Devices.Count} devices): " +
                $"private WS {PrivateMiB(process):F1} MiB, total WS {process.WorkingSet64 / 1048576d:F1} MiB, " +
                $"private commit {process.PrivateMemorySize64 / 1048576d:F1} MiB, " +
                $"CPU {percent:F4}% ({cpuMs:F1} ms), JIT wall time {(System.Runtime.JitInfo.GetCompilationTime() - jit).TotalMilliseconds:F0} ms");
            timer.Interval = 4000;
            switch (++phase)
            {
                case 1:
                    window = app.OpenDashboard();
                    if (!app.TraceAvailable && paths.Any()) window.Text = "CodecGuard benchmark · Recorded events";
                    break;
                case 2: window!.Close(); window = null; break;
                default: timer.Stop(); app.ExitThread(); break;
            }
        };
        timer.Interval = 4000;
        timer.Start();
        Application.Run(app);
    }
}
