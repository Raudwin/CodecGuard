# Testing experimental Bluetooth codecs

[Experimental 2](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-experimental.2) adds aptX, aptX HD, aptX LL, aptX Adaptive and LDAC. **These targets are provided as-is.** I don’t have a device that negotiates them, so I’ve only tested them in simulation.

Windows still chooses the codec. The menu lists every target, even ones your PC or headphones can’t use. For SBC and AAC, choose the [regular beta](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-beta.15).

## Run a test

1. Exit CodecGuard from the tray. Follow the [experimental release instructions](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-experimental.2) to verify and install the download. It replaces the regular build.
2. Start in **Monitor only**. Pause playback, reconnect your headphones and check **Activity**. Even **Codec unknown** is a useful result.
3. To test a retry, choose a supported codec under **Devices**, set **Maximum attempts** to 1 and enable **Automatic recovery** for that headset. Avoid calls and keep playback paused. Sound may switch to speakers.
4. If Windows chooses a different recognized codec on the next connection, check **Activity** for the retry and final result. Use **Cancel retry** to stop. If the headphones stay offline, reconnect them in Windows Bluetooth settings.

[Share your result](https://github.com/Raudwin/CodecGuard/issues/new?template=compatibility.yml) with the original codec, the one you wanted and the one you got. [Review diagnostics](guide.md#export-diagnostics) before sharing. Keep raw traces, addresses, names and profiles private.

## Switch back

Choose **Monitor only** and undo any timing changes. Exit the tray and run the [regular beta installer](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-beta.15). You can leave your headphones paired.

Both builds share timing and startup settings. Each remembers its own headset preferences, **including any automatic recovery you previously enabled**. Check **Devices** after switching.

<details>
<summary>Technical reference for identifying codecs in Windows events</summary>

| Target | Vendor ID | Codec ID | Hardware considerations |
|---|---|---|---|
| aptX | 004F | 0001 | Classic aptX on a compatible Windows setup |
| aptX HD | 00D7 | 0024 | Requires a stack that already negotiates HD |
| aptX LL | 000A or 00D7 | 0002 | Low Latency requires compatible equipment |
| aptX Adaptive | 00D7 | 00AD | On Windows 11 24H2 and later, Microsoft lists select compatible Qualcomm radios. This ID does not verify lossless mode. |
| LDAC | 012D | 00AA | Requires a stack that already negotiates LDAC |

IDs are hexadecimal. All rows require standard codec ID FF and matching vendor fields in the Windows event. An external transmitter that presents only a USB sound card or a third-party driver that bypasses Windows tracing may hide the codec entirely.

See [Microsoft's Windows codec table](https://learn.microsoft.com/en-us/windows-hardware/drivers/bluetooth/bluetooth-classic-audio) for operating system support. The mapping uses [Android's Bluetooth constants](https://android.googlesource.com/platform/packages/modules/Bluetooth/+/refs/heads/main/system/stack/include/a2dp_constants.h), [Windows A2DP event examples](https://helgeklein.com/blog/how-to-check-which-bluetooth-a2dp-audio-codec-is-used-on-windows/) and the [Adaptive identifier table](https://seiyafunaokajp.github.io/BlueCaster/usage.html).

</details>
