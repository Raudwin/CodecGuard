# Windows installer

Build in a regular PowerShell session on Windows 11 x64 with the .NET 10 SDK and [Inno Setup 7](https://jrsoftware.org/inno-setup/downloads). From the repository root run

~~~powershell
.\installer\Build.ps1
~~~

The script publishes both projects in Release mode and packages them into **artifacts\installer\CodecGuard-0.1.0-beta.14-win-x64.exe**. The build is framework-dependent and unsigned. Setup checks for stable x64 .NET 10 and Windows Desktop runtimes before it installs anything. It does not download dependencies automatically.

Use **-Version 0.1.0-beta.15** to set a different version or **-Compiler 'D:\Tools\Inno Setup 7\ISCC.exe'** to choose a compiler. The adjacent **.sha256** file records the checksum of that build. Compare it with the output of

~~~powershell
Get-FileHash .\artifacts\installer\CodecGuard-0.1.0-beta.14-win-x64.exe -Algorithm SHA256
~~~

## Experimental codecs

Run `.\installer\Build.ps1 -ExperimentalCodecs` to build **CodecGuard-0.1.0-experimental.1-win-x64.exe**. The switch compiles both programs with the experimental codec catalog and a separate helper handshake. Custom versions for this build must follow `x.y.z-experimental.N`. Both installers use the same install location and helper task. See the [testing and rollback instructions](../docs/experimental.md).

Run both test configurations from the repository root. Keep output directories separate so each check runs against the intended catalog.

~~~powershell
dotnet build CodecGuard.slnx -c Release --artifacts-path artifacts/standard-check -p:ExperimentalCodecs=false
.\artifacts\standard-check\bin\CodecGuard.Tests\release\CodecGuard.Tests.exe
dotnet build CodecGuard.slnx -c Release --artifacts-path artifacts/exp-check -p:ExperimentalCodecs=true
.\artifacts\exp-check\bin\CodecGuard.Tests\release\CodecGuard.Tests.exe
~~~

## How installation works

- Run Setup normally from an administrator account. Use the same account for elevation. Setup checks the interactive session against Task Scheduler because the task, shortcut and startup entry belong to that user. The deployment supports one monitoring account per computer.
- The tray and helper verify each other's paths at runtime. Setup uses **Program Files\CodecGuard** and rejects other destinations. The **CodecGuard Trace** task runs on demand, has no sign-in trigger and can run on battery. Only the helper runs elevated during monitoring.
- Exit the tray before upgrades or removal. Setup accepts an existing helper task for the same user and installed executable with no arguments or triggers. If migrating from an older manually deployed build, disable any legacy elevated tray startup task. Setup leaves unrelated tasks and files alone.
- Silent installation uses **/VERYSILENT /SUPPRESSMSGBOXES /NORESTART**. Add **/TASKS="startup"** to enable startup or **/MERGETASKS="!startup"** to disable it. Without an override, a new installation defaults to off and an upgrade follows the existing tray setting. Silent installation skips launching the tray.
- **Create a desktop shortcut** is optional. A new install leaves it unchecked. Upgrades detect the current user's matching shortcut. For silent installs use **/MERGETASKS="desktopicon"** to add it or **/MERGETASKS="!desktopicon"** to remove it. To select both options explicitly use **/TASKS="startup,desktopicon"**.
- Uninstall removes the Start menu and optional desktop shortcuts, installed files, matching startup command and helper task. Silent removal with **/VERYSILENT /SUPPRESSMSGBOXES /NORESTART** keeps preferences. Interactive removal offers to delete **profiles.json**, **profiles.experimental.json**, **settings.json**, **appearance.txt** and **quick-start.json** in **%LOCALAPPDATA%\CodecGuard**.

## Isolated smoke test

Build the test installer from a trusted checkout in a regular shell.

~~~powershell
.\installer\Build.ps1 -TestPackage
~~~

Then use an elevated x64 PowerShell session under the same Windows account.

~~~powershell
.\installer\Test-Installer.ps1
~~~

Pass the same **-Version** to both scripts if overriding the default. The test uses a separate **CodecGuard Setup Test** directory, task, shortcut, startup value, data directory and uninstall registration. It checks path and startup conflicts, installs, reinstalls with different startup and desktop shortcut settings, inspects the task definition, checks profile and Quick start progress preservation and uninstalls. Logs go to **artifacts\installer**.

The test package contains the real binaries with their production path checks. Do not distribute or launch the test copy. The test does not start either process or reconnect Bluetooth devices. Before a public release, test the regular wizard in a clean Windows 11 VM, including the missing-runtime prompt, the unelevated finish-page launch, sign-in startup, upgrades from an older version and explicit preference removal.
