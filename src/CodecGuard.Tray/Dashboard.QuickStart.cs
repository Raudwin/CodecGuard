using CodecGuard.Core;

namespace CodecGuard.Tray;

internal sealed partial class Dashboard
{
    private readonly QuickStart guide;

    private void GuideGo(GuideStep step, DeviceMenu? device = null)
    {
        if (device?.IsDisposed == true) return;
        guide.Go(step, device);
        Navigate(guide.Pending ? Page.QuickStart : Page.Dashboard);
    }

    private void GuidePage()
    {
        if (width > 740)
        {
            x += (width - 740) / 2;
            width = 740;
        }
        Header("Quick start", "Skip", () => GuideGo(GuideStep.Done));
        var device = guide.Resolve(app.Devices.Values);
        // Never transfer a choice to another headset when discovery refreshes.
        var step = device == null ? GuideStep.Find : guide.Step;
        string[] labels = ["Device", "Codec", "Preferences", "Tray"];
        int index = (int)step - 1;
        Row($"Step {index + 1} of 4, {labels[index]}", 39, c =>
        {
            int segment = (c.W + 8) / 4;
            for (int i = 0; i < labels.Length; i++)
            {
                int left = segment * i;
                var color = i <= index ? c.P.Accent : c.P.Muted;
                c.Box(left, 1, segment - 8, 4, 3, i <= index ? c.P.Accent : c.P.Border);
                c.Text($"{i + 1}   {labels[i]}", left, 8, segment - 8, 28, 13, color, i == index);
            }
        });
        if (guide.SaveFailed) Note("Progress is only available for this session.", true);
        if (device == null)
        {
            FindHeadphones();
            return;
        }

        switch (step)
        {
            case GuideStep.Codec:
                Section("See what Windows selected");
                Hero(device);
                if (!app.Demo && !app.TraceAvailable)
                {
                    Note(app.TraceStatus, true);
                    Command("Retry monitoring", app.RefreshDevices);
                }
                else if (device.Connected != true)
                    GuideText("This device is offline. Connect it to see the codec, or continue to set a preference for later.");
                else if (device.Latest == null)
                    GuideText("If your headphones were already connected, CodecGuard may have missed the codec choice. The reading updates on the next Bluetooth audio connection. You can continue now.");
                else if (device.Latest.Value.Codec == Codec.Unknown)
                    GuideText("Windows reported a codec that CodecGuard doesn’t recognize. Only SBC and AAC can trigger automatic recovery.");
                else
                    GuideText("A codec is how Windows encodes Bluetooth audio. The dashboard shows the last codec Windows selected, its sample rate and the time it was observed.");
                GuideButtons(GuideStep.Find, GuideStep.Preference, device);
                break;
            case GuideStep.Preference:
                Section("Choose how to monitor");
                GuideDevice(device);
                GuideText("Monitor only leaves your connection alone. Choose a codec your headphones support to preview retries. Windows decides the final codec.");
                CodecOptions(device);
                if (app.Demo) Note("Simulation only. Your real devices and settings stay unchanged.");
                else if (app.CanSave)
                {
                    Switch("Automatic recovery", device.RecoveryEnabled, device.ToggleRecovery, device.Preferred != Codec.Unknown);
                    if (device.Preferred == Codec.Unknown) GuideText("Choose a codec above to make automatic recovery available.");
                    else GuideText("Automatic recovery can reconnect your headphones when Windows chooses another codec. Audio may switch to speakers. Microphone checks can miss calls.", true);
                }
                GuideButtons(GuideStep.Codec, GuideStep.Finish, device);
                break;
            case GuideStep.Finish:
                Section("Your connection");
                GuideDevice(device);
                GuideConnection(device);
                Section("Find CodecGuard in the tray");
                GuideText("Closing the window keeps monitoring active. Click the shield by the clock to reopen CodecGuard. Right-click it and choose Exit to quit.");
                if (Login.Installed && !app.Demo)
                    Switch("Start silently at sign-in", app.StartupEnabled, app.ToggleStartup);
                GuideButtons(GuideStep.Preference, GuideStep.Done, device);
                break;
        }
    }

    private void FindHeadphones()
    {
        Section("Choose your headphones");
        var paired = Ordered.Where(d => d.Discovered).ToArray();
        if (guide.Step != GuideStep.Find)
            Note("Looking for your previous device. You can choose another one.");
        if (paired.Length == 0)
        {
            GuideText("Pair your headphones in Windows Bluetooth settings, then return here. You can also skip this guide and reopen it in Settings.");
            Note(app.InventoryStatus);
        }
        else
        {
            GuideText(paired.Any(d => d.Connected == true)
                ? "Pick a device to see which codec Windows uses. You can set a different preference for each pair."
                : "Connect your headphones to see the codec, or choose an offline device to set a preference for later.");
            foreach (var item in paired)
                DeviceRow(item, () => GuideGo(GuideStep.Codec, item));
        }
        if (!app.Demo)
        {
            y += 6;
            Columns(() => Command("Refresh", app.RefreshDevices),
                () => Command("Open Bluetooth settings", () => OpenLink("ms-settings:bluetooth")), 0, 10);
        }
    }

    private void GuideDevice(DeviceMenu device)
    {
        string status = device.Connected != true ? "Offline" :
            device.Latest is { Codec: Codec.Aac or Codec.Sbc } sample
                ? $"Connected  ·  {sample.Codec.ToString().ToUpperInvariant()}" : "Connected  ·  Codec unknown";
        Row($"{device.DeviceName}, {status}", 56, c =>
        {
            c.Card();
            c.Symbol("\uE7F6", 12, 10, 36, 20, c.P.Accent);
            c.Text(device.DeviceName, 55, 0, c.W - 275, c.H, 15, c.P.Ink, true);
            c.Text(status, c.W - 220, 0, 215, c.H, 13, c.P.Muted, center: true);
        }, tip: device.DeviceName);
    }

    private void GuideConnection(DeviceMenu device)
    {
        if (!app.Demo && !app.TraceAvailable)
        {
            Note(app.TraceStatus, true);
            Command("Retry monitoring", app.RefreshDevices);
        }
        else if (app.Recovering)
        {
            Note(device.Verdict);
            Command("Cancel current recovery", () => app.StopRecovery("Recovery canceled"));
        }
        else if (app.Demo)
            GuideText("This preview uses sample devices. Your choices last until you exit the simulation. Check Activity for simulated codec changes.");
        else if (!device.RecoveryEnabled)
            GuideText(device.Preferred == Codec.Unknown
                ? "Monitor only is on. Check Activity for codec changes. You can enable retries later in Devices."
                : $"You chose {device.Preferred.ToString().ToUpperInvariant()}. Activity will show a retry preview without interrupting playback.");
        else if (device.Connected != true)
            GuideText("Your preference will apply when this device reconnects.");
        else if (device.Latest?.Codec == device.Preferred)
            GuideText("Windows selected your preferred codec. You’re ready to go.");
        else if (app.LegacyActive)
            Note("Recovery is paused while AAC Guard is running.", true);
        else if (app.CanRetry(device))
        {
            GuideText("You can retry now or wait for the next connection. A retry interrupts audio. Choose Cancel during the delay to stop it. Check Activity for the result.");
            Command(device.RetryLabel, () => app.RequestRetry(device));
            if (device.Verdict is not ("Waiting for next negotiation" or "Observed"))
                Note(device.Verdict);
        }
        else Note("Waiting for device discovery.");
    }

    private void GuideButtons(GuideStep back, GuideStep next, DeviceMenu device)
    {
        y += 12;
        Columns(() => Command("Back", () => GuideGo(back, device)),
            () => Command(next == GuideStep.Done ? "Finish" : "Continue",
                () => GuideGo(next, device), primary: true), 0, 10);
    }

    private void GuideText(string text, bool caution = false)
    {
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var font = Fonts.At("Segoe UI", Px(14));
        int height = TextRenderer.MeasureText(text, font, new Size(Px(width), 0), flags).Height;
        Row(text, (int)Math.Ceiling(height * 96d / DeviceDpi) + 10, c =>
            TextRenderer.DrawText(c.G, text, font, c.Rect(0, 3, c.W, c.H - 3),
                caution ? c.P.Warning : c.P.Muted, flags));
    }
}
