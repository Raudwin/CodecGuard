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

This console test runner checks event decoding, per-device preferences, retry limits, stale events, and the tray on an interactive Windows desktop. It briefly creates and closes a demo tray icon. A failed check exits with an error.

Append **--drivers** after the argument separator for a read-only check of the sanitized Bluetooth adapter and driver section. It does not open the tray, reconnect devices or save a report.

Append --discover after the argument separator for a live tray discovery check. It requires a paired Classic audio sink, prints friendly names locally and leaves connections alone.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- --discover
~~~

Append --probe to check active A2DP endpoint matching, control availability and microphone activity without requesting a disconnect. This requires at least one connected compatible device. If replay inputs contain SBC and AAC for the same device, the test runner also exercises recovery using a simulated radio and synthetic timing.

To test a local Windows Bluetooth ETL recording containing at least one successful A2DP negotiation, append the file path after the argument separator.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- "D:\captures\sample.etl"
~~~

The replay uses the same event parser as live monitoring. It prints aggregate codec counts. Keep raw recordings private because they can contain identifiers. Do not commit trace exports or machine-specific settings.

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

The benchmark starts the real tray context and discovery watchers. This test harness runs outside the installed directory, so it only measures discovery and optional replay. See the [installed comparison](benchmark.md) for combined live process results. Each phase settles for four seconds, then measures process CPU over 20 seconds and samples memory at the end. Leave the dashboard idle when it opens. The last phase closes it and keeps the tray running. No forced garbage collection or working set trimming is performed.

Memory results include the test harness. Private working set estimates resident pages exclusive to the process. Total working set includes shareable code and libraries. Private commit can include nonresident memory. CPU percentages use all logical processors. An interval with no measurable CPU time can still include very short bursts.

Optional ETL paths after **--benchmark** preload recorded negotiations when live tracing is unavailable. Replayed events use the current time and can affect memory through trace decoding. This measures a different workload from a live session. The benchmark never initiates a Bluetooth reconnect.
