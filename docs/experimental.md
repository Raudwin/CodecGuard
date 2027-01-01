# Testing experimental Bluetooth codecs

**Experimental 2 is provided as-is.** All five extra targets have been exercised with simulated events. None has been verified on compatible headphones. Choose [the regular beta](https://github.com/Raudwin/CodecGuard/releases/tag/v0.1.0-beta.15) for SBC and AAC.

## What a target does

CodecGuard looks for a successful Bluetooth Classic A2DP negotiation from Windows. An exact codec match after a reconnect verifies the result. A different recognized codec can trigger a bounded retry if you enabled automatic recovery. Unknown or incomplete codec identifiers never start automatic recovery.

The menu shows possible targets, not a list of codecs supported by your PC. CodecGuard requests a reconnect and leaves codec selection to Windows. It supplies no encoder, driver, registry change or codec-priority override. LE Audio, LC3 and hands-free audio are outside this test.

| Target | Vendor ID | Codec ID | Hardware considerations |
|---|---|---|---|
| aptX | 004F | 0001 | Classic aptX on a compatible Windows setup |
| aptX HD | 00D7 | 0024 | Requires a stack that already negotiates HD |
| aptX LL | 000A or 00D7 | 0002 | Low Latency requires compatible equipment |
| aptX Adaptive | 00D7 | 00AD | On Windows 11 24H2 and later, Microsoft lists select compatible Qualcomm radios. This ID does not verify lossless mode. |
| LDAC | 012D | 00AA | Requires a stack that already negotiates LDAC |

IDs are hexadecimal. All rows require standard codec ID FF and matching vendor fields in the Windows event. An external transmitter that presents only a USB sound card or a third-party driver that bypasses Windows tracing may hide the codec entirely.

See [Microsoft's Windows codec table](https://learn.microsoft.com/en-us/windows-hardware/drivers/bluetooth/bluetooth-classic-audio) for operating system support. The mapping uses [Android's Bluetooth constants](https://android.googlesource.com/platform/packages/modules/Bluetooth/+/refs/heads/main/system/stack/include/a2dp_constants.h), [Windows A2DP event examples](https://helgeklein.com/blog/how-to-check-which-bluetooth-a2dp-audio-codec-is-used-on-windows/) and the [Adaptive identifier table](https://seiyafunaokajp.github.io/BlueCaster/usage.html).

## Run a test

1. Exit CodecGuard from the tray. Check the SHA-256 digest of **CodecGuard-0.1.0-experimental.2-win-x64.exe** against its release checksum. Run the unsigned installer on Windows 11 x64 with the .NET 10 Desktop Runtime. Confirm the experimental version in **About**.
2. Start in **Monitor only**. Check **Settings** for active monitoring. Reconnect once and check **Activity**. If the codec is unknown, record that result. A codec observed on another platform does not establish support on this Windows PC.
3. Choose a supported target in **Devices**. This only previews retries. For a live test, pause playback, end calls, set **Maximum attempts** to 1 and explicitly enable recovery for this device. Audio may switch to speakers. Do not test during a call.
4. If a different recognized codec appears, observe the retry. Record the initial codec, the requested target and the final codec separately. If needed, use **Cancel retry**. If the headset stays offline, reconnect manually in Windows Bluetooth settings.
5. Set **Monitor only** again and restore your normal timing settings. [Report the result](https://github.com/Raudwin/CodecGuard/issues/new?template=compatibility.yml), including unchanged codecs, missing events and failed attempts.

## Switch back

The two installers replace each other. They share startup, global timing, appearance and Quick start progress. Device preferences and consent live in separate files under `%LOCALAPPDATA%\CodecGuard`. The regular beta uses `profiles.json` and Experimental uses `profiles.experimental.json`. Returning to either build reactivates that build's saved choices, including previously enabled recovery. Disable recovery before switching if that is undesirable.

Exit the tray, run the regular installer and verify the version and device preferences. No uninstall or re-pairing is required. If you uninstall and choose to remove saved preferences, both profile files are removed.

## Share a report

Open **About → Diagnostics**. Review the preview before saving. Adapter model, driver versions and event intervals may be distinctive. Omit anything sensitive. Never attach raw ETL files, device addresses, profile files, personal device names or full desktop screenshots. CodecGuard does not upload reports.
