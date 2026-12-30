using CodecGuard.Core;
using CodecGuard.Tray;

internal static class RecoveryTests
{
    internal static void Run(Action<bool, string> check)
    {
        int drops = 0, reconnects = 0;
        ulong lastDevice = 0;
        string message = "";
        bool deny = false, failRestore = false, capturing = false, captureError = false;
        bool permissionDenied = false, eligible = true;
        RecoveryEvent kind = default;
        int? error = null;
        RecoveryEngine Create()
        {
            drops = reconnects = 0;
            deny = failRestore = capturing = captureError = permissionDenied = false;
            eligible = true;
            message = "";
            return new RecoveryEngine(id =>
            {
                if (deny) throw new InvalidOperationException("Microphone busy");
                drops++;
                lastDevice = id;
                return () =>
                {
                    reconnects++;
                    if (permissionDenied) throw new UnauthorizedAccessException();
                    if (failRestore) throw new IOException();
                };
            }, (_, status, text, code) => { kind = status; message = text; error = code; },
                () => captureError ? throw new IOException() : capturing ? "A microphone is in use" : null,
                id => eligible && id == lastDevice);
        }

        var engine = Create();
        int successes = 0;
        engine.Recovered += _ => successes++;
        DateTimeOffset At(int second) => DateTimeOffset.UnixEpoch.AddSeconds(second);
        void Feed(int second, Codec actual = Codec.Sbc, ulong id = 1, Codec target = Codec.Aac, int delay = 0)
            => engine.Observe(new(id, actual, 48000, At(second)), target, At(second + delay));
        void Tick(int second) => engine.Tick(At(second));

        Feed(0, Codec.Unknown);
        Feed(1, delay: 11);
        Feed(13, target: Codec.Unknown);
        Feed(14, Codec.Aac);
        Tick(20);
        check(!engine.Pending && drops == 0, "no recovery for stale, unknown, passive or preferred codecs");

        Feed(21);
        Feed(22);
        Feed(23, id: 2);
        Tick(24);
        check(engine.Active == 1 && drops == 0, "other devices and duplicates cannot bypass grace period");
        Tick(25);
        engine.Offline(1);
        Tick(29);
        check(lastDevice == 1 && drops == 1 && reconnects == 0, "only the targeted device disconnects");
        Tick(30);
        Feed(29, Codec.Aac, delay: 2);
        check(engine.Pending && reconnects == 1, "old confirmation cannot verify a new reconnect");
        check(successes == 0, "ordinary, stale and unrelated connections never request auto-exit");
        Feed(33, Codec.Aac);
        Feed(34, Codec.Aac);
        check(successes == 1, "verified reconnect signals auto-exit exactly once");
        check(kind == RecoveryEvent.Verified, "verified recovery emits its diagnostic category");
        check(!engine.Pending && message.Contains("verified"), "fresh preferred codec verifies success");

        engine = Create();
        Feed(0);
        Feed(2, Codec.Aac);
        Tick(4);
        check(!engine.Pending && drops == 0, "spontaneous improvement aborts retry");
        Feed(5);
        engine.Offline(1);
        Tick(9);
        check(!engine.Pending && drops == 0, "manual disconnect before the retry cancels it");

        engine = Create();
        Feed(0);
        Tick(4);
        Tick(9);
        Feed(10);
        Tick(14);
        Tick(19);
        Feed(20);
        Feed(40);
        Tick(44);
        check(drops == 2 && reconnects == 2 && !engine.Pending && message.Contains("cooldown"),
            "two attempts maximum and cooldown");
        Feed(50, Codec.Aac, id: 2, target: Codec.Sbc);
        Tick(54);
        check(lastDevice == 2 && drops == 3, "cooldown independent for opposite preference");
        engine.Cancel("Exit");
        engine.Cancel("Exit");
        Tick(62);
        check(!engine.Pending && reconnects == 3, "exit requests restoration exactly once");
        Feed(200);
        check(engine.Pending, "cooldown expires");

        engine = Create();
        Feed(0);
        Tick(4);
        Tick(9);
        Tick(31);
        check(kind == RecoveryEvent.ConfirmationTimeout, "missing confirmation has a distinct diagnostic category");
        check(!engine.Pending && message.Contains("confirmation") && reconnects == 1, "missing confirmation stops retries");

        // Replay the observed WF-C500 delivery lag using event time and processing time separately.
        engine = Create();
        int lateSuccesses = 0;
        engine.Recovered += _ => lateSuccesses++;
        Feed(0, delay: 25);
        Tick(29);
        check(!engine.Pending && drops == 0, "a fallback delivered 25 seconds late cannot start recovery");
        Feed(30);
        Tick(34);
        Tick(39);
        // The confirmation was generated in time, but the UI processes it before an overdue timer tick.
        Feed(41, Codec.Aac, delay: 25);
        Tick(66);
        check(kind == RecoveryEvent.ConfirmationTimeout && lateSuccesses == 0 && !engine.Pending &&
            drops == 1 && reconnects == 1, "a 25-second-old AAC event cannot verify recovery or cause another disconnect");

        engine = Create();
        var verified = new List<ulong>();
        engine.Recovered += verified.Add;
        Feed(0);
        Tick(4);
        Tick(9);
        Feed(10, Codec.Aac, id: 2);
        check(engine.Active == 1 && verified.Count == 0,
            "a second headset negotiating the target codec cannot confirm the first reconnect");
        Feed(11, Codec.Aac, id: 2, target: Codec.Sbc);
        engine.Offline(2);
        check(kind == RecoveryEvent.Skipped && engine.Active == 1 && drops == 1 && reconnects == 1,
            "another headset's fallback and disconnect cannot take over an active reconnect");
        Feed(12, Codec.Aac);
        Tick(40);
        check(verified.SequenceEqual([1UL]) && !engine.Pending && drops == 1 && reconnects == 1,
            "only the original headset verifies and the skipped fallback is never replayed");

        engine = Create();
        Feed(0);
        Tick(4);
        Feed(6, Codec.Unknown);
        check(!engine.Pending && reconnects == 1, "unknown codec during disconnect restores audio");
        engine = Create();
        Feed(0);
        Tick(4);
        engine.Cancel("Preference changed");
        Tick(10);
        check(drops == 1 && reconnects == 1 && !engine.Pending, "cancel mid-retry restores audio");

        // WF-C500: cancel after disconnect, then Windows restores AAC instead of the requested SBC.
        engine = Create();
        engine.Configure(new Preferences(Attempts: 1, ReconnectSeconds: 15));
        Feed(0, Codec.Aac, target: Codec.Sbc);
        Tick(4);
        engine.Cancel("Recovery canceled", At(10));
        Feed(10, Codec.Aac, target: Codec.Sbc, delay: 2);
        Tick(16);
        check(!engine.Pending && drops == 1 && reconnects == 1,
            "restoring AAC after cancellation cannot immediately disconnect the earbuds again");
        Feed(17, Codec.Aac, target: Codec.Sbc);
        check(!engine.Pending, "duplicate restored fallbacks remain suppressed");
        Feed(18, id: 2);
        check(engine.Active == 2, "cancellation leaves another headset eligible");
        engine.Cancel("Recovery canceled", At(19));
        Feed(31, Codec.Aac, target: Codec.Sbc, delay: 2);
        check(!engine.Pending, "a queued event from the canceled reconnect cannot restart it after expiry");
        Feed(34, Codec.Aac, target: Codec.Sbc);
        check(engine.Active == 1, "a fresh fallback after the confirmation window remains eligible");

        engine = Create();
        Feed(0);
        Tick(4);
        Tick(9);
        engine.Cancel("Recovery canceled", At(10));
        Feed(11);
        check(!engine.Pending && reconnects == 1, "cancel during verification suppresses the returning fallback");
        engine.RequestRetry(1, Codec.Aac, At(12));
        Tick(16);
        Tick(21);
        Feed(22, Codec.Aac);
        check(kind == RecoveryEvent.Verified && drops == 2 && reconnects == 2,
            "an explicit retry after cancellation can still verify normally");

        engine = Create();
        Feed(0);
        Tick(25);
        check(!engine.Pending && drops == 0, "delayed timer cannot disconnect after sleep");
        engine = Create();
        capturing = true;
        Feed(0);
        capturing = false;
        Tick(4);
        check(!engine.Pending && drops == 0 && message.Contains("microphone"),
            "a call at negotiation blocks a retry even if it ends during grace");
        captureError = true;
        Feed(6);
        Tick(10);
        check(!engine.Pending && drops == 0 && message.Contains("Cannot verify"),
            "uncertain capture status leaves audio alone");
        engine = Create();
        Feed(0);
        Tick(4);
        Tick(9);
        capturing = true;
        Feed(10);
        Tick(14);
        check(!engine.Pending && drops == 1 && reconnects == 1 && message.Contains("microphone"),
            "call between attempts prevents the second disconnect");
        engine = Create();
        Feed(0);
        deny = true;
        Tick(4);
        check(!engine.Pending && drops == 0 && message.Contains("Microphone"), "failed preflight leaves audio alone");
        // Capture can drop out during Bluetooth negotiation and resume before the final check.
        deny = false;
        Feed(183);
        check(!engine.Pending && message.Contains("cooldown"), "mic block suppresses fallbacks during cooldown");
        Tick(184);
        check(!engine.Pending && drops == 0 && reconnects == 0,
            "ending capture and cooldown cannot revive a blocked disconnect");
        Feed(185);
        Tick(189);
        Tick(194);
        Feed(196, Codec.Aac);
        check(!engine.Pending && drops == 1 && reconnects == 1 && message.Contains("verified"),
            "a fresh fallback after microphone cooldown can recover normally");
        void RejectFirst(int limit = 2)
        {
            engine = Create();
            engine.Configure(new Preferences(Attempts: limit));
            Feed(0);
            Tick(4);
            failRestore = true;
            Tick(9);
        }

        RejectFirst();
        check(engine.Pending && kind == RecoveryEvent.ReconnectRetryScheduled && error == new IOException().HResult,
            "transient rejection reports an intermediate error and holds the radio");
        Tick(13);
        check(drops == 1 && reconnects == 1, "reconnect-only retry respects the reconnect delay");
        Tick(14);
        Tick(40);
        check(kind == RecoveryEvent.ReconnectFailed && error == new IOException().HResult &&
            reconnects == 2 && drops == 1 && !engine.Pending, "failed restoration stops without another disconnect");
        check(engine.CooldownUntil(1, At(40)) == At(194) && engine.CooldownUntil(2, At(40)) == null &&
            engine.CooldownUntil(1, At(194)) == null, "terminal failure pauses only its own device until expiry");

        int restored = 0;
        RejectFirst();
        engine.Recovered += _ => restored++;
        engine.Offline(1);
        Feed(10, Codec.Sbc, id: 2);
        Feed(9, Codec.Aac, delay: 2);
        failRestore = false;
        Tick(14);
        check(engine.Pending && kind == RecoveryEvent.ReconnectRequested && lastDevice == 1 &&
            drops == 1 && reconnects == 2, "second request restores the original endpoint without disconnecting again");
        Feed(13, Codec.Aac, delay: 2);
        check(restored == 0 && engine.Pending, "sample predating second request cannot verify it");
        Feed(16, Codec.Aac);
        check(restored == 1 && kind == RecoveryEvent.Verified && !engine.Pending,
            "fresh preferred codec verifies the second request once");

        RejectFirst();
        failRestore = false;
        Tick(14);
        Feed(15);
        Tick(21);
        check(kind == RecoveryEvent.RetryLimit && drops == 1 && reconnects == 2 && !engine.Pending,
            "a reconnect-only retry consumes the remaining attempt");
        RejectFirst(5);
        Tick(14);
        Tick(19);
        check(!engine.Pending && drops == 1 && reconnects == 2, "high attempt limits cannot loop on rejection");
        RejectFirst(1);
        Tick(14);
        check(!engine.Pending && reconnects == 1, "single-attempt profile never repeats a rejected request");

        engine = Create();
        Feed(0);
        Tick(4);
        permissionDenied = true;
        Tick(9);
        Tick(14);
        check(!engine.Pending && reconnects == 1 && kind == RecoveryEvent.ReconnectFailed,
            "access denied never retries automatically");
        RejectFirst();
        capturing = true;
        Tick(14);
        check(!engine.Pending && reconnects == 1 && kind == RecoveryEvent.ReconnectFailed,
            "microphone protection covers the extra reconnect");
        RejectFirst();
        eligible = false;
        Tick(14);
        check(!engine.Pending && reconnects == 1, "lost eligibility suppresses delayed reconnect");
        RejectFirst();
        Tick(40);
        check(!engine.Pending && reconnects == 1, "expired delayed reconnect is discarded");
        RejectFirst();
        engine.Cancel("Monitoring stopped", At(10));
        Tick(14);
        check(!engine.Pending && reconnects == 1 && engine.CooldownUntil(1, At(12)) == At(190),
            "cancel after rejection never sends a delayed request");
        RejectFirst();
        engine.Recovered += _ => restored++;
        Feed(11, Codec.Aac);
        Tick(14);
        check(!engine.Pending && reconnects == 1 && restored == 1 && kind == RecoveryEvent.Canceled,
            "spontaneous return suppresses the extra command and cannot trigger auto-exit");
        RejectFirst();
        Feed(11);
        Tick(14);
        Feed(16);
        check(!engine.Pending && reconnects == 1 && drops == 1 && kind == RecoveryEvent.Cooldown,
            "spontaneous fallback during backoff cannot start another disconnect");
        RejectFirst();
        failRestore = false;
        Tick(14);
        Tick(36);
        check(kind == RecoveryEvent.ConfirmationTimeout && !engine.Pending && reconnects == 2,
            "a second accepted request gets a full confirmation window without a third command");

        engine = Create();
        engine.Recovered += _ => successes++;
        Feed(0);
        Tick(4);
        failRestore = true;
        engine.Cancel("Computer suspending");
        Tick(10);
        check(!engine.Pending && reconnects == 1 && message.Contains("Reconnect failed") && successes == 1,
            "suspend reports restoration failure once and never triggers auto-exit");
        engine = Create();
        engine.Recovered += _ => successes++;
        engine.Configure(new Preferences(true, true, 1, 2, 3, 1));
        Feed(0);
        Tick(2);
        Tick(5);
        Feed(6);
        check(drops == 1 && reconnects == 1 && !engine.Pending && successes == 1, "custom timing and one attempt, no exit on failure");
        Feed(65);
        check(!engine.Pending, "custom cooldown still active");
        Feed(66);
        check(engine.Pending, "custom cooldown expires");
        Feed(67, Codec.Aac);
        check(!engine.Pending && successes == 1, "improvement without a retry does not exit");

        engine = Create();
        engine.Configure(new Preferences(Attempts: 4, GraceSeconds: 7, ReconnectSeconds: 6, CooldownMinutes: 17));
        int manualSuccesses = 0;
        engine.Recovered += _ => manualSuccesses++;
        engine.RequestRetry(0, Codec.Aac, At(0));
        engine.RequestRetry(1, Codec.Unknown, At(0));
        check(!engine.Pending, "manual retry needs a valid address and explicit codec");
        capturing = true;
        engine.RequestRetry(1, Codec.Aac, At(0));
        check(!engine.Pending && message.Contains("microphone"), "manual retry respects microphone use");
        capturing = false;
        engine.RequestRetry(1, Codec.Aac, At(1));
        engine.RequestRetry(2, Codec.Aac, At(4));
        Tick(7);
        check(engine.Active == 1 && drops == 0, "manual request starts without an event and respects grace and exclusivity");
        Tick(8);
        Tick(13);
        check(drops == 1 && reconnects == 0, "manual retry uses the configured reconnect delay");
        Tick(14);
        Feed(13, Codec.Aac, delay: 2);
        check(engine.Pending && reconnects == 1 && manualSuccesses == 0, "old event cannot confirm a manual reconnect");
        Feed(16, Codec.Aac);
        check(!engine.Pending && manualSuccesses == 1, "manual reconnect requires fresh confirmation");
        engine.RequestRetry(1, Codec.Sbc, At(20));
        engine.Cancel("User canceled");
        Tick(27);
        check(drops == 1 && !engine.Pending, "manual retry is cancelable before disconnection");
        engine.RequestRetry(1, Codec.Sbc, At(30));
        Tick(37);
        Tick(43);
        Tick(65);
        engine.RequestRetry(1, Codec.Sbc, At(66));
        check(!engine.Pending && message.Contains("cooldown"), "manual request cannot bypass cooldown");

        const string filter = @"{2}.\\?\bthenum#{0000110b-0000-1000-8000-00805f9b34fb}_localmfg&0000#8&abc&0&001122334455_c00000000#test";
        check(WindowsAudio.Matches(filter, 0x001122334455) && !WindowsAudio.Matches(filter, 0x001122334456) &&
            !WindowsAudio.Matches(filter.Replace("110b", "111e"), 0x001122334455), "reject another address and hands-free profile");
    }
}
