using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CodecGuard;

// Both sides require the installed sibling executable in this desktop session.
// No user-supplied paths or arguments cross the pipe.
internal static class PipePeer
{
    private static readonly int Session = Process.GetCurrentProcess().SessionId;
    public static string PipeName => $"CodecGuard.A2DP.v1.{Session}";
    public static string InstallRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "CodecGuard");
    public static string TrayPath => Path.Combine(InstallRoot, "CodecGuard.Tray.exe");
    public static string HelperPath => Path.Combine(InstallRoot, "Trace", "CodecGuard.Trace.exe");

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int id);
    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int id);
    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int length);

    public static Process Verify(PipeStream pipe)
    {
        bool server = pipe is NamedPipeServerStream;
        int id;
        bool ok = server ? GetNamedPipeClientProcessId(pipe.SafePipeHandle, out id)
                         : GetNamedPipeServerProcessId(pipe.SafePipeHandle, out id);
        if (!ok) throw new IOException("Cannot identify the other process.");
        using var handle = OpenProcess(0x1000, false, id); // PROCESS_QUERY_LIMITED_INFORMATION
        int length = 1024;
        var name = new StringBuilder(length);
        if (handle.IsInvalid || !QueryFullProcessImageName(handle, 0, name, ref length) ||
            !string.Equals(name.ToString(), server ? TrayPath : HelperPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Unexpected pipe peer.");
        var peer = Process.GetProcessById(id);
        if (peer.SessionId == Session) return peer;
        peer.Dispose();
        throw new IOException("Unexpected desktop session.");
    }
}
