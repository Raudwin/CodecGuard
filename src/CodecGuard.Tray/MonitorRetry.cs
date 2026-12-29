namespace CodecGuard.Tray;

// UI-thread one-shot retry for a failed watcher or helper. A healthy monitor
// has no running timer. A rapid ready/fail loop still backs off.
internal sealed class MonitorRetry : IDisposable
{
    private static readonly int[] Delays = [3, 6, 15, 30, 60, 120, 300];
    private readonly System.Windows.Forms.Timer timer = new();
    private int index;
    private long? onlineSince;
    internal bool Pending => timer.Enabled;

    internal MonitorRetry(Action retry)
    {
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            retry();
        };
    }

    internal void Ready(long now)
    {
        timer.Stop();
        onlineSince ??= now;
    }

    internal int Schedule(long now)
    {
        if (Pending) return timer.Interval / 1000;
        if (onlineSince is long start && now - start >= 60_000) index = 0;
        onlineSince = null;
        int seconds = Delays[index];
        index = Math.Min(index + 1, Delays.Length - 1);
        timer.Interval = seconds * 1000;
        timer.Start();
        return seconds;
    }

    internal void Stop() => timer.Stop();
    public void Dispose() => timer.Dispose();
}
