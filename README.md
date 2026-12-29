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

## Observe real connections

Run the following command from a shell with permission to start Windows event tracing sessions. Most installations require administrator approval.

~~~powershell
dotnet run --project src/CodecGuard.Tray -c Release
~~~

Start the app before the next Bluetooth connection. The tray shows the **last successful negotiation** for each observed address, including time and sample rate. A headset connected before startup may be absent until it negotiates again. A listed headset may have since disconnected.

- New devices start in **Monitor only**. Changes apply to the next negotiation and last until exit.
- The app distinguishes SBC and AAC. Other codec IDs remain unknown. Hands-free calls and LE Audio are outside this preview.
- Devices have a session number and the last four address digits. The app keeps state in memory and does not record audio or send telemetry.
- A preview counts up to two hypothetical retries followed by a three-minute cooldown. A preferred codec resets the simulation. No retries actually run.

## Verify the build

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release
~~~

This console test runner checks event decoding, per-device preferences, retry limits, stale events, and the tray on an interactive Windows desktop. It briefly creates and closes a demo tray icon. A failed check exits with an error.

To test a local Windows Bluetooth ETL recording containing at least one successful A2DP negotiation, append the file path after the argument separator.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- "D:\captures\sample.etl"
~~~

The replay uses the same event parser as live monitoring. It prints aggregate codec counts. Keep raw recordings private because they can contain identifiers. Do not commit trace exports or machine-specific settings.

## Development priorities

1. Validate live monitoring with a real SBC/AAC headset and handle disconnects, resume and stale state.
2. Resolve friendly names and Windows audio endpoints reliably. Persist user preferences locally.
3. Add opt-in recovery only after validating identity, call detection, connection state and retry cancellation. Verify each attempt with a fresh negotiation.
4. Collect anonymized compatibility results before enabling additional codec families.

The initial validation hardware is one soundcore Q20i. Multiple-device tests are simulated.

[Windows Bluetooth Classic audio](https://learn.microsoft.com/en-us/windows-hardware/drivers/bluetooth/bluetooth-classic-audio) · [ETW session permissions](https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-starttracea)
