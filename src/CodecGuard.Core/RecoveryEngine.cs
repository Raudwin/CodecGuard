namespace CodecGuard.Core;

// Fixed categories let diagnostics describe outcomes without copying messages or exceptions.
public enum RecoveryEvent
{
    Scheduled, Disconnected, ReconnectRequested, Verified, Canceled, Skipped, Cooldown,
    ControlUnavailable, ReconnectFailed, ConfirmationTimeout, RetryLimit
}

public delegate void RecoveryReporter(ulong id, RecoveryEvent kind, string message, int? error = null);

// Serialized by the UI thread. Only a fresh live event can verify a reconnect.
// One device at a time across the radio, with independent cooldowns by address.
public sealed class RecoveryEngine(Func<ulong, Action> disconnect, RecoveryReporter report,
    Func<string?>? microphoneBlock = null)
{
    public RecoveryEngine(Func<ulong, Action> disconnect, Action<ulong, string> report,
        Func<string?>? microphoneBlock = null)
        : this(disconnect, (id, _, text, _) => report(id, text), microphoneBlock) { }

    public RecoveryEngine(Func<ulong, Action> disconnect, Action<ulong, RecoveryEvent, string> report,
        Func<string?>? microphoneBlock = null)
        : this(disconnect, (id, kind, text, _) => report(id, kind, text), microphoneBlock) { }

    private enum Phase { Waiting, Disconnected, Verifying }
    private readonly Dictionary<ulong, DateTimeOffset> cooldown = [];
    private readonly Dictionary<ulong, DateTimeOffset> last = [];
    private Phase phase;
    private Action? restore;
    private DateTimeOffset due, requested;
    private Codec target;
    private int attempts;

    public event Action<ulong>? Recovered;
    public Preferences Settings { get; private set; } = new();

    public void Configure(Preferences settings)
    {
        if (!settings.Valid || Pending) throw new InvalidOperationException("Cannot change retry settings now.");
        Settings = settings;
    }

    public ulong? Active { get; private set; }
    public bool Pending => Active.HasValue;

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
            Cancel("Preference changed");
            return;
        }
        if (phase == Phase.Disconnected && sample.At <= requested) return;
        if (phase == Phase.Verifying && Pending)
        {
            if (sample.At <= requested) return;
            if (now >= due) { Fail(now, RecoveryEvent.ConfirmationTimeout, "No fresh codec confirmation"); return; }
        }
        if (preferred is not (Codec.Aac or Codec.Sbc) || sample.Codec is not (Codec.Aac or Codec.Sbc))
        {
            Cancel("Unknown codec or monitoring only");
            return;
        }
        if (sample.Codec == preferred)
        {
            if (Pending)
            {
                bool verified = phase == Phase.Verifying;
                if (phase == Phase.Disconnected) { Cancel("Preferred codec detected"); return; }
                Finish(verified ? RecoveryEvent.Verified : RecoveryEvent.Canceled,
                    verified ? "Preferred codec verified after reconnect" : "Preferred codec detected · Retry canceled");
                if (verified) Recovered?.Invoke(id);
            }
            return;
        }
        if (Pending && phase != Phase.Verifying) return;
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
        if (now < cooldown.GetValueOrDefault(id))
        {
            report(id, RecoveryEvent.Cooldown, "Recovery paused · In cooldown");
            return;
        }
        if (attempts >= Settings.Attempts) { Fail(now, RecoveryEvent.RetryLimit, "Fallback after retry limit"); return; }
        // Skip a fallback seen during a call, even if capture ends during the grace period.
        // WindowsAudio checks again just before the actual disconnect.
        string? reason;
        try { reason = microphoneBlock?.Invoke(); }
        catch (Exception) { reason = "Cannot verify microphone status"; }
        if (reason != null)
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

    public void Tick(DateTimeOffset now)
    {
        if (Active is not ulong id || now < due) return;
        if (phase == Phase.Verifying) { Fail(now, RecoveryEvent.ConfirmationTimeout, "No fresh codec confirmation"); return; }
        if (phase == Phase.Disconnected)
        {
            var reconnect = restore!;
            restore = null;
            requested = now;
            phase = Phase.Verifying;
            due = now.AddSeconds(22);
            try { reconnect(); }
            catch (Exception ex)
            {
                Fail(now, RecoveryEvent.ReconnectFailed, "Reconnect failed · Check Windows Bluetooth settings", ex.HResult);
                return;
            }
            report(id, RecoveryEvent.ReconnectRequested, "Reconnect requested · Waiting for codec confirmation");
            return;
        }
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

    public void Cancel(string reason)
    {
        if (!Pending) return;
        var outcome = RecoveryEvent.Canceled;
        int? error = null;
        // Never abandon a disconnect we initiated, even on exit or cancellation.
        if (restore != null)
        {
            try { restore(); reason += " · Reconnect requested"; }
            catch (Exception ex)
            {
                error = ex.HResult;
                outcome = RecoveryEvent.ReconnectFailed;
                reason += " · Reconnect failed, check Windows Bluetooth settings";
            }
        }
        Finish(outcome, reason, error);
    }

    private void Fail(DateTimeOffset now, RecoveryEvent outcome, string reason, int? error = null)
    {
        cooldown[Active!.Value] = now.AddMinutes(Settings.CooldownMinutes);
        Finish(outcome, reason + $" · Paused for {Settings.CooldownMinutes} min", error);
    }

    private void Finish(RecoveryEvent outcome, string message, int? error = null)
    {
        ulong id = Active!.Value;
        restore = null;
        Active = null;
        attempts = 0;
        phase = Phase.Waiting;
        report(id, outcome, message, error);
    }
}
