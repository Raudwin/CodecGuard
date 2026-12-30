using CodecGuard.Core;

namespace CodecGuard.Tray;

internal sealed class DeviceMenu : ToolStripMenuItem
{
    private readonly RecoveryPolicy policy = new();
    private readonly ToolStripItem verdict;
    private readonly ToolStripItem details;
    private readonly ProfileStore? store;
    private readonly ToolStripMenuItem automatic = new("Automatic recovery");
    // Links in-memory timeline entries without retaining an address or a UI object.
    internal object TimelineKey { get; } = new();
    public ulong Address { get; }
    public bool RecoveryEnabled => automatic.Checked;
    internal bool NeedsRetry => RecoveryEnabled && Connected == true &&
        Preferred is Codec.Aac or Codec.Sbc && Latest?.Codec != Preferred;
    internal string RetryLabel => $"Reconnect for {Preferred.ToString().ToUpperInvariant()}";
    internal string? ConnectionWarning { get; private set; }

    internal void Report(string message, RecoveryEvent? kind = null)
    {
        if (kind == RecoveryEvent.Disconnected) ClearSession();
        if (kind == RecoveryEvent.ReconnectFailed)
            ConnectionWarning = "Windows couldn’t reconnect.";
        else if (kind == RecoveryEvent.ConfirmationTimeout)
            ConnectionWarning = "Codec unconfirmed. Check playback.";
        else if (kind is RecoveryEvent.Scheduled or RecoveryEvent.Verified)
            ConnectionWarning = null;
        verdict.Text = message;
    }
    private string label;
    private bool? connected;
    private Negotiation? latest;
    private Negotiation? pending;
    public string DeviceName => label;
    public bool? Connected => connected;
    public Negotiation? Latest => latest;
    public Codec Preferred => policy.Preferred;
    public string Verdict => verdict.Text ?? "";
    internal Func<bool>? ConfirmRecovery;
    public event Action? PreferenceChanged;
    public event Action<Negotiation>? Observed;

    public void SetPreviewSettings(Preferences settings) => policy.Settings = settings;

    public void Choose(Codec codec)
    {
        foreach (var choice in DropDownItems.OfType<ToolStripMenuItem>())
            if (choice.Tag is Codec value && value == codec && choice.Enabled)
                choice.PerformClick();
    }

    public bool Discovered => connected.HasValue;

    public DeviceMenu(string label, ulong address = 0, ProfileStore? profiles = null)
    {
        this.label = label;
        Address = address;
        store = profiles;
        verdict = DropDownItems.Add("Waiting for data");
        verdict.Enabled = false;
        details = DropDownItems.Add("No negotiation observed");
        details.Enabled = false;
        DropDownItems.Add(new ToolStripSeparator());
        policy.SetPreference(profiles?.Get(address) ?? Codec.Unknown);
        foreach (var mode in Enum.GetValues<Codec>())
        {
            string name = mode == Codec.Unknown ? "Monitor only" : $"Prefer {mode.ToString().ToUpperInvariant()}";
            var choice = new ToolStripMenuItem(name)
            {
                Checked = mode == policy.Preferred,
                Tag = mode,
                Enabled = profiles?.CanSave ?? true
            };
            choice.Click += (_, _) =>
            {
                if (mode == policy.Preferred) return;
                try { profiles?.Save(address, mode); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    MessageBox.Show("The previous preference was kept.\n" + ex.Message,
                        "Could not save preference", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                policy.SetPreference(mode);
                automatic.Checked = false;
                automatic.Enabled = mode != Codec.Unknown && store is { CanSave: true };
                foreach (var option in DropDownItems.OfType<ToolStripMenuItem>())
                    if (option.Tag is Codec value) option.Checked = value == mode;
                verdict.Text = "Waiting for next negotiation";
                PreferenceChanged?.Invoke();
            };
            DropDownItems.Add(choice);
        }
        automatic.Checked = store?.RecoveryEnabled(address) == true;
        automatic.Enabled = Preferred != Codec.Unknown && store is { CanSave: true };
        automatic.Click += (_, _) => ToggleRecovery();
        if (store != null) DropDownItems.Add(automatic);
        Render();
    }

    public void ToggleRecovery()
    {
        if (!automatic.Enabled || store == null) return;
        var target = Preferred;
        if (!RecoveryEnabled && (ConfirmRecovery?.Invoke() != true || IsDisposed ||
            Preferred != target || RecoveryEnabled)) return;
        try { store.Save(Address, Preferred, !RecoveryEnabled); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Could not save recovery setting", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        automatic.Checked = !automatic.Checked;
        verdict.Text = latest?.Codec == Preferred ? "Preferred codec observed" : "Waiting for next negotiation";
        PreferenceChanged?.Invoke();
    }

    public void UpdateDevice(string name, bool online)
    {
        label = name;
        if (!online && connected != false) ClearSession();
        if (online && connected == false && ConnectionWarning != null)
        {
            ConnectionWarning = null;
            verdict.Text = "Waiting for next negotiation";
        }
        connected = online;
        // A negotiation can arrive just before the Windows connected notification.
        if (online && pending is { } sample)
        {
            pending = null;
            if (DateTimeOffset.Now - sample.At < TimeSpan.FromSeconds(10)) Record(sample);
        }
        Render();
    }

    public void ClearSession()
    {
        latest = pending = null;
        policy.SetPreference(policy.Preferred);
        verdict.Text = ConnectionWarning ?? "Waiting for next negotiation";
        Render();
    }

    private void Render()
    {
        string state = connected switch { true => " · Connected", false => " · Offline", _ => "" };
        string codec = latest is { } n ? $" · {n.Codec.ToString().ToUpperInvariant()}" : "";
        Text = label.Replace("&", "&&") + state + codec;
        details.Text = latest is { } sample ? $"Last observed at {sample.At:HH:mm:ss} · {sample.SampleRate} Hz"
            : connected == false ? "Disconnected" : "No negotiation observed";
    }

    public void Record(Negotiation sample)
    {
        if (sample.At <= latest?.At || sample.At <= pending?.At) return;
        if (connected == false) { pending = sample; return; }
        latest = sample;
        ConnectionWarning = null;
        Render();
        verdict.Text = RecoveryEnabled ? "Observed" : policy.Observe(sample, DateTimeOffset.Now) switch
        {
            Decision.Preferred => "Preferred codec observed",
            Decision.WouldRetry => "Would retry · Preview only",
            Decision.LimitReached => "Retry limit reached · Preview only",
            Decision.Cooldown => "Cooldown · Preview only",
            _ => "Observed only"
        };
        Observed?.Invoke(sample);
    }
}
