# Windows tracing and hardware results

CodecGuard uses Windows Bluetooth events to identify the codec. The tray handles device discovery, preferences and reconnects. A separate helper reads the events and forwards them to the tray.

## Monitoring reliability

If monitoring stops, CodecGuard clears the last reading and pauses recovery. It automatically retries the helper and device discovery. Choose **Refresh** to try sooner. Check **Activity** for confirmation that monitoring has resumed.

After sleep or a monitoring interruption, the codec stays unknown until Windows reports a new connection. A late event may appear in Activity, but an event more than ten seconds old cannot trigger automatic recovery.

## Reconnect failures

If Windows temporarily rejects a reconnect, CodecGuard can use one remaining attempt to request it again without disconnecting a second time. Setting **Maximum attempts** to 1 disables this extra request. Access denied and unsupported requests stop immediately.

If Windows accepts the request, CodecGuard waits up to 22 seconds for a fresh codec reading from that headset. A different recognized codec can trigger another retry if attempts remain. A timeout ends the cycle because playback may already work. [Troubleshooting](guide.md#if-recovery-fails)

### Microphone protection

CodecGuard checks for microphone use when scheduling a retry and again before disconnecting. Activity on any microphone protects all headsets for 15 seconds after the last detected use. CodecGuard does not record audio. Calls with no active microphone or long gaps in capture can go undetected.

## Hardware results

These observations come from one Windows 11 PC with a MediaTek adapter. Results may differ on other hardware.

| Test | Result |
|---|---|
| soundcore Q20i | One retry restored AAC at 48 kHz after Windows chose SBC at 44.1 kHz. |
| Q20i powered off during a retry | CodecGuard timed out and waited through the cooldown without another disconnect. |
| Sony WF-C500 | Windows kept AAC despite an SBC target. Canceling a retry restored the connection without a second disconnect on beta 13. |
| Both headsets connected | Disconnecting the WF-C500 left the Q20i connected. Simultaneous playback was not tested. |
| Wake from Modern Standby | The Q20i reconnected and recovered AAC on the first retry. |
| Microphone in use | CodecGuard blocked the retry during a Discord microphone test. |

One WF-C500 codec event took about 25 seconds to reach Activity. The delay did not recur in follow-up tests. Its cause is unknown. Driver rejection handling has only been tested in simulation.

### Repeating the two-headset check

To repeat the check, pause playback and leave the second headset in **Monitor only**. Run the following from the repository root with both devices connected, with only the first connected, and again after reconnecting the second.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- --discover --probe
~~~

Check both device rows and compare **Last observed** with the corresponding Activity entry. Record the adapter model and driver versions from Diagnostics, along with any delay. Keep device names, addresses and raw traces private when sharing results.

## How the helper runs

The installed tray starts the **CodecGuard Trace** scheduled task on demand. Only the helper runs elevated. Its one-way connection lets it report events to the tray. It cannot issue Bluetooth commands. Both processes check the other’s executable path and Windows session.

The helper exits when the tray stops. Sign-in startup launches the tray only. Never add a sign-in trigger to the elevated task.

## Deployment layout

The [Inno Setup installer](../installer/README.md) configures the layout below. Use Installed apps for removal if you used Setup.

### Manual deployment

For a fresh deployment build both projects in an ordinary shell from a trusted checkout. Use the .NET 10 SDK and the Windows x64 Desktop Runtime.

~~~powershell
dotnet publish src/CodecGuard.Tray -c Release -r win-x64 --self-contained false -o artifacts/release
dotnet publish src/CodecGuard.Trace -c Release -r win-x64 --self-contained false -o artifacts/release/Trace
~~~

Install the verified contents of the release directory into a fresh, administrator-controlled **C:\Program Files\CodecGuard** folder. Use the default Program Files permissions. The helper and all its dependencies must be protected from changes by standard users. Never point an elevated task at a development folder.

- The executable paths are **CodecGuard.Tray.exe** and **Trace\CodecGuard.Trace.exe** under the install folder.
- Register a task named **CodecGuard Trace** for the same interactive Windows account, highest available privileges, no triggers, demand start enabled. The action must be the full installed helper path with its containing directory as the working directory. Allow battery operation, ignore new instances and remove the execution time limit.
- This deployment expects a split-token Windows administrator account. It does not grant administrator permissions to a standard Windows account.
- Disable any old elevated CodecGuard login trigger before launching the new tray. Start **CodecGuard.Tray.exe** normally and check Settings for tracing status. Enable **Start silently at sign-in** to register the installed tray with **--tray** under the current user's Windows Run key.
- To uninstall, turn off startup, exit the tray, remove the helper task and remove the installed application files. The user can keep the local profiles for future installations.

Microsoft references include [ETW permissions](https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-starttracea), [task run levels](https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-runlevel-principaltype-element) and [named pipe access control](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights).
