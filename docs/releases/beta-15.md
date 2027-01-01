**Official 0.1.0 beta for Windows 11 x64 · Build 15**

CodecGuard shows which Bluetooth Classic codec Windows negotiated, remembers a target for each headset and can retry a connection when Windows falls back. This build recognizes SBC and AAC.

New headsets start in **Monitor only**. Closing the dashboard keeps monitoring active in the tray. CodecGuard reads connection events and never records your audio.

### Install

1. Download **CodecGuard-0.1.0-beta.15-win-x64.exe** and its **.sha256** file. The installer is unsigned. Compare the release checksum with the output of this PowerShell command in the download folder.

   ~~~powershell
   Get-FileHash .\CodecGuard-0.1.0-beta.15-win-x64.exe -Algorithm SHA256
   ~~~

2. Install the [Microsoft .NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed. Exit an existing CodecGuard tray session, run Setup normally and approve the prompt with the same Windows administrator account.
3. Start in **Monitor only**. Headsets already connected can show an unknown codec until the next negotiation. See [Quick start](https://github.com/Raudwin/CodecGuard/blob/main/docs/onboarding.md).

### What to expect

- Choose **SBC** or **AAC** to preview a retry. Each device requires a separate opt-in for automatic recovery. Existing regular profiles and consent survive upgrades.
- Windows makes the final codec choice. Recovery can interrupt playback or send sound to speakers. Microphone checks can miss calls. Avoid testing during calls.
- Canceling after a disconnect requests immediate restoration. A fallback from that reconnect cannot start a second automatic attempt during the confirmation window.
- Recovery is experimental. Hardware checks on one MediaTek adapter included a soundcore Q20i and Sony WF-C500. The cancellation fix was tested on beta 13. Other adapters, uninterrupted simultaneous playback and real driver rejections need more coverage. LE Audio and hands-free audio are outside this beta.

### Help test

[Share a hardware result](https://github.com/Raudwin/CodecGuard/issues/new?template=compatibility.yml) or [report a bug](https://github.com/Raudwin/CodecGuard/issues/new?template=bug_report.yml). In **About → Diagnostics**, review the preview before sharing any excerpts. Do not post raw traces, personal device names, profiles or Bluetooth addresses.

Looking for aptX or LDAC? The [separate experimental release](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-experimental.2) is provided as-is and untested on those devices. Read the [experimental testing guide](https://github.com/Raudwin/CodecGuard/blob/main/docs/experimental.md) before switching builds.
