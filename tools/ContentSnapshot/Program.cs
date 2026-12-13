using ZoneCoop;
if (args.Length == 5 && args[0] == "--verify-managed")
{
    var source = Path.GetFullPath(args[1]); var package = Path.GetFullPath(args[2]); var content = Path.GetFullPath(args[3]);
    var metadata = Json.Read<ContentSnapshot>(File.ReadAllText(Path.Combine(content, "content.json")));
    var snapshot = ManagedGame.Load(content, metadata.GameVersion, "159.224.186.228:27961");
    var plan = ManagedGame.Plan(source, snapshot, package, content);
    if (plan.Missing.Count != 0) throw new InvalidDataException("Missing: " + string.Join(", ", plan.Missing));
    var hash = TrustedUpdates.Hash(Path.Combine(content, "zone-coop-content.zip")); var watch = System.Diagnostics.Stopwatch.StartNew();
    if (!ManagedGame.Ready(plan, hash)) ManagedGame.Build(plan, content, hash, new Progress<string>(Console.WriteLine));
    if (!ManagedGame.Ready(plan, hash)) throw new InvalidDataException("Managed game does not match full server snapshot.");
    var actual = ManagedGame.Capture(plan.Destination, snapshot.GameVersion, snapshot.Server);
    var expected = snapshot.Files.ToDictionary(file => file.File, StringComparer.OrdinalIgnoreCase);
    if (actual.Files.Count != expected.Count || actual.Files.Any(file => !expected.TryGetValue(file.File, out var original) || original.Bytes != file.Bytes || original.Sha256 != file.Sha256)) throw new InvalidDataException("Managed view differs from server gameplay file list.");
    Json.Save(args[4], new { source, destination = plan.Destination, approvedFiles = actual.Files.Count, excluded = plan.Extra.Count, missing = plan.Missing.Count, game = snapshot.GameVersion, seconds = watch.Elapsed.TotalSeconds, matches = true, sourceOrServerChanged = false });
    Console.WriteLine("PASS actual full managed view: " + actual.Files.Count + " files; source/server unchanged."); return;
}
if (args.Length != 4) throw new InvalidDataException("Usage: ContentSnapshot <game> <version> <server> <output.json>");
var captured = ManagedGame.Capture(args[0], args[1], args[2]); Json.Save(args[3], captured);
Console.WriteLine("Server content: " + captured.Files.Count + " approved files; " + captured.Files.Sum(file => file.Bytes) + " bytes; no player data included.");
