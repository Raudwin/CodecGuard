using System.Globalization;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace CodecGuard.Tray;

internal sealed record Headphones(ulong Address, string Name, bool Connected, Guid Container = default);

/// <summary>Join paired Classic Bluetooth endpoints with local Audio Sink services.
/// Windows sends partial updates and the two inventories can arrive in either order.</summary>
internal sealed class DeviceDiscovery : IDisposable
{
    private const string Address = "System.Devices.Aep.DeviceAddress";
    private const string Connected = "System.Devices.Aep.IsConnected";
    private const string Paired = "System.Devices.Aep.IsPaired";
    // DEVPKEY_Bluetooth_DeviceAddress on the PnP service node.
    private const string Container = "System.Devices.ContainerId";
    private const string ServiceAddress = "{2BD67D8B-8BEB-48D5-87E0-6CDA3428040A} 1";
    private const string SinkSelector = @"System.Devices.DeviceInstanceId:~<""BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}""";
    private readonly DeviceWatcher endpoints = DeviceInformation.CreateWatcher(
        BluetoothDevice.GetDeviceSelectorFromPairingState(true), [Address, Connected, Paired],
        DeviceInformationKind.AssociationEndpoint);
    private readonly DeviceWatcher sinks = DeviceInformation.CreateWatcher(
        SinkSelector, [ServiceAddress, Container], DeviceInformationKind.Device);
    private readonly Dictionary<string, DeviceInformation> nodes = [];
    private readonly object gate = new();
    private readonly Action<Headphones[]> publish;
    private readonly Action failed;
    private Headphones[]? previous;
    private int completed;
    private bool disposed;

    public DeviceDiscovery(Action<Headphones[]> publish, Action failed)
    {
        this.publish = publish;
        this.failed = failed;
        foreach (var watcher in new[] { endpoints, sinks })
        {
            watcher.Added += Added;
            watcher.Updated += Updated;
            watcher.Removed += Removed;
            watcher.EnumerationCompleted += Completed;
            watcher.Stopped += Stopped;
        }
    }

    public void Start()
    {
        endpoints.Start();
        sinks.Start();
    }

    private void Added(DeviceWatcher sender, DeviceInformation device) =>
        Change(() => nodes[device.Id] = device);
    private void Updated(DeviceWatcher sender, DeviceInformationUpdate delta) =>
        Change(() => nodes.GetValueOrDefault(delta.Id)?.Update(delta));
    private void Removed(DeviceWatcher sender, DeviceInformationUpdate delta) =>
        Change(() => nodes.Remove(delta.Id));
    private void Completed(DeviceWatcher sender, object args) => Change(() => completed++);
    private void Stopped(DeviceWatcher sender, object args)
    {
        lock (gate) { if (!disposed) failed(); }
    }

    // Queue snapshots in watcher order. Consumers only post to the UI thread.
    private void Change(Action apply)
    {
        lock (gate)
        {
            if (disposed) return;
            apply();
            if (completed < 2) return;
            var addresses = nodes.Values.Where(d => d.Kind == DeviceInformationKind.Device)
                                .GroupBy(d => Parse(d.Properties.GetValueOrDefault(ServiceAddress)))
                .ToDictionary(g => g.Key, g => g.Count() == 1 &&
                    g.First().Properties.GetValueOrDefault(Container) is Guid id ? id : Guid.Empty);
            addresses.Remove(0);
            var snapshot = nodes.Values
                .Where(d => d.Kind == DeviceInformationKind.AssociationEndpoint &&
                    d.Properties.GetValueOrDefault(Paired) is true)
                .Select(d => new Headphones(Parse(d.Properties.GetValueOrDefault(Address)),
                    d.Name, d.Properties.GetValueOrDefault(Connected) is true))
                .Where(d => addresses.ContainsKey(d.Address))
                .Select(d => d with { Container = addresses[d.Address] })
                .OrderByDescending(d => d.Connected).ThenBy(d => d.Name)
                .DistinctBy(d => d.Address).ToArray();
            // The watcher also reports properties that are not shown in the UI.
            if (previous != null && previous.SequenceEqual(snapshot)) return;
            previous = snapshot;
            publish(snapshot);
        }
    }

    internal static ulong Parse(object? value)
    {
        if (value is not string text) return 0;
        var hex = text.Replace(":", "").Replace("-", "");
        return hex.Length == 12 && ulong.TryParse(hex, NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out var address) ? address : 0;
    }

    public void Dispose()
    {
        lock (gate) disposed = true;
        foreach (var watcher in new[] { endpoints, sinks })
        {
            watcher.Added -= Added;
            watcher.Updated -= Updated;
            watcher.Removed -= Removed;
            watcher.EnumerationCompleted -= Completed;
            watcher.Stopped -= Stopped;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                watcher.Stop();
        }
    }
}
