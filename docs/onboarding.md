# Quick start

Quick start is a four-step guide inside the dashboard. It opens the first time you open the installed app with no saved profiles, global settings or appearance choice. Silent sign-in never opens the guide. If you already use CodecGuard, open **Settings → Quick start** to review your setup.

## Walkthrough

1. **Device** · Choose a paired headset. Connected devices appear first. If you don't see yours, open **Bluetooth settings**, pair it and return to CodecGuard. **Refresh** restarts discovery.
2. **Codec** · Check the codec, sample rate and time Windows reported them. If the headset connected before monitoring started, the codec may be unknown. You can continue without reconnecting. Use **Retry monitoring** if the trace helper is unavailable.
3. **Preferences** · Leave **Monitor only** selected to observe connections. Choosing a preferred codec previews retries. Select a codec that both Windows and your headphones support. Automatic recovery requires separate confirmation for this device. Changing the codec clears prior recovery consent. Choices take effect when selected.
4. **Tray** · Review the connection and your sign-in choice. If you opted in, **Reconnect for AAC** or **Reconnect for SBC** may be available. A retry can interrupt playback or switch it to speakers. Cancel during the delay or check **Activity** for the result. **Finish** returns to the dashboard without requesting a retry.

Close the window to keep monitoring. Click the tray shield to reopen it, or right-click and choose **Exit** to stop monitoring.

## Resume, skip or replay

Navigate to another page whenever you like. Use **Resume quick start** on the dashboard to continue. Closing the window mid-guide resumes the same step next time. If the chosen device disappears, the guide returns to device selection and waits for you to choose again or for that device to return.

**Skip** and **Finish** dismiss the guide. Both keep any choices already made. **Settings → Quick start** replays the guide with your current preferences. The **--demo** build opens directly on the dashboard. You can replay the guide there with sample devices and temporary preferences. The demo cannot reconnect hardware.

## Local data

The installed tray stores a version, step and, while needed, the selected device's existing profile hash in **%LOCALAPPDATA%\CodecGuard\quick-start.json**. It clears the device hash when you skip or finish. The guide stores no raw addresses, names or audio. A damaged or newer progress file is preserved. Uninstalling with preference removal deletes the progress file.

## Validation

Automated tests cover first-run eligibility, saved preferences, two simulated headphones, interruption and resume, missing codec events, device removal, completion, replay, skipping and unreadable progress. Before release, check the installed guide at different Windows display scales, with a screen reader and with a real headset. For the live test, make sure audio interruption is acceptable and confirm the result from a fresh negotiation in Activity.
