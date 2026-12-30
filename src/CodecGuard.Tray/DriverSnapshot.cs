using System.Diagnostics;
using System.Text.RegularExpressions;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace CodecGuard.Tray;

// Query the radio interface, never the friendly names of paired devices.
// Instance paths are used only to look up PnP properties and never enter the report.
internal sealed class DriverSnapshot
{
    private const string Instance = "System.Devices.DeviceInstanceId";
    private const string Manufacturer = "{A45C254E-DF1C-4EFD-8020-67D146A850E0} 13";
    private const string HardwareIds = "{A45C254E-DF1C-4EFD-8020-67D146A850E0} 3";
    private const string DriverVersion = "{A8B865DD-2E3D-4094-AD97-E593A70C75D6} 3";

    internal string Text { get; }
    private DriverSnapshot(string text) => Text = text;
    internal static DriverSnapshot Simulation { get; } = new("Simulation · No hardware queried");
    internal static DriverSnapshot Unavailable { get; } = new("Driver information unavailable");

    internal static async Task<DriverSnapshot> ReadAsync(CancellationToken cancellation)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var token = timeout.Token;
            return await Task.Run(() => ReadDrivers(token), token).WaitAsync(token).ConfigureAwait(false);
        }
        // The dashboard can still export the rest if Windows rejects or cancels a lookup.
        catch (Exception) { return Unavailable; }
    }

    private static async Task<DriverSnapshot> ReadDrivers(CancellationToken token)
    {
        var lines = new List<string>();
        try
        {
            var interfaces = await DeviceInformation.FindAllAsync(BluetoothAdapter.GetDeviceSelector(), [Instance])
                .AsTask(token);
            foreach (var radio in interfaces)
            {
                if (radio.Properties.GetValueOrDefault(Instance) is not string instance) continue;
                lines.Add(await ReadRadio(instance, token));
            }
        }
        catch (Exception) when (!token.IsCancellationRequested) { lines.Add("Adapter lookup unavailable"); }
        if (lines.Count == 0) lines.Add("No Bluetooth adapter reported");

        try
        {
            var file = FileVersionInfo.GetVersionInfo(Path.Combine(Environment.SystemDirectory, "drivers", "bthA2dp.sys"));
            lines.Add($"Windows A2DP driver: {A2dpVersion(file.FileVersion)}");
        }
        catch (Exception) { lines.Add("Windows A2DP driver: Unavailable"); }
        return new(string.Join(Environment.NewLine, lines));
    }

    private static async Task<string> ReadRadio(string instance, CancellationToken token)
    {
        try
        {
            var node = await DeviceInformation.CreateFromIdAsync(instance,
                [Manufacturer, HardwareIds, DriverVersion], DeviceInformationKind.Device).AsTask(token);
            var properties = node.Properties;
            return Radio(properties.GetValueOrDefault(Manufacturer) as string,
                properties.GetValueOrDefault(HardwareIds) as string[],
                properties.GetValueOrDefault(DriverVersion) as string);
        }
        catch (Exception) when (!token.IsCancellationRequested) { return "Adapter information unavailable"; }
    }

    // The fixed version fields can be compatibility-shimmed to 6.2 in an unmanifested host.
    internal static string A2dpVersion(string? fileVersion) =>
        Regex.Match(fileVersion ?? "", @"\A[0-9]{1,5}(?:\.[0-9]{1,5}){3}(?= \(|\z)")
            is { Success: true } match ? match.Value : "Unavailable";

    // Only canonical vendor labels, shared bus model codes and numeric versions.
    // Never emit any part of an instance path, serial number or unrecognized string.
    internal static string Radio(string? manufacturer, string[]? ids, string? version)
    {
        string vendor = manufacturer?.Trim().ToUpperInvariant() switch
        {
            "MEDIATEK INC." or "MEDIATEK" or "MEDIATEK, INC." => "MediaTek",
            "INTEL" or "INTEL CORPORATION" or "INTEL(R) CORPORATION" => "Intel",
            "REALTEK" or "REALTEK SEMICONDUCTOR CORP." or "REALTEK SEMICONDUCTOR CORP" => "Realtek",
            "QUALCOMM" or "QUALCOMM TECHNOLOGIES, INC." or "QUALCOMM ATHEROS" => "Qualcomm",
            "BROADCOM" or "BROADCOM CORPORATION" => "Broadcom",
            "MICROSOFT" or "MICROSOFT CORPORATION" => "Microsoft",
            _ => "Unknown vendor"
        };
        string model = "";
        foreach (var id in ids ?? [])
        {
            if (string.IsNullOrEmpty(id)) continue;
            var match = Regex.Match(id,
                @"\A(?:USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})|PCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4}))(?:&[A-Z0-9_]+)*\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            var g = match.Groups;
            model = (g[1].Success ? $" USB {g[1]}:{g[2]}" : $" PCI {g[3]}:{g[4]}").ToUpperInvariant();
            break;
        }
        string driver = version != null && Regex.IsMatch(version, @"\A[0-9]{1,5}(?:\.[0-9]{1,5}){3}\z")
            ? version : "Unavailable";
        return $"Adapter: {vendor}{model}  ·  Driver: {driver}";
    }
}
