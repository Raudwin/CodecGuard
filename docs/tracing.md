# Windows tracing and sign-in

CodecGuard uses two processes on Windows 11 x64. The tray refuses an elevated launch. It owns the dashboard, per-user settings, device discovery and Windows audio requests. The elevated helper has no UI, no settings file and no API to issue commands. Its job is to open the Bluetooth ETW session and forward successful negotiations.

The installed tray starts the **CodecGuard Trace** scheduled task on demand. The helper serves a one-way pipe in the current desktop session. The pipe grants read access to the signed-in user and denies network access. Both ends check the other process's executable path and session. A fixed version header indicates readiness, followed by 24-byte records containing Bluetooth address, codec ID, sample rate and time. The tray rejects malformed records. Losing the connection pauses recovery. The tray retries helper startup a limited number of times.

The helper exits if no verified client connects within 15 seconds or the connected tray process terminates. The sign-in option only starts the normal tray. Never create a sign-in trigger for the elevated helper.

## Deployment layout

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
