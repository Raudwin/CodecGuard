# CodecGuard

[Download 0.1.0 Beta](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-beta.15) · [Quick start](docs/onboarding.md) · [Build from source](docs/build.md)

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/T5O72BOLQ2)

**See which Bluetooth audio codec Windows chose, and decide whether to try again.**

I built CodecGuard because my soundcore Q20i would sometimes connect using SBC even though the same headphones and PC could use AAC. Reconnecting often helped, but I wanted to know what Windows had actually selected without digging through traces or repeatedly switching my headphones off and on.

CodecGuard runs quietly in the Windows 11 notification area. **New headsets start in Monitor only.** You can close the dashboard, leave notifications off and check the last connection whenever you want. It reads Bluetooth connection events, never records audio and sends no telemetry.

![CodecGuard dashboard showing two simulated headphones using SBC and AAC](docs/dashboard-dark.png)

[View the light theme](docs/dashboard-light.png) · [See resource measurements](docs/benchmark.md)

## How much should CodecGuard do?

| Your choice | What happens |
|---|---|
| **Monitor only** | See the last observed codec, sample rate and time. CodecGuard leaves the connection alone. |
| **AAC or SBC** | Save a target for this headset and preview retries in Activity. Selecting a codec alone never disconnects you. |
| **Automatic recovery** | After you opt in for that headset, CodecGuard can request a reconnect when it sees a different recognized codec. You can cancel during the countdown. |

**Windows makes the final choice.** CodecGuard cannot force a codec, install an encoder or add support to your headphones. In a [Q20i test](docs/onboarding.md#beta-14-on-windows-11), one retry restored AAC at 48 kHz. In a [Sony WF-C500 test](docs/tracing.md#wf-c500-recovery-and-cancellation), Windows kept AAC even with SBC selected.

Recovery is experimental. It can interrupt playback, route audio to speakers or leave a headset offline. Microphone checks can miss calls. Keep recovery off when uninterrupted audio matters. [How retries, cancellation and cooldowns work](docs/guide.md#automatic-recovery)

## Install

1. Download the [official 0.1.0 beta for Windows 11 x64](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-beta.15). Choose the **.exe** and its **.sha256** file under Assets. Both builds are unsigned. Follow the release instructions to verify the checksum.
2. Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if needed. If upgrading, right-click the tray icon and choose **Exit**.
3. Run Setup normally and approve the prompt with the same Windows administrator account. The tray runs as a regular user. Only the on-demand tracing helper needs elevation during monitoring.
4. Open CodecGuard and follow [Quick start](docs/onboarding.md). If your headset was already connected, **Codec unknown** can appear until the next connection. Pause playback before reconnecting.

Startup at sign-in is optional. To uninstall, exit the tray and use **Windows Settings → Apps → Installed apps → CodecGuard**. Choose **No** when asked to remove preferences if you want to keep them.

## Compatibility and limits

The regular beta recognizes **SBC and AAC** for Bluetooth Classic stereo audio (A2DP). It relies on events exposed by Windows and your driver. A connected device may have no codec reading, and a connection alone does not tell you where sound is playing. Hands-free call audio and LE Audio are outside this release.

Hardware testing so far covers a soundcore Q20i and Sony WF-C500 on one MediaTek adapter. Other adapters, simultaneous playback and some driver failures still need testing.

### Experimental build for hardware testers

The [separate experimental release](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-experimental.2) adds **aptX, aptX HD, aptX LL, aptX Adaptive and LDAC** as possible targets. I don’t own a device that negotiates these codecs, so I’ve only tested them with simulated events. **These five targets are unverified on hardware and provided as-is.** Seeing a codec in the menu does not mean your setup supports it.

The installers replace each other. Each build keeps separate device preferences and recovery consent. Global settings are shared. [How to test and switch back](docs/experimental.md)

## Help improve compatibility

[Share a hardware result](https://github.com/Raudwin/CodecGuard/issues/new?template=compatibility.yml) or [report a bug](https://github.com/Raudwin/CodecGuard/issues/new?template=bug_report.yml). Results where the codec stayed the same are useful too. Review [diagnostic privacy](docs/guide.md#export-diagnostics) before sharing. Keep raw traces, personal names, Bluetooth addresses and profile files private.

[User guide](docs/guide.md) · [Build and test](docs/build.md) · [Installer details](installer/README.md) · [Tracing and hardware results](docs/tracing.md)

## License

CodecGuard is released under the [MIT license](LICENSE). Copyright © 2026 Raudwin.

## Credits

CodecGuard’s Windows Core Audio integration adapts code from [Bluetooth Audio Switch](https://github.com/chrispoulter/bluetooth-audio-switch) by Chris Poulter. Its [MIT license and copyright notice](src/CodecGuard.Tray/BluetoothAudioSwitch.LICENSE.txt) are included with the app.
