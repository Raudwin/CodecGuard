using CodecGuard.Core;
using CodecGuard.Tray;

internal static class MicrophoneTests
{
    internal static void Run(Action<bool, string> check)
    {
        var guard = new MicrophoneGuard();
        check(guard.BlockReason(false, 0) == null, "no startup microphone penalty");
        check(guard.BlockReason(true, 1000)?.Contains("in use") == true, "active mic blocks immediately");
        check(guard.BlockReason(false, 15999)?.Contains("15 seconds") == true,
            "mic buffer protects the last millisecond");
        check(guard.BlockReason(false, 16000) == null, "idle checks do not extend the 15 second buffer");
        guard.Record(18000);
        guard.Record(28000);
        guard.Record(19000);
        check(guard.BlockReason(false, 42000) != null && guard.BlockReason(false, 43000) == null,
            "new capture extends protection and delayed events cannot shorten it");

        var history = new MicrophoneGuard();
        int expired = 0;
        var session = new CaptureWatcher.Session(history, () => expired++);
        session.InitialState(0);
        session.OnStateChanged(0);
        check(history.BlockReason(false) == null, "inactive capture sessions are ignored");
        session.OnStateChanged(1);
        session.OnStateChanged(0);
        check(history.BlockReason(false) != null, "capture notifications remember a completed mic session");
        session.OnStateChanged(2);
        check(expired == 1, "expired sessions are retired");
        var longCall = new MicrophoneGuard();
        long tick = 0;
        var active = new CaptureWatcher.Session(longCall, () => { }, () => tick);
        active.InitialState(1);
        tick = 60_000;
        active.OnSessionDisconnected(0);
        check(longCall.BlockReason(false, 74_999) != null && longCall.BlockReason(false, 75_000) == null,
            "a long call protects the full 15 seconds after device disconnection");

        int disconnects = 0;
        long ms = 100_000;
        string status = "";
        var engine = new RecoveryEngine(_ => { disconnects++; return () => { }; },
            (_, text) => status = text, () => guard.BlockReason(false, ms));
        void Fallback()
        {
            var now = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            engine.Observe(new(1, Codec.Sbc, 44100, now), Codec.Aac, now);
        }
        guard.Record(ms - 9000);
        Fallback();
        check(!engine.Pending && status.Contains("15 seconds"), "fresh fallback during a mic gap is skipped");
        engine.Tick(DateTimeOffset.FromUnixTimeMilliseconds(ms + 6000));
        check(!engine.Pending && disconnects == 0, "expiry alone cannot trigger a reconnect");
        ms += 6001;
        Fallback();
        check(engine.Pending, "fresh fallback can recover after buffer expires");
    }
}
