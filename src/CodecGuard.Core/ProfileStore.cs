using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CodecGuard.Core;

/// <summary>Single-writer store. Only explicit preferences leave memory.</summary>
public sealed class ProfileStore
{
    private readonly string path;
    private Dictionary<string, string> entries;
    private readonly bool readOnly;

    public ProfileStore(string path)
    {
        this.path = Path.GetFullPath(path);
        try
        {
            entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(this.path))
                ?? throw new JsonException();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            entries = [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            entries = [];
            readOnly = true;
        }
    }

    public bool CanSave => !readOnly;

    // Avoid writing raw hardware addresses to the profile file.
    public static string DeviceKey(ulong address)
    {
        if (address is 0 or > 0xFFFFFFFFFFFF) throw new ArgumentOutOfRangeException(nameof(address));
        var bytes = Encoding.ASCII.GetBytes(address.ToString("X12", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public static string FileName => CodecCatalog.Experimental ? "profiles.experimental.json" : "profiles.json";

    public Codec Get(ulong address)
    {
        string? value = entries.GetValueOrDefault(DeviceKey(address));
        return Enum.GetValues<Codec>().FirstOrDefault(codec => codec.Known() && codec.Label() == value);
    }

    // Existing AAC/SBC entries are always preview-only. Opt-in is scoped to the
    // selected codec and removed when switching preferences or choosing monitor.
    public bool RecoveryEnabled(ulong address) =>
        Get(address) != Codec.Unknown && entries.GetValueOrDefault(DeviceKey(address) + ".recover") == entries[DeviceKey(address)];

    public void Save(ulong address, Codec preference, bool recover = false)
    {
        if (readOnly) throw new IOException("Profiles could not be loaded. Original file preserved.");
        var key = DeviceKey(address);
        var next = new Dictionary<string, string>(entries);
        if (preference == Codec.Unknown) next.Remove(key);
        else if (preference.Known()) next[key] = preference.Label();
        else throw new ArgumentOutOfRangeException(nameof(preference));

        string flag = key + ".recover";
        if (recover && preference != Codec.Unknown) next[flag] = next[key];
        else next.Remove(flag);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(next));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        entries = next;
    }
}
