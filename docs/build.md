# Build and test CodecGuard

Use Windows 11 x64, Git and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) with the Windows Desktop Runtime. Open a regular PowerShell window.

~~~powershell
git clone https://github.com/Raudwin/CodecGuard.git
cd CodecGuard
dotnet restore CodecGuard.slnx
dotnet build CodecGuard.slnx -c Release --no-restore
~~~

Run the commands below from the repository root. To build a specific release, check out its tag before restoring packages. Use **v0.1.0-beta.15** or **v0.1.0-experimental.2**.

## Try two simulated headsets

The demo runs without installing a helper or changing your real headset preferences.

~~~powershell
dotnet run --project src/CodecGuard.Tray -c Release -- --demo
~~~

Select **Demo 1**, choose **AAC**, then **Simulate SBC**. Check **Activity** to see the retry preview. Simulate AAC to see a successful negotiation. Demo 2 keeps its own preference. Select **Exit** to stop.

## Verify the build

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release
~~~

Run the tests on an interactive Windows desktop. A demo tray icon will appear briefly. For optional checks, add arguments after `--` as shown below.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- --discover --probe
~~~

| Argument | What it checks |
|---|---|
| `--drivers` | Shows the adapter and driver details used in diagnostics. |
| `--discover` | Lists paired Bluetooth audio devices by name. Requires at least one paired headset. |
| `--probe` | Checks audio controls and microphone activity without disconnecting a connected headset. |
| `"D:\captures\sample.etl"` | Replays a local Bluetooth trace. Include at least one successful codec negotiation. |

Keep recordings and device names private. Replay uses simulated reconnects.

## Package the Windows installers

Install [Inno Setup 7](https://jrsoftware.org/inno-setup/downloads). Run either command from a regular PowerShell session.

~~~powershell
.\installer\Build.ps1
.\installer\Build.ps1 -ExperimentalCodecs
~~~

Each command publishes the tray and trace helper for win-x64 and creates an unsigned installer with a SHA-256 file under **artifacts\installer**. The second command enables the five experimental targets. Use the [installer guide](../installer/README.md) for separate test outputs, compiler paths, version overrides and isolated installation tests.

A development copy can list devices and edit preferences. Live tracing requires the installed tray and its matching helper. See [how tracing works](tracing.md).

## Measure resource usage

Exit other CodecGuard instances, then run the Release benchmark on an interactive Windows desktop.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- --benchmark
~~~

Leave the dashboard idle when it opens. The benchmark measures discovery with the window open and closed. You can append local ETL files after `--benchmark` to include replay. It never requests a reconnect.

See [resource measurements](benchmark.md) for results from the installed app with live monitoring.
