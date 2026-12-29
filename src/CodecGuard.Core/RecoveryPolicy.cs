namespace CodecGuard.Core;

public enum Codec { Unknown, Sbc, Aac }
public enum Decision { Observe, Preferred, WouldRetry, Cooldown, LimitReached }

public readonly record struct Negotiation(
    ulong Device, Codec Codec, int SampleRate, DateTimeOffset At)
{
    public static Negotiation? FromEvent(ulong address, ulong result, ulong codecId,
        ulong sampleRate, DateTimeOffset at)
    {
        if (result != 0 || address is 0 or > 0xFFFFFFFFFFFF || sampleRate is 0 or > int.MaxValue)
            return null;

        Codec codec = codecId switch { 0 => Codec.Sbc, 2 => Codec.Aac, _ => Codec.Unknown };
        return new(address, codec, (int)sampleRate, at);
    }
}

// The passive preview never controls hardware. Live recovery uses RecoveryEngine.
public sealed class RecoveryPolicy
{
    public Preferences Settings { get; set; } = new();
    private static readonly TimeSpan RetryWindow = TimeSpan.FromSeconds(35);
    private DateTimeOffset? previous;
    private DateTimeOffset? blockedUntil;
    private int retries;

    public Codec Preferred { get; private set; }

    public void SetPreference(Codec codec)
    {
        Preferred = codec;
        retries = 0;
        blockedUntil = null;
    }

    public Decision Observe(Negotiation sample, DateTimeOffset now)
    {
        if (sample.At <= previous || sample.At > now || now - sample.At > TimeSpan.FromSeconds(30))
            return Decision.Observe;

        if (previous is null || sample.At - previous > RetryWindow)
            retries = 0;
        previous = sample.At;
        if (Preferred == Codec.Unknown || sample.Codec == Codec.Unknown)
            return Decision.Observe;
        if (sample.Codec == Preferred)
        {
            retries = 0;
            blockedUntil = null;
            return Decision.Preferred;
        }

        if (now < blockedUntil)
            return Decision.Cooldown;
        if (retries >= Settings.Attempts)
        {
            blockedUntil = now.AddMinutes(Settings.CooldownMinutes);
            retries = 0;
            return Decision.LimitReached;
        }

        retries++;
        return Decision.WouldRetry;
    }
}
