using System.Text.Json;
using CodecGuard.Core;

namespace CodecGuard.Tray;

internal enum GuideStep { Find = 1, Codec, Preference, Finish, Done }

// No device names or raw addresses. Discard the profile key on skip or completion.
internal sealed class QuickStart
{
    private const int Version = 1;
    private sealed record Bookmark(int Version, GuideStep Step, string? Device);
    private readonly string? path;
    private Bookmark bookmark;
    internal GuideStep Step => bookmark.Step;
    internal bool Pending => Step != GuideStep.Done;
    internal bool SaveFailed { get; private set; }

    private QuickStart(string? path, Bookmark bookmark)
    {
        this.path = path;
        this.bookmark = bookmark;
    }

    internal static QuickStart Open(string? directory)
    {
        var done = new Bookmark(Version, GuideStep.Done, null);
        if (directory == null) return new(null, done);
        string file = Path.Combine(directory, "quick-start.json");
        try
        {
            if (File.Exists(file))
            {
                var saved = JsonSerializer.Deserialize<Bookmark>(File.ReadAllText(file));
                if (saved is { Version: Version } && Enum.IsDefined(saved.Step) &&
                    (saved.Step is GuideStep.Find or GuideStep.Done
                        ? saved.Device == null : saved.Device is { Length: 64 } && saved.Device.All(Uri.IsHexDigit)))
                    return new(file, saved);
                return new(null, done);
            }
            // Existing users can launch the guide explicitly from Settings.
            if (new[] { "profiles.json", "settings.json", "appearance.txt" }.Any(name =>
                File.Exists(Path.Combine(directory, name)))) return new(file, done);
            return new(file, new(Version, GuideStep.Find, null));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Preserve a damaged or unreadable file and keep the dashboard usable.
            return new(null, done);
        }
    }

    internal DeviceMenu? Resolve(IEnumerable<DeviceMenu> devices) =>
        bookmark.Device is null ? null : devices.FirstOrDefault(d => d.Discovered && !d.IsDisposed &&
            ProfileStore.DeviceKey(d.Address) == bookmark.Device);

    internal void Go(GuideStep step, DeviceMenu? device = null)
    {
        string? key = step is GuideStep.Find or GuideStep.Done || device == null
            ? null : ProfileStore.DeviceKey(device.Address);
        bookmark = new(Version, step, key);
        if (path == null) return;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(bookmark));
                File.Move(temp, path, true);
                SaveFailed = false;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveFailed = true;
        }
    }
}
