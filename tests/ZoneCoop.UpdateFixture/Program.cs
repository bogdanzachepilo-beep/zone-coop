// Test-only process harness. Compiles the production SelfUpdate.cs unchanged;
// never included in the public application or public archive.
using System.Reflection;
namespace ZoneCoop;
internal static class Program
{
    public static string DataRoot => Environment.GetEnvironmentVariable("ZONE_COOP_UPDATE_TEST_ROOT") ?? throw new InvalidOperationException("Test root missing");
    public static string AppVersion => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public static string PublicKey() => File.ReadAllText(Path.Combine(DataRoot, "public.pem"));
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--apply-launcher-update") SelfUpdate.Apply(args[1]);
            else if (args.Length == 3 && args[0] == "--start-test")
            {
                using var http = new HttpClient();
                var trust = new TrustedUpdates(PublicKey(), http);
                await SelfUpdate.StartAsync(trust.LoadLocal(args[1]), args[2]);
            }
            else if (args.Length == 0) File.WriteAllText(Path.Combine(DataRoot, "completed"), AppVersion);
            else throw new InvalidOperationException("Unknown test arguments");
            return 0;
        }
        catch (Exception error) { File.AppendAllText(Path.Combine(DataRoot, "failure.log"), error.ToString()); return 1; }
    }
}
