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

Automated tests cover first-run eligibility, saved preferences, two simulated headphones, interruption and resume, missing codec events, device removal, completion, replay, skipping and unreadable progress.

### Beta 14 on Windows 11

The silent uninstaller removed the application, trace task, startup entry and both shortcuts while preserving saved preferences. With the saved data set aside, a clean installation opened Quick start. A soundcore Q20i went offline and reconnected on SBC at 44.1 kHz. Activity confirmed the negotiation. The guide defaulted to **Monitor only**. Selecting AAC by keyboard left automatic recovery off. Reopening the window resumed Preferences with AAC selected. Finish cleared the saved device key without requesting a reconnect.

After restoring the original settings, the Q20i again negotiated SBC at 44.1 kHz. With AAC recovery enabled, the first retry restored AAC at 48 kHz. Activity confirmed the preferred codec 11 seconds after recording the fallback. The four saved files matched their pre-test backups byte for byte.

The installed guide was checked at 100% scale with keyboard navigation and Windows accessibility labels. An off-screen test using the installed assemblies and simulated devices checked all four steps at 780 × 475 and 910 × 685 logical pixels. At simulated 100%, 125%, 150% and 200% scales, controls had accessible names, stayed within their panels and remained reachable by scrolling. Live testing at higher Windows scales and spoken screen-reader feedback remain unverified.
