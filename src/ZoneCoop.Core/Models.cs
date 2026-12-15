using System.Text.Json;

namespace ZoneCoop;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, Options) ?? throw new InvalidDataException("Порожній файл налаштувань.");
    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(value, Options)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

public sealed class Artifact
{
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Bytes { get; set; }
    public string? Version { get; set; }
}
public sealed class Channel
{
    public int Schema { get; set; }
    public string Product { get; set; } = "";
    public string GameVersion { get; set; } = "";
    public string? GammaVersion { get; set; }
    public string MinimumLauncherVersion { get; set; } = "0.1.0";
    public string Server { get; set; } = "";
    public string[] Notes { get; set; } = [];
    public Artifact Package { get; set; } = new();
    public Artifact? Launcher { get; set; }
    public Artifact? Installation { get; set; }
    public Artifact? Content { get; set; }
}
public sealed record VerifiedChannel(Channel Data, byte[] Payload, string Signature, Uri? Origin, string? LocalDirectory);
public sealed class PackFile
{
    public string File { get; set; } = "";
    public string Sha256 { get; set; } = "";
}
public sealed class PackManifest
{
    public string Version { get; set; } = "";
    public string Base { get; set; } = "";
    public List<PackFile> Files { get; set; } = [];
}
public sealed class LauncherConfig
{
    public string ProductName { get; set; } = "Zone Coop";
    public string? FeedUrl { get; set; } = "https://github.com/bogdanzachepilo-beep/zone-coop/releases/latest/download/channel.json";
    public string Repository { get; set; } = "bogdanzachepilo-beep/zone-coop";
}
public sealed class Preferences
{
    public string? GameDir { get; set; }
    public string? CachedChannelFolder { get; set; }
    // Private to this computer; never part of a public release or channel.
    public string? OperatorScript { get; set; }
    public bool AutoUpdateLauncher { get; set; } = true;
    public string? ProfileDirectory { get; set; }
}
public sealed record GameProfile(string GameDir, string Nick, string ProfileDirectory, string? FileSystemConfig = null);
public sealed record InstallState(string Version, IReadOnlyList<string> Different) { public bool Matches => Different.Count == 0; }
