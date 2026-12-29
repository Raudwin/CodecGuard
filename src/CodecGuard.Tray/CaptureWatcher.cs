using BluetoothAudioSwitch.Interop;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace CodecGuard.Tray;

// Core Audio requires session registration on an MTA. Serialize registration
// and cleanup on the thread pool, never inside a Core Audio callback.
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class CaptureWatcher : IMMNotificationClient, IDisposable
{
    private readonly MicrophoneGuard guard;
    private readonly Channel<Action> work = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Dictionary<string, Input> inputs = [];
    private WindowsAudio? audio;
    private int refreshPending;
    private readonly System.Threading.Timer retry;
    private int retrySeconds = 1;
    private bool retryPending;
    internal Task Completion { get; }
    internal volatile bool Ready;
    internal Exception? Error { get; private set; }

    internal CaptureWatcher(MicrophoneGuard guard)
    {
        this.guard = guard;
        retry = new System.Threading.Timer(_ => work.Writer.TryWrite(() =>
        {
            retryPending = false;
            Refresh();
        }));
        Completion = Task.Run(Run);
    }

    private async Task Run()
    {
        try
        {
            audio = new WindowsAudio();
            audio.Devices.RegisterEndpointNotificationCallback(this);
            Refresh();
            await foreach (var action in work.Reader.ReadAllAsync())
            {
                try { action(); }
                catch (COMException ex) when (Invalidated(ex)) { ScheduleRefresh(); }
            }
        }
        catch (Exception ex)
        {
            Error = ex;
            // Keep both synchronous preflight checks even if registration fails.
            work.Writer.TryComplete();
        }
        finally
        {
            retry.Dispose();
            Ready = false;
            if (audio != null)
                TryRemove(() => audio.Devices.UnregisterEndpointNotificationCallback(this));
            foreach (var input in inputs.Values) input.Dispose();
            inputs.Clear();
        }
    }

    private static void TryRemove(Action remove)
    {
        try { remove(); }
        catch (COMException) { } // Device or Windows audio service already gone.
    }

    // A Bluetooth profile change can invalidate a capture endpoint between
    // enumeration and registration. Keep the other inputs subscribed.
    private static bool Invalidated(COMException ex) =>
        ex.HResult == unchecked((int)0x88890004); // AUDCLNT_E_DEVICE_INVALIDATED

    private void ScheduleRefresh()
    {
        if (retryPending) return;
        retryPending = true;
        retry.Change(retrySeconds * 1000, Timeout.Infinite);
        retrySeconds = Math.Min(300, retrySeconds * 2);
    }

    private void Drop(string id)
    {
        if (inputs.Remove(id, out var input)) input.Dispose();
    }

    private void Refresh()
    {
        if (Interlocked.Exchange(ref refreshPending, 1) != 0) return;
        work.Writer.TryWrite(() =>
        {
            Interlocked.Exchange(ref refreshPending, 0);
            var active = new HashSet<string>();
            foreach (var device in audio!.Active(EDataFlow.Capture))
            {
                device.GetId(out string id);
                active.Add(id);
                if (inputs.ContainsKey(id)) continue;
                try
                {
                    var iid = typeof(IAudioSessionManager2).GUID;
                    device.Activate(ref iid, ComIds.ClsCtxAll, IntPtr.Zero, out var manager);
                    var input = new Input(this, id, (IAudioSessionManager2)manager);
                    inputs.Add(id, input);
                    input.Start();
                }
                catch (COMException ex) when (Invalidated(ex))
                {
                    Drop(id);
                    ScheduleRefresh();
                }
            }
            foreach (string id in inputs.Keys.Except(active).ToArray()) Drop(id);
            if (!retryPending) retrySeconds = 1;
            Ready = true;
        });
    }

    public void OnDeviceStateChanged(IntPtr id, DeviceState state) => Refresh();
    public void OnDeviceAdded(IntPtr id) => Refresh();
    public void OnDeviceRemoved(IntPtr id) => Refresh();
    public void OnDefaultDeviceChanged(EDataFlow flow, int role, IntPtr id) { }
    public void OnPropertyValueChanged(IntPtr id, PropertyKey key) { }
    public void Dispose() => work.Writer.TryComplete();

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Input(CaptureWatcher owner, string id, IAudioSessionManager2 manager)
        : IAudioSessionNotification, IDisposable
    {
        private readonly Dictionary<IAudioSessionControl, Session> sessions = [];
        private bool disposed;

        internal void Start()
        {
            manager.RegisterSessionNotification(this);
            manager.GetSessionEnumerator(out var list);
            list.GetCount(out int count); // Also enables new-session callbacks.
            for (int i = 0; i < count; i++)
            {
                list.GetSession(i, out var session);
                Add(session);
            }
        }

        public void OnSessionCreated(IAudioSessionControl session) =>
            owner.work.Writer.TryWrite(() =>
            {
                if (disposed) return;
                try { Add(session); }
                catch (COMException ex) when (Invalidated(ex))
                {
                    owner.Drop(id);
                    owner.ScheduleRefresh();
                }
            });

        private void Add(IAudioSessionControl session)
        {
            if (disposed || sessions.ContainsKey(session)) return;
            var listener = new Session(owner.guard, () =>
                owner.work.Writer.TryWrite(() => Remove(session)));
            sessions.Add(session, listener);
            session.RegisterAudioSessionNotification(listener);
            session.GetState(out int state);
            listener.InitialState(state);
        }

        private void Remove(IAudioSessionControl session)
        {
            if (!sessions.Remove(session, out var listener)) return;
            listener.Stop();
            TryRemove(() => session.UnregisterAudioSessionNotification(listener));
        }

        public void Dispose()
        {
            disposed = true;
            TryRemove(() => manager.UnregisterSessionNotification(this));
            foreach (var session in sessions.Keys.ToArray()) Remove(session);
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    internal sealed class Session(MicrophoneGuard guard, Action expired, Func<long>? clock = null) : IAudioSessionEvents
    {
        private int current = -1;
        internal void InitialState(int state)
        {
            if (Interlocked.CompareExchange(ref current, state, -1) == -1)
                Changed(-1, state);
        }

        public void OnStateChanged(int state) => Changed(Interlocked.Exchange(ref current, state), state);

        private void Changed(int previous, int state)
        {
            // Active = 1. Inactive notifications on a never-used input are not mic use.
            if (state == 1 || previous == 1) guard.Record(clock?.Invoke() ?? Environment.TickCount64);
            if (state == 2) expired();
        }

        internal void Stop()
        {
            if (Interlocked.Exchange(ref current, 2) == 1) guard.Record(clock?.Invoke() ?? Environment.TickCount64);
        }

        public void OnSessionDisconnected(int reason) => OnStateChanged(2);
        public void OnDisplayNameChanged(IntPtr name, IntPtr context) { }
        public void OnIconPathChanged(IntPtr path, IntPtr context) { }
        public void OnSimpleVolumeChanged(float volume, int muted, IntPtr context) { }
        public void OnChannelVolumeChanged(uint count, IntPtr volumes, uint channel, IntPtr context) { }
        public void OnGroupingParamChanged(IntPtr group, IntPtr context) { }
    }
}
