namespace ZoneCoop;

public static class LocalChannels
{
    public static VerifiedChannel Load(TrustedUpdates updates, string folder)
    {
        var originFile = Path.Combine(folder, "origin.json");
        var origin = File.Exists(originFile) ? Json.Read<Dictionary<string, string?>>(File.ReadAllText(originFile)) : [];
        var url = origin.GetValueOrDefault("url");
        return url is null ? updates.LoadLocal(folder) : updates.Verify(File.ReadAllBytes(Path.Combine(folder, "channel.json")), File.ReadAllText(Path.Combine(folder, "channel.sig")), TrustedUpdates.Https(url));
    }

    public static string Save(VerifiedChannel channel, string parent)
    {
        var folder = Path.Combine(parent, channel.Data.Package.Sha256.ToLowerInvariant()); Directory.CreateDirectory(folder);
        // A local channel must remain usable after its original ZIP is removed.
        // Copy only signed, verified artifacts; never copy keys or arbitrary files.
        if (channel.LocalDirectory is not null)
        {
            foreach (var artifact in new[] { channel.Data.Package, channel.Data.Launcher, channel.Data.Installation, channel.Data.Content }.OfType<Artifact>())
            {
                if (Path.GetFileName(artifact.Url) != artifact.Url || artifact.Url.Contains(':')) throw new InvalidDataException("Некоректне ім'я локального пакета.");
                var source = Path.Combine(channel.LocalDirectory, artifact.Url);
                if (!File.Exists(source)) { if (ReferenceEquals(artifact, channel.Data.Package)) throw new FileNotFoundException("У локальному пакеті немає архіву модів."); continue; }
                if (!TrustedUpdates.Matches(source, artifact)) throw new InvalidDataException("Локальний файл не відповідає підпису.");
                var target = Path.Combine(folder, artifact.Url);
                if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) File.Copy(source, target, true);
            }
        }
        File.WriteAllBytes(Path.Combine(folder, "channel.json"), channel.Payload); File.WriteAllText(Path.Combine(folder, "channel.sig"), channel.Signature);
        Json.Save(Path.Combine(folder, "origin.json"), new Dictionary<string, string?> { ["url"] = channel.Origin?.ToString() });
        return folder;
    }

    public static IEnumerable<VerifiedChannel> StartupOrder(IEnumerable<VerifiedChannel> channels) => channels
        .OrderByDescending(channel => TrustedUpdates.VersionOf(channel.Data.GameVersion))
        .ThenByDescending(channel => channel.LocalDirectory is not null);
    public static VerifiedChannel? PreferredMetadata(IEnumerable<VerifiedChannel> channels) => channels
        .OrderByDescending(channel => TrustedUpdates.VersionOf(channel.Data.GameVersion))
        .ThenByDescending(channel => TrustedUpdates.VersionOf(channel.Data.MinimumLauncherVersion))
        .ThenByDescending(channel => channel.Data.Content is not null)
        .ThenByDescending(channel => TrustedUpdates.VersionOf(channel.Data.Launcher?.Version ?? "0.0.0"))
        .ThenByDescending(channel => channel.LocalDirectory is not null).FirstOrDefault();
    public static VerifiedChannel? ContentSource(VerifiedChannel? prepared, VerifiedChannel? available)
    {
        if (prepared?.LocalDirectory is not null && prepared.Data.Content is not null && prepared.Data.Content.Sha256 == available?.Data.Content?.Sha256) return prepared;
        return available?.Data.Package.Sha256 == prepared?.Data.Package.Sha256 ? available : prepared;
    }
}
