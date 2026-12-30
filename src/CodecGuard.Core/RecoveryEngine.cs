namespace CodecGuard.Core;

// Fixed categories let diagnostics describe outcomes without copying messages or exceptions.
public enum RecoveryEvent
{
    Scheduled, Disconnected, ReconnectRequested, Verified, Canceled, Skipped, Cooldown,
    ControlUnavailable, ReconnectFailed, ConfirmationTimeout, RetryLimit, ReconnectRetryScheduled
}

public delegate void RecoveryReporter(ulong id, RecoveryEvent kind, string message, int? error = null);

// Serialized by the UI thread. Only a fresh live event can verify a reconnect.
// One device at a time across the radio, with independent cooldowns by address.
public sealed class RecoveryEngine(Func<ulong, Action> disconnect, RecoveryReporter report,
    Func<string?>? microphoneBlock = null, Func<ulong, bool>? canRepeatReconnect = null)
{
    public RecoveryEngine(Func<ulong, Action> disconnect, Action<ulong, string> report,
        Func<string?>? microphoneBlock = null)
        : this(disconnect, (id, _, text, _) => report(id, text), microphoneBlock) { }

    public RecoveryEngine(Func<ulong, Action> disconnect, Action<ulong, RecoveryEvent, string> report,
        Func<string?>? microphoneBlock = null)
        : this(disconnect, (id, kind, text, _) => report(id, kind, text), microphoneBlock) { }

    private enum Phase { Waiting, Disconnected, ReconnectRetry, Verifying }
    private readonly Dictionary<ulong, DateTimeOffset> cooldown = [];
    private readonly Dictionary<ulong, DateTimeOffset> last = [];
    private const int ConfirmationSeconds = 22;
    private readonly Dictionary<ulong, DateTimeOffset> canceledUntil = [];
    private Phase phase;
    private Action? restore;
    private DateTimeOffset due, requested;
    private Codec target;
    private int attempts;
    private bool retryUsed;

    public event Action<ulong>? Recovered;
    public Preferences Settings { get; private set; } = new();

    public void Configure(Preferences settings)
    {
        if (!settings.Valid || Pending) throw new InvalidOperationException("Cannot change retry settings now.");
        Settings = settings;
    }

    public ulong? Active { get; private set; }
    public bool Pending => Active.HasValue;
    public DateTimeOffset? CooldownUntil(ulong id, DateTimeOffset now) =>
        cooldown.TryGetValue(id, out var end) && end > now ? end : null;

    public void Observe(Negotiation sample, Codec preferred, DateTimeOffset now)
    {
        ulong id = sample.Device;
        if (id is 0 or > 0xFFFFFFFFFFFF || sample.At <= last.GetValueOrDefault(id) ||
            sample.At > now || now - sample.At > TimeSpan.FromSeconds(10)) return;
        last[id] = sample.At;
        if (Active.HasValue && Active != id)
        {
            if (sample.Codec != preferred) report(id, RecoveryEvent.Skipped, "Skipped · Another device is recovering");
            return;
        }
        if (Active.HasValue && target != preferred)
        {
            Cancel("Preference changed", now);
            return;
        }
        if (Pending && phase == Phase.ReconnectRetry)
        {
            // A negotiation after a rejected request means the device already came back.
            // It cannot verify a successful command or authorize another disconnect.
            if (sample.At <= requested) return;
            if (sample.Codec != target) cooldown[id] = now.AddMinutes(Settings.CooldownMinutes);
            Finish(RecoveryEvent.Canceled, "New codec observed · Reconnect retry canceled");
            return;
        }
        if (Pending && phase == Phase.Disconnected && sample.At <= requested) return;
        if (phase == Phase.Verifying && Pending)
        {
            if (sample.At <= requested) return;
            if (now >= due) { Fail(now, RecoveryEvent.ConfirmationTimeout, "No fresh codec confirmation"); return; }
        }
        if (preferred is not (Codec.Aac or Codec.Sbc) || sample.Codec is not (Codec.Aac or Codec.Sbc))
        {
            Cancel("Unknown codec or monitoring only", now);
            return;
        }
        if (sample.Codec == preferred)
        {
            if (Pending)
            {
                bool verified = phase == Phase.Verifying;
                if (phase == Phase.Disconnected) { Cancel("Preferred codec detected", now); return; }
                Finish(verified ? RecoveryEvent.Verified : RecoveryEvent.Canceled,
                    verified ? "Preferred codec verified after reconnect" : "Preferred codec detected · Retry canceled");
                if (verified) Recovered?.Invoke(id);
            }
            return;
        }
        if (Pending && phase != Phase.Verifying) return;
        // A canceled reconnect can still deliver a fallback. Use event time so queued
        // samples cannot restart recovery. An explicit retry has its own confirmation.
        if (!Pending && sample.At < canceledUntil.GetValueOrDefault(id))
        {
            report(id, RecoveryEvent.Skipped, "Retry skipped after cancellation");
            return;
        }
        Schedule(id, preferred, now);
    }

    // An explicit user request can start a cycle even before the first live event.
    // Never replay an old negotiation or treat the button as confirmation.
    public void RequestRetry(ulong id, Codec preferred, DateTimeOffset now)
    {
        if (Pending || id is 0 or > 0xFFFFFFFFFFFF || preferred is not (Codec.Aac or Codec.Sbc)) return;
        Schedule(id, preferred, now);
    }

    private void Schedule(ulong id, Codec preferred, DateTimeOffset now)
    {
        if (CooldownUntil(id, now) != null)
        {
            report(id, RecoveryEvent.Cooldown, "Retry skipped during cooldown");
            return;
        }
        if (attempts >= Settings.Attempts) { Fail(now, RecoveryEvent.RetryLimit, "Fallback after retry limit"); return; }
        // Skip a fallback seen during a call, even if capture ends during the grace period.
        // WindowsAudio checks again just before the actual disconnect.
        if (MicrophoneBlock() is { } reason)
        {
            string blocked = "Recovery skipped · " + reason;
            if (Pending) Fail(now, RecoveryEvent.Skipped, blocked);
            else report(id, RecoveryEvent.Skipped, blocked);
            return;
        }
        Active = id;
        target = preferred;
        phase = Phase.Waiting;
        due = now.AddSeconds(Settings.GraceSeconds);
        report(id, RecoveryEvent.Scheduled, $"Retry {attempts + 1} of {Settings.Attempts} in {Settings.GraceSeconds} seconds");
    }

    private string? MicrophoneBlock()
    {
        try { return microphoneBlock?.Invoke(); }
        catch (Exception) { return "Cannot verify microphone status"; }
    }

    private bool MayRepeat(ulong id)
    {
        try { return (canRepeatReconnect?.Invoke(id) ?? true) && MicrophoneBlock() == null; }
        catch (Exception) { return false; }
    }

    private static bool Retryable(Exception error) =>
        error is (IOException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception) &&
        error is not System.ComponentModel.Win32Exception { NativeErrorCode: 5 or 50 or 87 } &&
        (uint)error.HResult is not (0x80070005 or 0x80070057 or 0x80004001 or 0x80004002 or 0x80070032);

    private void Reconnect(ulong id, DateTimeOffset now)
    {
        bool repeating = phase == Phase.ReconnectRetry;
        if (repeating)
        {
            if (now - due > TimeSpan.FromSeconds(5) || !MayRepeat(id))
            {
                Fail(now, RecoveryEvent.ReconnectFailed, "Reconnect retry blocked · Check Bluetooth settings");
                return;
            }
            attempts++;
        }

        // Reuse only the reconnect action captured for this exact endpoint. A second
        // request consumes an attempt, but never calls disconnect or resolves a new target.
        requested = now;
        try { restore!(); }
        catch (Exception ex)
        {
            if (!retryUsed && attempts < Settings.Attempts && Retryable(ex))
            {
                retryUsed = true;
                phase = Phase.ReconnectRetry;
                due = now.AddSeconds(Settings.ReconnectSeconds);
                report(id, RecoveryEvent.ReconnectRetryScheduled,
                    $"Reconnect failed · Retrying connection in {Settings.ReconnectSeconds} s", ex.HResult);
            }
            else Fail(now, RecoveryEvent.ReconnectFailed, "Reconnect failed · Check Bluetooth settings", ex.HResult);
            return;
        }
        restore = null;
        phase = Phase.Verifying;
        due = now.AddSeconds(ConfirmationSeconds);
        report(id, RecoveryEvent.ReconnectRequested, "Reconnect requested · Waiting for codec confirmation");
    }

    public void Tick(DateTimeOffset now)
    {
        if (Active is not ulong id || now < due) return;
        if (phase == Phase.Verifying) { Fail(now, RecoveryEvent.ConfirmationTimeout, "No fresh codec confirmation"); return; }
        if (phase is Phase.Disconnected or Phase.ReconnectRetry) { Reconnect(id, now); return; }
        if (now - due > TimeSpan.FromSeconds(5)) { Cancel("Retry expired"); return; }
        try { restore = disconnect(id); }
        catch (InvalidOperationException ex) { Fail(now, RecoveryEvent.ControlUnavailable, ex.Message); return; }
        catch (Exception ex)
        {
            Fail(now, RecoveryEvent.ControlUnavailable, "Unable to verify or control Windows audio", ex.HResult);
            return;
        }
        requested = now;
        attempts++;
        phase = Phase.Disconnected;
        due = now.AddSeconds(Settings.ReconnectSeconds);
        report(id, RecoveryEvent.Disconnected, $"Attempt {attempts} of {Settings.Attempts} · Reconnecting in {Settings.ReconnectSeconds} seconds");
    }

    public void Offline(ulong address)
    {
        if (Active == address && phase == Phase.Waiting) Cancel("Device went offline");
    }

    public void Cancel(string reason, DateTimeOffset? now = null)
    {
        if (!Pending) return;
        if (phase == Phase.ReconnectRetry)
        {
            // The first restoration was already attempted. Respect cancellation of the second.
            Fail(now ?? DateTimeOffset.Now, RecoveryEvent.ReconnectFailed,
                reason + " · Reconnect failed, check Bluetooth settings");
            return;
        }
        // Never abandon a disconnect we initiated, even on exit or cancellation.
        if (restore != null)
        {
            try
            {
                restore();
                canceledUntil[Active!.Value] = (now ?? DateTimeOffset.Now).AddSeconds(ConfirmationSeconds);
                reason += " · Reconnect requested";
            }
            catch (Exception ex)
            {
                Fail(now ?? DateTimeOffset.Now, RecoveryEvent.ReconnectFailed,
                    reason + " · Reconnect failed, check Bluetooth settings", ex.HResult);
                return;
            }
        }
        else if (phase == Phase.Verifying)
        {
            canceledUntil[Active!.Value] = due;
        }
        Finish(RecoveryEvent.Canceled, reason);
    }

    private void Fail(DateTimeOffset now, RecoveryEvent outcome, string reason, int? error = null)
    {
        cooldown[Active!.Value] = now.AddMinutes(Settings.CooldownMinutes);
        Finish(outcome, reason, error);
    }

    private void Finish(RecoveryEvent outcome, string message, int? error = null)
    {
        ulong id = Active!.Value;
        restore = null;
        Active = null;
        attempts = 0;
        retryUsed = false;
        phase = Phase.Waiting;
        report(id, outcome, message, error);
    }
}
