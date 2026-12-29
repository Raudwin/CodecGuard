using BluetoothAudioSwitch.Interop;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CodecGuard.Tray;

// A short-lived Core Audio lookup. Never target a default device or match by name.
internal sealed class WindowsAudio
{
    internal readonly IMMDeviceEnumerator Devices = (IMMDeviceEnumerator)Activator.CreateInstance(
        Type.GetTypeFromCLSID(ComIds.MMDeviceEnumeratorClsid, true)!)!;

    internal static bool LegacyRunning()
    {
        var processes = Process.GetProcessesByName("Q20iGuard");
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    internal IEnumerable<IMMDevice> Active(EDataFlow flow)
    {
        Devices.EnumAudioEndpoints(flow, DeviceState.Active, out var set);
        set.GetCount(out uint count);
        for (uint i = 0; i < count; i++)
        {
            set.Item(i, out var device);
            yield return device;
        }
    }

    // A conservative proxy for a call: skip if any active capture session exists.
    // COM failures propagate to the recovery engine, which cancels the attempt.
    public bool CaptureActive()
    {
        foreach (var input in Active(EDataFlow.Capture))
        {
            Guid iid = typeof(IAudioSessionManager2).GUID;
            input.Activate(ref iid, ComIds.ClsCtxAll, IntPtr.Zero, out var manager);
            ((IAudioSessionManager2)manager).GetSessionEnumerator(out var sessions);
            sessions.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                sessions.GetSession(i, out var session);
                session.GetState(out int state);
                if (state == 1) return true;
            }
        }
        return false;
    }

    private static Guid? Container(IMMDevice device)
    {
        device.OpenPropertyStore(ComIds.StgmRead, out var properties);
        var key = PropertyKeys.DeviceContainerId;
        properties.GetValue(ref key, out var value);
        try { return value.AsGuid(); }
        finally { NativeMethods.PropVariantClear(ref value); }
    }

    private static string Filter(IMMDevice device)
    {
        Guid iid = ComIds.DeviceTopologyIid;
        device.Activate(ref iid, ComIds.ClsCtxAll, IntPtr.Zero, out var topology);
        ((IDeviceTopology)topology).GetConnector(0, out var connector);
        connector.GetDeviceIdConnectedTo(out var filter);
        return filter;
    }

    internal static bool Matches(string filter, ulong address) =>
        address is > 0 and <= 0xFFFFFFFFFFFF &&
        filter.Contains(@"\\?\bthenum#{0000110b-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase) &&
        filter.Contains($"&{address:X12}_", StringComparison.OrdinalIgnoreCase);

    internal string Resolve(ulong address, Guid container)
    {
        if (container == Guid.Empty) throw new InvalidOperationException("Missing Bluetooth container.");
        var matches = Active(EDataFlow.Render).Where(d => Container(d) == container)
            .Select(Filter).Where(f => Matches(f, address)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("No unique active A2DP endpoint.");
        return matches[0];
    }

    private IKsControl Control(string filter)
    {
        Devices.GetDevice(filter, out var audio);
        var iid = ComIds.KsControlIid;
        audio.Activate(ref iid, ComIds.ClsCtxAll, IntPtr.Zero, out var control);
        return (IKsControl)control;
    }

    internal void Probe(ulong address, Guid container) => Control(Resolve(address, container));

    private void Request(string filter, uint action)
    {
        var request = new KsProperty
        {
            Set = KsBluetoothAudio.PropertySet,
            Id = action,
            Flags = KsBluetoothAudio.KsPropertyTypeGet
        };
        int hr = Control(filter).KsProperty(ref request, (uint)Marshal.SizeOf<KsProperty>(), IntPtr.Zero, 0, out _);
        Marshal.ThrowExceptionForHR(hr);
    }

    public Action Disconnect(ulong address, Guid container, MicrophoneGuard microphone)
    {
        if (LegacyRunning()) throw new InvalidOperationException("AAC Guard is running.");
        var filter = Resolve(address, container);
        // Keep the last check as close as possible to the disconnect request.
        if (microphone.BlockReason(CaptureActive()) is { } reason)
            throw new InvalidOperationException(reason);
        Request(filter, KsBluetoothAudio.OneShotDisconnect);
        // Keep the original filter identity even after Windows removes the active endpoint.
        return () => new WindowsAudio().Request(filter, KsBluetoothAudio.OneShotReconnect);
    }
}
