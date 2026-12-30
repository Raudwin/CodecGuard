# Windows tracing and sign-in

CodecGuard uses two processes on Windows 11 x64. The tray refuses an elevated launch. It owns the dashboard, per-user settings, device discovery and Windows audio requests. The elevated helper has no UI, no settings file and no API to issue commands. Its job is to open the Bluetooth ETW session and forward successful negotiations.

The installed tray starts the **CodecGuard Trace** scheduled task on demand. The helper serves a one-way pipe in the current desktop session. The pipe grants read access to the signed-in user and denies network access. Both ends check the other process's executable path and session. A fixed version header indicates readiness, followed by 24-byte records containing Bluetooth address, codec ID, sample rate and time. The tray rejects malformed records. Losing the connection pauses recovery and clears the last observed codec.

The helper exits if no verified client connects within 15 seconds or the connected tray process terminates. The sign-in option only starts the normal tray. Never create a sign-in trigger for the elevated helper.

## Reconnect failures

A potentially temporary rejection starts one reconnect-only retry per recovery cycle when the attempt limit allows. The delayed request uses the original A2DP filter. CodecGuard rechecks the device address and container, saved consent, discovery, tracing, legacy guard and microphone protection. A timer more than five seconds late cannot send the extra request. A preferred codec observed after a rejected command and before the next request cancels the retry without triggering automatic exit.

The diagnostic timeline keeps a rejected request with a scheduled retry inside the same recovery duration. It separates final rejection, confirmation timeout, and a confirmed fallback at the retry limit. Cooldown state is exported without the local clock time. Rejection tests use a simulated radio. A real Windows rejection has not been induced on the Q20i.

### Q20i confirmation timeout

In a Windows 11 test with beta 12, the soundcore Q20i was powered off after **Reconnect for AAC** reached the 15-second reconnect countdown. The countdown served as the cue because the audio disconnect produced no audible signal. Windows accepted the reconnect request while the headset was offline. With no fresh codec event, CodecGuard timed out 22 seconds later. Diagnostics showed one disconnect request, one reconnect request and 41.4 seconds from scheduling to timeout.

The dashboard and device page offered **Open Bluetooth settings**. After power-on, the Q20i negotiated SBC at 44.1 kHz. The warning cleared and Activity recorded **Retry skipped during cooldown**. The three-minute cooldown prevented another automatic disconnect despite the AAC preference.

At cooldown expiry, **Reconnect for AAC** became available again without interrupting the SBC connection. With the original five-second reconnect delay restored, one manual retry verified AAC at 48 kHz.

## Two headsets on one adapter

Beta 12 ran on Windows 11 build 26300 with a MediaTek USB adapter (13D3:3622, driver 1.1042.0.499) and Windows A2DP driver 10.0.26100.10068. The read-only probe resolved a unique active A2DP endpoint and opened its control interface for each connected headset. It issued no Bluetooth commands.

| Headset | Mode | Before placing the WF-C500 in its case | In the case | After removal |
|---|---|---|---|---|
| soundcore Q20i | Automatic, AAC target | AAC at 48 kHz | AAC at 48 kHz | AAC at 48 kHz |
| WF-C500 | Monitor only | AAC at 48 kHz | Offline, codec cleared | Fresh AAC at 48 kHz |

Activity recorded no retry or Q20i disconnect during the WF-C500 cycle. This run tested monitoring and device isolation. It did not test WF-C500 recovery or simultaneous playback.

### WF-C500 event timing

Across five WF-C500 connections, Diagnostics recorded 3.7, 27.4, 3.8, 3.9 and 3.8 seconds from the connection entry to the codec entry. On the slow run, the Windows AAC event timestamp was about two seconds after the connection entry. The remaining 25 seconds elapsed before Activity logged that event. No trace interruption appeared in the timeline.

In the final two runs, the other paired source had Bluetooth off. One run had Activity open and one had the dashboard open. In both runs the helper wrote a 24-byte record in the same second that Activity logged AAC, about two seconds after the Windows timestamp. The original run lacked a helper write measurement, so the cause of the delay remains unknown. The dashboard can display late observations. Recovery ignores events more than ten seconds old.

### WF-C500 recovery and cancellation

In a separate beta 12 test, the WF-C500 had one working earbud. A temporary SBC preference, one attempt per cycle and a 15-second reconnect delay let us test cancellation while the Q20i stayed connected. A fresh AAC negotiation triggered an automatic disconnect after the four-second grace period.

Canceling six seconds into the reconnect delay immediately requested restoration. The WF-C500 endpoint returned within about a second. Windows selected AAC again. In beta 12, this event started a new cycle that disconnected the earbuds again about six seconds after cancellation. That cycle completed a reconnect, observed AAC at 48 kHz and entered cooldown at the retry limit. The Q20i retained its original active A2DP endpoint in all 490 samples over 130 seconds. The longest interval between samples was 396 ms. We did not measure uninterrupted playback.

Beta 13 suppresses automatic retries triggered by fallback events from the canceled reconnect's confirmation window. A simulated replay reproduced the second disconnect before the fix and passed afterward.

On installed beta 13 (revision `7adfdc1`), we repeated the test with the same settings. We canceled about five seconds into the 15-second delay. The WF-C500 endpoint returned within about a second. Windows negotiated AAC at 48 kHz and Activity recorded **Retry skipped after cancellation**. The manual reconnect button remained available. There was no second disconnect during the 22-second confirmation window or after it expired. We restored **Monitor only** after observing the result for 38 seconds.

The Q20i retained its original active A2DP endpoint in all 400 samples over 105 seconds. The longest interval between samples was 271 ms. This checks endpoint availability while playback was paused.

### Repeating the two-headset check

To repeat the check, pause playback and leave the second headset in **Monitor only**. Run the following from the repository root with both devices connected, with only the first connected, and again after reconnecting the second.

~~~powershell
dotnet run --project tests/CodecGuard.Tests -c Release -- --discover --probe
~~~

Check both device rows and compare **Last observed** with the corresponding Activity entry. Record the adapter model and driver versions from Diagnostics, along with any delay. Keep device names, addresses and raw traces private when sharing results.

## Monitoring reliability

The tray retries a failed helper connection or stopped device watcher after 3, 6, 15, 30, 60 and 120 seconds, then every five minutes. Each has an independent timer that stops when monitoring is healthy. After one minute of stable operation the next failure starts at three seconds again. **Refresh** can retry sooner. These delays are separate from the per-device Bluetooth reconnect limit.

After an interruption, check **Activity** for the restoration event. The codec stays unknown until Windows negotiates again. On resume the tray refreshes device discovery, clears old codec observations and ignores queued events from before wake.

In a Windows 11 live test, stopping only the CodecGuard A2DP trace session three times caused the helper to exit each time. The same tray process restored monitoring with a new helper and an active Bluetooth provider after approximately 3.5, 6.4 and 15.5 seconds, including startup and verification time. The Q20i stayed connected. This test did not require a new Bluetooth negotiation.

### Modern Standby test

Windows recorded 36 seconds in S0 Modern Standby on the test laptop. The tray and helper kept their process IDs across wake. The Q20i remained listed as connected, with no new codec negotiation on wake. Power-cycling the headphones after wake produced a fresh SBC event at 44.1 kHz. CodecGuard verified AAC at 48 kHz on the first retry, 12 seconds after observing SBC, without a manual refresh or app restart.

This checks post-wake discovery, tracing and recovery. Hibernation and sleep during an active retry remain untested on hardware.

### Microphone protection

With automatic recovery enabled, the tray subscribes to [new capture sessions](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessionmanager2-registersessionnotification) and [session state changes](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessionevents-onstatechanged). Any microphone can protect every device. The tray keeps a monotonic timestamp in memory, without recording audio or identifying the app. A new capture extends the 15-second protection period. Silent capture still counts.

The tray also checks active sessions at scheduling and immediately before disconnecting. If a capture endpoint disappears during registration, the tray retries discovery while retaining other subscriptions. A listener failure leaves the two live checks in place while registration retries. These checks can miss calls with inactive capture or gaps longer than the protection period. A final preflight block starts the configured cooldown. Neither cooldown nor buffer expiry initiates a Bluetooth reconnect. A fresh fallback event is required.

### Active microphone test

With Discord using a microphone, a Q20i power cycle led to an SBC negotiation at 44.1 kHz. A separate read-only check of Windows capture sessions briefly showed no active microphone around negotiation. CodecGuard scheduled a retry. At the final check four seconds later it detected an active microphone, canceled the disconnect and entered the configured three-minute cooldown. No automatic disconnect occurred.

With the buffer enabled, a Discord mic test showed the recent-use flag clearing approximately 15 seconds after capture stopped. During a separate reconnect, the Q20i negotiated SBC at 44.1 kHz and Activity recorded “Recovery skipped · Microphone used in the last 15 seconds” before any retry was scheduled. The same test exposed a capture endpoint being invalidated during a Bluetooth profile change. After isolating endpoint registration failures and waiting for the buffer to expire, a fresh power cycle recovered from SBC to AAC at 48 kHz on the first retry in 12 seconds. No listener interruptions appeared in Activity during that reconnect.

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
