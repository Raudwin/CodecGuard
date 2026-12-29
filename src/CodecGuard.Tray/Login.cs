using Microsoft.Win32;

namespace CodecGuard.Tray;

// Only the unelevated tray has a sign-in entry. The trace task has no triggers.
internal static class Login
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Installed => string.Equals(Environment.ProcessPath, PipePeer.TrayPath, StringComparison.OrdinalIgnoreCase);
    private static string Command => $"\"{PipePeer.TrayPath}\" --tray";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue("CodecGuard") as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enabled)
    {
        if (!Installed) throw new InvalidOperationException("Run the installed copy to change startup.");
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (key.GetValue("CodecGuard") != null && !Enabled)
            throw new InvalidOperationException("An existing CodecGuard startup entry belongs to a different installation.");
        if (enabled) key.SetValue("CodecGuard", Command);
        else key.DeleteValue("CodecGuard", false);
    }
}
