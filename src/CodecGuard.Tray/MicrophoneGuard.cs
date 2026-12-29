namespace CodecGuard.Tray;

// Only a monotonic timestamp crosses from Core Audio callbacks to the UI.
// Silent time, clock changes and repeated checks must not extend protection.
internal sealed class MicrophoneGuard
{
    internal const int BufferMs = 15_000;
    private long lastUse = -BufferMs;

    internal void Record(long now)
    {
        long previous = Volatile.Read(ref lastUse);
        while (now > previous)
        {
            long seen = Interlocked.CompareExchange(ref lastUse, now, previous);
            if (seen == previous) return;
            previous = seen;
        }
    }

    internal string? BlockReason(bool capturing) => BlockReason(capturing, Environment.TickCount64);

    internal string? BlockReason(bool capturing, long now)
    {
        if (capturing)
        {
            Record(now);
            return "A microphone is in use";
        }
        return now - Volatile.Read(ref lastUse) < BufferMs ? "Microphone used in the last 15 seconds" : null;
    }
}
