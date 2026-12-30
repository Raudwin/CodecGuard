namespace CodecGuard.Core;

// Serialized by the UI thread. Only a fresh live event can verify a reconnect.
// One device at a time across the radio, with independent cooldowns by address.
public sealed class RecoveryEngine(Func<ulong, Action> disconnect, Action<ulong, string> report,
    Func<string?>? microphoneBlock = null)
{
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
            if (sample.Codec != preferred) report(id, "Skipped · Another device is recovering");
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
            if (now >= due) { Fail(now, "No fresh codec confirmation"); return; }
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
                Finish(verified ? "Preferred codec verified after reconnect" : "Preferred codec detected · Retry canceled");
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
            report(id, "Recovery paused · In cooldown");
            return;
        }
        if (attempts >= Settings.Attempts) { Fail(now, "Fallback after retry limit"); return; }
        // Skip a fallback seen during a call, even if capture ends during the grace period.
        // WindowsAudio checks again just before the actual disconnect.
        string? reason;
        try { reason = microphoneBlock?.Invoke(); }
        catch (Exception) { reason = "Cannot verify microphone status"; }
        if (reason != null)
        {
            string blocked = "Recovery skipped · " + reason;
            if (Pending) Fail(now, blocked);
            else report(id, blocked);
            return;
        }
        Active = id;
        target = preferred;
        phase = Phase.Waiting;
        due = now.AddSeconds(Settings.GraceSeconds);
        report(id, $"Retry {attempts + 1} of {Settings.Attempts} in {Settings.GraceSeconds} seconds");
    }

    public void Tick(DateTimeOffset now)
    {
        if (Active is not ulong id || now < due) return;
        if (phase == Phase.Verifying) { Fail(now, "No fresh codec confirmation"); return; }
        if (phase == Phase.Disconnected)
        {
            var reconnect = restore!;
            restore = null;
            requested = now;
            phase = Phase.Verifying;
            due = now.AddSeconds(22);
            try { reconnect(); }
            catch (Exception) { Fail(now, "Reconnect failed · Check Windows Bluetooth settings"); return; }
            report(id, "Reconnect requested · Waiting for codec confirmation");
            return;
        }
        if (now - due > TimeSpan.FromSeconds(5)) { Cancel("Retry expired"); return; }
        try { restore = disconnect(id); }
        catch (InvalidOperationException ex) { Fail(now, ex.Message); return; }
        catch (Exception) { Fail(now, "Unable to verify or control Windows audio"); return; }
        requested = now;
        attempts++;
        phase = Phase.Disconnected;
        due = now.AddSeconds(Settings.ReconnectSeconds);
        report(id, $"Attempt {attempts} of {Settings.Attempts} · Reconnecting in {Settings.ReconnectSeconds} seconds");
    }

    public void Offline(ulong address)
    {
        if (Active == address && phase == Phase.Waiting) Cancel("Device went offline");
    }

    public void Cancel(string reason)
    {
        if (!Pending) return;
        // Never abandon a disconnect we initiated, even on exit or cancellation.
        if (restore != null)
        {
            try { restore(); reason += " · Reconnect requested"; }
            catch (Exception) { reason += " · Reconnect failed, check Windows Bluetooth settings"; }
        }
        Finish(reason);
    }

    private void Fail(DateTimeOffset now, string reason)
    {
        cooldown[Active!.Value] = now.AddMinutes(Settings.CooldownMinutes);
        Finish(reason + $" · Paused for {Settings.CooldownMinutes} min");
    }

    private void Finish(string message)
    {
        ulong id = Active!.Value;
        restore = null;
        Active = null;
        attempts = 0;
        phase = Phase.Waiting;
        report(id, message);
    }
}
