# CodecGuard

A Windows 11 tray utility that watches Bluetooth Classic audio negotiations. Choose a preference for each observed device and see whether a fallback would trigger a retry.

**Development preview.** This build never disconnects headphones, changes drivers, or installs a startup task. Windows chooses the codec. The preview evaluates what to do when Windows chooses a different one.

## Try two simulated headsets

Use the .NET 10 SDK on Windows 11 with the desktop runtime.

~~~powershell
dotnet build -c Release
dotnet run --project src/CodecGuard.Tray -c Release -- --demo
~~~

Right-click the information icon in the notification area. Open **Demo 1**, choose **Prefer AAC**, then choose **Simulate SBC**. Reopen Demo 1 to see the retry preview. Simulate AAC to see a successful negotiation. Demo 2 keeps its own preference. Select **Exit** to stop.

## Choose a preference

~~~powershell
dotnet run --project src/CodecGuard.Tray -c Release
~~~

Right-click the tray icon. CodecGuard lists paired Bluetooth Classic audio sinks by their Windows names, even when offline. Windows supplies connection and name updates. Use **Refresh devices** to restart discovery if needed. The connection label describes the Bluetooth link. It does not indicate which device is playing audio.

Open a device and choose **Prefer AAC** or **Prefer SBC**. Changes apply to the next negotiation. Choose **Monitor only** to clear that device's preference. This is the default for new devices. Duplicate names get a short address suffix.

- **Discovery** works independently of codec tracing. A headset already connected at startup appears immediately after enumeration. Until the app observes a negotiation, its codec is unknown.
- **Codec monitoring** uses Windows event tracing (ETW). If the tray reports it unavailable, check tracing permissions. The app usually needs to run as administrator to start a trace. Discovery and preferences still work without tracing.
- **Status** shows the last observed codec and the submenu gives the time and sample rate. Disconnecting or resuming from sleep clears the observation. Codes other than SBC and AAC remain unknown. Hands-free calls and LE Audio are outside this preview.
- **Preview** counts up to two hypothetical retries followed by a three-minute cooldown. A preferred codec resets the simulation. No retries actually run.

### Local settings

The app saves explicit choices under %LOCALAPPDATA%\CodecGuard\profiles.json using a hash of the Bluetooth address. A rename keeps the preference. A new Bluetooth address gets a separate profile. Unpairing removes the tray entry but retains the preference for future pairing. No audio, names, raw addresses or event history are saved by CodecGuard. Demo mode never reads or writes real profiles.

If the settings file cannot be read, the tray starts in monitor-only mode with editing disabled. Exit, back up the file and move it aside to start fresh. The app sends no telemetry.

## Verify the build

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release
~~~

This console test runner checks event decoding, per-device preferences, retry limits, stale events, and the tray on an interactive Windows desktop. It briefly creates and closes a demo tray icon. A failed check exits with an error.

Append --discover after the argument separator for a live tray discovery check. It requires a paired Classic audio sink, prints friendly names locally and leaves connections alone.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- --discover
~~~

To test a local Windows Bluetooth ETL recording containing at least one successful A2DP negotiation, append the file path after the argument separator.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- "D:\captures\sample.etl"
~~~

The replay uses the same event parser as live monitoring. It prints aggregate codec counts. Keep raw recordings private because they can contain identifiers. Do not commit trace exports or machine-specific settings.

## Development priorities

1. Validate physical reconnects, resume and live codec changes on more Windows Bluetooth adapters.
2. Map each Bluetooth address to its exact Windows playback endpoint before enabling any connection controls.
3. Add opt-in recovery only after validating identity, call detection, connection state and retry cancellation. Verify each attempt with a fresh negotiation.
4. Collect anonymized compatibility results before enabling additional codec families.

The initial validation hardware is one soundcore Q20i. Simultaneous playback devices are tested in simulation.

[Windows Bluetooth Classic audio](https://learn.microsoft.com/en-us/windows-hardware/drivers/bluetooth/bluetooth-classic-audio) · [ETW session permissions](https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-starttracea)
