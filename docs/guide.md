# Using CodecGuard

[Quick start](onboarding.md) · [Automatic recovery](#automatic-recovery) · [Troubleshooting](#if-recovery-fails) · [Diagnostics](#export-diagnostics)

## Dashboard

The dashboard shows which codec Windows last selected for your headphones, the sample rate and when Windows made that choice.

**Connected** means the Bluetooth link is active. Windows might still be playing sound through another device.

**Codec unknown** can appear if your headphones connected before CodecGuard started or your PC just woke up. CodecGuard can identify the codec only when Windows reports its choice.

Pause playback and reconnect your headphones for a fresh reading. If the codec is still unknown, check **About → Monitoring**. Your driver may not report the codec, or CodecGuard may not recognize it.

Open **Activity** to see what happened. It keeps the last 100 events until you clear the history or exit CodecGuard.

## Choose a preference

Open **Devices** and select your headphones. Each pair has its own setting.

- **Monitor only** leaves the connection alone and clears any saved target.
- **AAC** or **SBC** lets you see when CodecGuard would retry. Choosing a codec does not start a retry.

Changing the target turns off automatic recovery for that headset. CodecGuard remembers your choices even if you rename the headphones.

## Automatic recovery

**A reconnect can interrupt playback or send sound to speakers.** CodecGuard pauses retries during detected microphone use and for 15 seconds afterward, but it can miss calls. Leave recovery off when you need uninterrupted audio.

1. Under **Devices**, choose a codec your headphones and PC both support.
2. Turn on **Automatic recovery** and confirm the warning. The next time Windows selects a different recognized codec, CodecGuard waits four seconds by default before disconnecting.
3. Choose **Cancel retry** during the countdown to keep listening. If the headphones already disconnected, CodecGuard tries to restore the connection.
4. Check **Activity** to see which codec Windows chose. A retry can leave you on the same codec.

To try again manually, pause playback and choose **Reconnect for AAC** or **Reconnect for SBC** when available. This can interrupt audio even if the current codec is unknown.

## If recovery fails

| What you see | What to do |
|---|---|
| Headphones still offline | Open **Bluetooth settings** and reconnect them manually. |
| Connected but no codec confirmation | Check whether audio works. CodecGuard stops waiting after 22 seconds. |
| Retries paused | Check the device page for the reason. The default cooldown is three minutes. Its expiry won’t disconnect you. |
| Monitoring unavailable | Select **Retry monitoring** if offered. Make sure you’re running the installed app. |

For driver errors or missing events, see [Windows tracing and hardware results](tracing.md).

## Settings

- **Start silently at sign-in** opens CodecGuard in the tray. Closing the dashboard keeps it running.
- **Exit after successful recovery** stops monitoring **all headsets** once a retry restores the chosen codec. Leave this off for continuous monitoring.
- **Show recovery notifications** lets you follow retries without opening the dashboard.

Recovery timing applies to all headsets. Wait for any active retry to finish or cancel it before changing these settings.

| Setting | Default | Custom range |
|---|---|---|
| Maximum attempts | 2 | 1–5 |
| Wait before disconnecting | 4 seconds | 2–15 seconds |
| Wait before reconnecting | 5 seconds | 3–15 seconds |
| Cooldown after failure | 3 minutes | 1–30 minutes |

## Export diagnostics

Open **About → Diagnostics**. Review the preview, then choose **Save as text…** if you want a copy. CodecGuard never uploads it. Use **Refresh preview** to include newer events.

The report includes software and driver versions, adapter details, numbered devices, settings and recent events. It omits names, Bluetooth addresses, microphone activity and exact clock times. Hardware details and event timing can still be distinctive. Share only the lines needed to explain the problem.

**Clear history** removes events from future reports. Copies you already saved stay on disk.
