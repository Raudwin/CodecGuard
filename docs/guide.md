# Using CodecGuard

[Install the beta](../README.md#install) · [Quick start](onboarding.md) · [Automatic recovery](#automatic-recovery) · [Diagnostics](#export-diagnostics)

## Dashboard

![CodecGuard dashboard in simulation mode](dashboard-dark.png)

[Light theme preview](dashboard-light.png)

- **Dashboard** shows a connected device, its last observed codec and recent events. The waveform is decorative. CodecGuard does not read audio samples.
- **Devices** lists paired headphones. Select one to change preferences. The tray and dashboard share the same selection.
- **Activity** keeps the last 100 connection, negotiation and preference events in memory. Clear them at any time or exit to discard them.
- **Settings** controls automatic exit, sign-in startup, optional notifications, retry timing and appearance. Hover over a control for help. Select a preset or choose **Custom** to type a whole number. Press Enter or click the checkmark to save. Press Escape to cancel. The default theme follows Windows. CodecGuard uses ClearType for the dashboard, recovery dialog and tooltips. The theme is stored in %LOCALAPPDATA%\CodecGuard\appearance.txt. Windows still draws native controls and the tray menu.
- **About** shows the running version, revision, architecture, monitoring status and recovery mode. It links to the CodecGuard repository, MIT license and an optional Ko-fi page. **Credits** links to Bluetooth Audio Switch and its original license.

Close the window to release the dashboard and continue monitoring. Left-click the shield in the notification area or launch CodecGuard again to reopen it. Right-click for quick actions or **Exit**. Pass **--tray** for a silent launch, including when CodecGuard is already running. The dashboard shares the tray process and uses no animation or polling timers.

### Exit after successful recovery

This option is **off by default**. With it enabled, a fresh preferred codec event from the same headset after a CodecGuard reconnect closes both processes. This stops monitoring for every headset until CodecGuard starts again. A connection that already used the preferred codec, a spontaneous switch before the retry, a timeout or a failed retry leaves monitoring active. With multiple paired devices, the first verified recovery can end the session.

**Start silently at sign-in** controls the installed tray's per-user Windows Run entry. Turning off sign-in startup does not stop the current session. Notifications are optional and off by default. With automatic exit enabled, the application exits after verification without waiting for a success notification.

## Export diagnostics

Open **About → Diagnostics** or **Settings → Diagnostics**. Review the report and choose **Save as text…** to save a UTF-8 `.txt` file. The preview stays fixed while monitoring continues. **Refresh preview** takes a new snapshot. Leaving the page discards the preview. CodecGuard never uploads the file.

The report includes the app and .NET versions, Windows build, process architecture, monitoring status, recovery settings, and each numbered device’s connection, last observed codec, standard sample rate and preference. Device numbers are local to the preview and may change after a refresh.

- **Bluetooth hardware and drivers** lists recognized adapter vendors, shared USB or PCI model codes, adapter driver versions and the installed Windows A2DP driver file version. Windows is queried only when opening or refreshing diagnostics. Missing properties and timeouts leave the rest of the report available. Simulation skips hardware lookup.
- **Event timeline** shows the last 30 eligible events from Activity, oldest first. Elapsed seconds start at the first event shown and reflect when CodecGuard processed each event. Look for connections, codec negotiations, preference changes, recovery steps, discovery failures, trace interruptions and suspend/resume. Recovery duration appears when both the start and end are visible. Only selected Windows error codes are included. The restoration count covers trace connections restored in the retained Activity history.
- **Clear history** in Activity removes the events from future reports. An exported file stays on disk until you delete it.

CodecGuard excludes personal and headphone names, Bluetooth addresses, device instance paths, serial numbers, profile hashes, wall-clock times, microphone activity, raw logs and exception text. Review the preview before sharing. The combination of hardware model, software versions, settings and event intervals may still be distinctive.

## Choose a preference

Open **Devices** in the dashboard or right-click the tray icon. CodecGuard lists paired Bluetooth Classic audio sinks by their Windows names, even when offline. Windows supplies connection and name updates. Use **Refresh devices** to restart discovery if needed. The connection label describes the Bluetooth link. It does not indicate which device is playing audio.

Open a device and choose **AAC** or **SBC**. Choosing a preference leaves the current connection alone. Choose **Monitor only** to clear that device's preference. This is the default for new devices. Duplicate names get a short address suffix.

- **Discovery** works independently of codec tracing. A headset already connected at startup appears immediately after enumeration. Until the app observes a negotiation, its codec is unknown.
- **Codec monitoring** uses Windows event tracing (ETW). Run the dashboard as a normal user. Only the on-demand helper runs elevated. If the helper is unavailable, discovery and preferences remain available and recovery pauses.
- **Status** shows the last observed codec and the submenu gives the time and sample rate. Disconnecting or resuming from sleep clears the observation. The regular beta recognizes SBC and AAC. Hands-free calls and LE Audio are outside this preview.
- **Preview** shows what a retry would do. Choosing a preference alone never enables automatic recovery.

### Automatic recovery

1. Start the regular app with live codec monitoring available. Check **Settings** for tracing status. If the older Q20iGuard process is running, CodecGuard pauses recovery to avoid competing reconnects.
2. Open **Devices**, choose the headphones and select **AAC** or **SBC**. Only select a target supported by both devices.
3. Select **Automatic recovery** and confirm the warning. The tray offers the same option. Changing the preferred codec or choosing **Monitor only** clears consent. You can turn recovery off without losing the preference.
4. For an already-connected headset, choose **Reconnect for AAC** or **Reconnect for SBC** in device preferences or the tray menu. This optional action appears when monitoring is ready and the preferred codec has not been observed on the current connection. It can interrupt playback even when the current codec is unknown. The same microphone, endpoint, delay and cooldown checks apply. Windows still decides the codec.
5. Check **Activity** for progress. Use **Cancel retry** on the dashboard or **Cancel current recovery** in the tray. Closing the dashboard keeps monitoring active.

By default, a fresh, successful live SBC or AAC negotiation starts a four-second grace period if the codec differs from your preference. Before disconnecting, CodecGuard checks that the device is still paired and connected and that exactly one active A2DP endpoint matches the address and Windows device container. Other drivers or topology formats may be unsupported. Ambiguity, a failed lookup, or an active microphone session blocks the attempt. CodecGuard checks [active capture sessions](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessionmanager2-getsessionenumerator) when scheduling a retry and again just before disconnecting. It also blocks retries for **15 seconds after the last observed microphone use**. This covers brief capture gaps during Bluetooth changes. See [microphone protection](tracing.md#microphone-protection) for limitations. A call without microphone activity can still be missed. Leave recovery disabled if uninterrupted playback matters.

By default, CodecGuard waits five seconds before requesting a [Windows reconnect](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/ksproperty-oneshot-reconnect) on the same filter. Only one recovery runs at a time. Unknown codecs do not trigger automatic recovery.

### If recovery fails

- **Windows rejects a request.** For a potentially temporary driver or I/O error, CodecGuard waits the configured reconnect delay and retries the same connection once without another disconnect. This uses one remaining attempt. Setting **Maximum attempts** to 1 disables this extra request. Access denied and unsupported requests stop immediately.
- **Windows accepts a request.** CodecGuard waits up to 22 seconds for a fresh codec event from the same device. A confirmed fallback may start another disconnect if attempts remain. A timeout ends the cycle because playback may already be working.
- **The headphones are still offline.** Open **Bluetooth settings** from the warning on the dashboard or device page and reconnect manually. Recovery notifications also cover failed reconnects and timeouts when enabled.
- **Retries are paused.** The device page shows when the cooldown ends (three minutes by default). Other devices remain eligible. The end of a cooldown never triggers a disconnect on its own.

If you cancel or exit after the disconnect and before the first reconnect request, CodecGuard immediately attempts to restore audio. If you cancel after the disconnect, a fallback event from that headset during the reconnect request's 22-second confirmation window cannot start another automatic retry. You can still retry manually. Canceling during the delay after a rejected request stops the extra request. A fresh negotiation during that delay also cancels it. Only a fresh preferred codec event after an accepted request can trigger automatic exit.

Demo, benchmarks and recording replay cannot issue Bluetooth control commands. In a live test with the separate trace helper, a soundcore Q20i negotiated SBC at 44.1 kHz and recovered to AAC at 48 kHz on the first retry. See [monitoring reliability](tracing.md#monitoring-reliability) for the separate helper restart test.

### Local settings

Global options are stored in %LOCALAPPDATA%\CodecGuard\settings.json. Recovery timing is shared across devices. A retry already in progress locks these settings until the attempt completes or is canceled.

| Setting | Default | Presets | Custom range |
|---|---|---|---|
| Maximum attempts | 2 | 1, 2 | 1–5 |
| Delay before disconnecting | 4 seconds | 2, 4, 8 | 2–15 seconds |
| Reconnect delay | 5 seconds | 3, 5, 8 | 3–15 seconds |
| Cooldown after failure | 3 minutes | 1, 3, 5, 10 | 1–30 minutes |

The app saves explicit choices under %LOCALAPPDATA%\CodecGuard\profiles.json using a hash of the Bluetooth address. A rename keeps the preference. A new Bluetooth address gets a separate profile. Unpairing removes the tray entry but retains the preference for future pairing. CodecGuard keeps Activity in memory. An explicit diagnostics export saves only the fields described above. Demo mode never reads or writes real profiles.

If profiles.json cannot be read, the tray starts in monitor-only mode with profile editing disabled. Invalid global options use safe defaults. Exit, back up the file and move it aside to start fresh. The app sends no telemetry.
