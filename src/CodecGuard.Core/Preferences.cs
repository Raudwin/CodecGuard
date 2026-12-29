using System.Text.Json;

namespace CodecGuard.Core;

public sealed record Preferences(
    bool ExitOnRecovery = false, bool Notify = false, int Attempts = 2,
    int GraceSeconds = 4, int ReconnectSeconds = 5, int CooldownMinutes = 3)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Attempts is 1 or 2 && GraceSeconds is 2 or 4 or 8 &&
        ReconnectSeconds is 3 or 5 or 8 && CooldownMinutes is 1 or 3 or 5 or 10;

    public static Preferences Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) is { Valid: true } value
                ? value : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        if (!Valid) throw new InvalidDataException("Invalid recovery settings.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
