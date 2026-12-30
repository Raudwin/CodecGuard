using System.Text.Json;

namespace CodecGuard.Core;

public sealed record Preferences(
    bool ExitOnRecovery = false, bool Notify = false, int Attempts = 2,
    int GraceSeconds = 4, int ReconnectSeconds = 5, int CooldownMinutes = 3)
{
    public const int MaxAttempts = 5, MinGrace = 2, MinReconnect = 3, MaxDelay = 15, MaxCooldown = 30;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Attempts is >= 1 and <= MaxAttempts &&
        GraceSeconds is >= MinGrace and <= MaxDelay && ReconnectSeconds is >= MinReconnect and <= MaxDelay &&
        CooldownMinutes is >= 1 and <= MaxCooldown;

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
