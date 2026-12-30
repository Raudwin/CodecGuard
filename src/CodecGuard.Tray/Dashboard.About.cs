using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace CodecGuard.Tray;

internal sealed partial class Dashboard
{
    internal const string Repository = "https://github.com/Raudwin/CodecGuard";
    private const string SwitchRepository = "https://github.com/chrispoulter/bluetooth-audio-switch";
    internal static readonly string Build = typeof(Dashboard).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(Dashboard).Assembly.GetName().Version?.ToString() ?? "Unknown";

    private void About()
    {
        Header("About");
        string[] version = Build.Split('+', 2);
        string revision = version.Length > 1 ? $"   ·   {version[1][..Math.Min(8, version[1].Length)]}" : "";
        string summary = $"Version {version[0]}{revision}   ·   {RuntimeInformation.ProcessArchitecture}";
        Row($"CodecGuard, {summary}", 96, c =>
        {
            c.Card();
            c.G.DrawIcon(AppMark.Icon, c.Rect(19, 20, 56, 56));
            c.Text("CodecGuard", 92, 16, c.W - 108, 34, 23, c.P.Ink, true);
            c.Text(summary, 93, 50, c.W - 109, 26, 14, c.P.Muted);
        }, tip: $"{Build}\n{RuntimeInformation.FrameworkDescription}");

        Columns(() =>
        {
            Section("Status");
            Detail("Monitoring", app.Demo ? "Simulation" : app.TraceStatus,
                color: app.Demo ? Colors.Accent : app.TraceAvailable ? Colors.Good : Colors.Warning);
            Detail("Recovery", app.Demo ? "Disabled in simulation" : $"{app.Mode}  ·  {app.ModeDetail}");
            Detail("Devices", $"{app.Devices.Values.Count(d => d.Connected == true)} connected  ·  {app.Devices.Count} known");
        }, () =>
        {
            Section("Project");
            Detail("Repository", "Raudwin/CodecGuard", Repository);
            Detail("CodecGuard license", "MIT license", Path.Combine(AppContext.BaseDirectory, "CodecGuard.LICENSE.txt"));
            Section("Credits");
            BluetoothAudioSwitchCredit();
        }, 940);
    }

    private void BluetoothAudioSwitchCredit()
    {
        const int noticeWidth = 136;
        var notice = Path.Combine(AppContext.BaseDirectory, "BluetoothAudioSwitch.LICENSE.txt");
        Add(body, "Bluetooth Audio Switch by Chris Poulter", x, y, width - noticeWidth - 8, 58, c =>
        {
            c.Card();
            c.Text("Bluetooth Audio Switch", 16, 5, c.W - 58, 25, 14, c.P.Accent, true);
            c.Text("Chris Poulter", 16, 29, c.W - 58, 22, 13, c.P.Muted);
            c.Symbol("\uE8A7", c.W - 38, 15, 28, 14, c.P.Accent);
        }, () => OpenLink(SwitchRepository), SwitchRepository);
        Add(body, "Bluetooth Audio Switch, MIT license", x + width - noticeWidth, y, noticeWidth, 58, c =>
        {
            c.Card();
            c.Text("MIT license", 16, 0, c.W - 52, c.H, 14, c.P.Accent);
            c.Symbol("\uE8A7", c.W - 38, 15, 28, 14, c.P.Accent);
        }, () => OpenLink(notice), notice);
        y += 64;
    }

    private void Detail(string name, string value, string? link = null, Color? color = null)
    {
        Row($"{name}, {value}", 51, c =>
        {
            c.Card();
            int split = Math.Min(200, c.W * 2 / 5);
            c.Text(name, 16, 0, split - 20, c.H, 14, c.P.Ink, true);
            c.Text(value, split, 0, c.W - split - (link == null ? 16 : 43), c.H, 14,
                color ?? (link == null ? c.P.Muted : c.P.Accent));
            if (link != null) c.Symbol("\uE8A7", c.W - 38, 11, 28, 14, c.P.Accent);
        }, link == null ? null : () => OpenLink(link), 6, link ?? value);
    }

    private void OpenLink(string link)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, "Could not open link", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
