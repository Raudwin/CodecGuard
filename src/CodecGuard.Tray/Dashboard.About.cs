using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace CodecGuard.Tray;

internal sealed partial class Dashboard
{
    internal const string Repository = "https://github.com/Raudwin/CodecGuard";
    private const string SupportUrl = "https://ko-fi.com/raudwin";
    private const string SwitchRepository = "https://github.com/chrispoulter/bluetooth-audio-switch";
    internal static readonly string Build = typeof(Dashboard).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(Dashboard).Assembly.GetName().Version?.ToString() ?? "Unknown";

    private void About()
    {
        Header("About", "Diagnostics", () => Navigate(Page.Diagnostics));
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
            const int linkWidth = 136;
            y += 7;
            Add(body, "Project", x, y, width - linkWidth - 8, 30, c =>
                c.Text("Project", 0, 0, c.W, c.H, 16, c.P.Ink, true));
            Add(body, "Support on Ko-fi", x + width - linkWidth, y, linkWidth, 30, c =>
            {
                var color = c.Hot ? c.P.Accent : c.P.Muted;
                c.Text("Support on Ko-fi", 10, 0, c.W - 32, c.H, 13, color, center: true);
                c.Symbol("\uE8A7", c.W - 22, 5, 20, 12, color);
            }, () => OpenLink(SupportUrl), SupportUrl);
            y += 37;
            ProjectLinks("CodecGuard", "Raudwin", Repository, "CodecGuard.LICENSE.txt");
            Section("Credits");
            ProjectLinks("Bluetooth Audio Switch", "Chris Poulter", SwitchRepository, "BluetoothAudioSwitch.LICENSE.txt");
        }, 940);
    }

    private void ProjectLinks(string project, string author, string repository, string licenseFile)
    {
        const int noticeWidth = 136;
        var notice = Path.Combine(AppContext.BaseDirectory, licenseFile);
        Add(body, $"{project} by {author}", x, y, width - noticeWidth - 8, 58, c =>
        {
            c.Card();
            c.Text(project, 16, 5, c.W - 58, 25, 14, c.P.Accent, true);
            c.Text(author, 16, 29, c.W - 58, 22, 13, c.P.Muted);
            c.Symbol("\uE8A7", c.W - 38, 15, 28, 14, c.P.Accent);
        }, () => OpenLink(repository), repository);
        Add(body, $"{project}, MIT license", x + width - noticeWidth, y, noticeWidth, 58, c =>
        {
            c.Card();
            c.Text("MIT license", 16, 0, c.W - 52, c.H, 14, c.P.Accent);
            c.Symbol("\uE8A7", c.W - 38, 15, 28, 14, c.P.Accent);
        }, () => OpenLink(notice), notice);
        y += 64;
    }

    private void Detail(string name, string value, Color? color = null)
    {
        Row($"{name}, {value}", 51, c =>
        {
            c.Card();
            int split = Math.Min(200, c.W * 2 / 5);
            c.Text(name, 16, 0, split - 20, c.H, 14, c.P.Ink, true);
            c.Text(value, split, 0, c.W - split - 16, c.H, 14, color ?? c.P.Muted);
        }, gap: 6, tip: value);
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
