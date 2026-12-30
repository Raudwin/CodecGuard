# First-run onboarding plan

**Status** · Proposed for the next milestone. The current build opens the dashboard directly.

## Goal

Help someone recognize the codec Windows selected, decide whether to retry a fallback, and find CodecGuard again in the tray. A user who only wants monitoring should finish without changing a preference or interrupting audio.

## When it appears

Show a compact, dismissible guide in the dashboard on the first interactive launch of a fresh installation. Keep silent sign-in, helper restarts, demos and existing profiles out of the flow. Offer **Skip** at every step and **Settings → Quick start** for later review. Save a versioned completion or dismissal flag locally. Include the flag in the uninstall preference-removal option. Do not collect telemetry.

## Steps

1. **Find your headphones**. Highlight a connected device, with a choice if several are paired. Show the Windows name and connection state. If none are available, offer **Refresh** and **Open Bluetooth settings**. Keep the rest of the app available. Never disconnect a device to discover its codec.
2. **Read the codec**. Point to the dashboard's last observed codec and timestamp. Explain that an already-connected headset can show “Codec unknown” until Windows negotiates again. If tracing is offline, show its status and offer a retry. Avoid implying that a device supports AAC based on its name.
3. **Choose how to monitor**. Default to **Monitor only**. Explain that a preferred codec alone previews future retries. Offer per-device automatic recovery through the existing confirmation dialog. Keep the audio interruption, possible speaker playback and microphone limitations visible. Declining must leave recovery off.
4. **Try it when ready**. If the user opted in and the connected device needs a retry, point to **Reconnect for AAC** or **Reconnect for SBC**. Explain cancellation and show the actual result in Activity. Never press the button automatically. If already preferred, show the observation and skip the retry. Finish with the tray icon, how to exit and the existing startup choice.

## Acceptance checks

- A fresh install with no paired devices can skip, close, reopen and replay the guide. An upgrade retains profiles, theme, desktop shortcut and startup choices.
- Sign-in with **--tray** never opens a window. An interactive launch can resume an unfinished guide.
- Monitor-only, declined consent, helper outage, headset removal, microphone protection and cooldown cannot silently initiate a disconnect.
- Keyboard navigation, screen reader labels, both themes, 100–200% scaling and the smallest supported window all work. Essential instructions do not depend on hover.
- Test the full flow in simulation and verify a single opt-in reconnect on physical hardware with permission. Record whether a fresh event verified the codec.
