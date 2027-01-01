**For hardware testers only. Provided as-is.** This build adds five unverified Bluetooth Classic targets alongside SBC and AAC. All five passed simulated identification and recovery tests. I don’t have a device that negotiates any of these five codecs, so I haven’t tested them on real hardware. Detection and recovery may fail even when the codec appears in the menu.

| Target | What to check |
|---|---|
| aptX | Classic aptX on a compatible headset and PC |
| aptX Adaptive | Requires compatible hardware. An Adaptive event does not verify lossless mode. |
| aptX HD, aptX LL, LDAC | Requires an existing stack that can negotiate the codec and expose its identifiers to Windows tracing. |

**CodecGuard cannot force a codec.** Windows chooses the result. The menu lists possible targets and does not detect capabilities. This installer adds no Bluetooth drivers or encoders. Unknown vendor identifiers remain passive.

### Install and test

1. Download **CodecGuard-0.1.0-experimental.2-win-x64.exe** and its **.sha256** file. The installer is unsigned. Compare the release checksum with the output of this PowerShell command.

   ~~~powershell
   Get-FileHash .\CodecGuard-0.1.0-experimental.2-win-x64.exe -Algorithm SHA256
   ~~~

2. Use Windows 11 x64 with the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Exit the tray, run Setup and approve the prompt with the same administrator account. **This replaces the regular build.** Experimental uses separate device profiles and shares global settings.
3. Begin in **Monitor only**. Check **Activity** for a fresh negotiation. Only target codecs your hardware supports. For an optional live retry, pause playback, avoid calls and choose one attempt. Reconnecting can send audio to speakers. Use **Cancel retry** if needed.
4. [Report what you observed](https://github.com/Raudwin/CodecGuard/issues/new?template=compatibility.yml), including unchanged or unknown codecs. Review **About → Diagnostics** before sharing. Omit raw traces, addresses, personal names and profile files.

### Return to the regular beta

Select **Monitor only**, restore any timing changes, exit the tray and run the [regular beta installer](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-beta.15). Switching back restores that build’s saved device preferences and consent. See the [testing and rollback guide](https://github.com/Raudwin/CodecGuard/blob/main/docs/experimental.md).
