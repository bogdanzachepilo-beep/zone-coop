using System.Reflection;
using System.Text;

namespace ZoneCoop;

internal static class Program
{
    public static readonly string DataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZoneCoopLauncher");
    public static readonly string AppVersion = typeof(Program).Assembly.GetName().Version!.ToString(3);
    public static string PublicKey()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZoneCoop.channel-public.pem") ?? throw new InvalidDataException("Відсутній ключ перевірки оновлень.");
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length == 2 && args[0] == "--apply-launcher-update") { SelfUpdate.Apply(args[1]); return; }
            if (args.Length == 1 && args[0] == "--create-shortcut") { DesktopShortcut.Create(); return; }
            if (args.Length == 3 && args[0] == "--verify-managed-ui")
            {
                Directory.CreateDirectory(args[2]); var network = new OfflineProbeHttp(); using var form = new MainForm(true, new HttpClient(network)); form.PreparePreview("splash");
                form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.Opacity = 0;
                form.Shown += async (_, _) => { try { await form.VerifyManagedUiAsync(args[1], args[2], network); } catch (Exception error) { File.WriteAllText(Path.Combine(args[2], "error.txt"), error.ToString()); Environment.ExitCode = 1; } finally { form.Close(); } };
                Application.Run(form); return;
            }
            if (args.Length == 2 && args[0] == "--verify-offline")
            {
                Directory.CreateDirectory(args[1]); var network = new OfflineProbeHttp(); using var form = new MainForm(true, new HttpClient(network));
                form.PreparePreview("splash"); form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.Opacity = 0;
                form.Shown += async (_, _) => { try { await form.VerifyOfflineStartupAsync(args[1], network); } catch (Exception error) { File.WriteAllText(Path.Combine(args[1], "error.txt"), error.ToString()); Environment.ExitCode = 1; } finally { form.Close(); } };
                Application.Run(form); return;
            }
            if (args.Length == 2 && args[0] is "--verify-ui" or "--verify-window")
            {
                Directory.CreateDirectory(args[1]); using var form = new MainForm(true); form.PreparePreview(args[0] == "--verify-ui" ? "splash" : "home");
                form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.Opacity = 0;
                form.Shown += async (_, _) => { try { if (args[0] == "--verify-ui") await form.VerifyStartupAsync(args[1]); else await form.VerifyWindowAsync(args[1]); } catch (Exception error) { File.WriteAllText(Path.Combine(args[1], "error.txt"), error.ToString()); Environment.ExitCode = 1; } finally { form.Close(); } };
                Application.Run(form); return;
            }
            if (args.Length == 2 && args[0].StartsWith("--preview", StringComparison.Ordinal))
            {
                var mode = args[0] switch { "--preview" => "home", "--preview-splash" => "splash", "--preview-compact" => "compact", "--preview-downloads" => "downloads", _ => throw new InvalidDataException("Unknown preview") };
                using var form = new MainForm(true); form.PreparePreview(mode);
                form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.Opacity = 0;
                form.Show(); Application.DoEvents(); form.PerformLayout();
                Json.Save(args[1] + ".layout.json", form.CheckPreviewLayout(mode == "splash"));
                using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size)); bitmap.Save(args[1]); return;
            }
            if (args.Length != 0) throw new InvalidDataException("Невідомі параметри запуску.");
            using var mutex = new Mutex(true, @"Local\ZoneCoopLauncher", out bool first);
            if (!first) { MessageBox.Show("Zone Coop уже відкрито.", "Zone Coop"); return; }
            Directory.CreateDirectory(DataRoot);
            Application.Run(new MainForm(false));
        }
        catch (Exception error)
        {
            if (args.Length == 2 && (args[0].StartsWith("--preview", StringComparison.Ordinal) || args[0].StartsWith("--verify-", StringComparison.Ordinal))) { File.WriteAllText(args[1] + ".error.txt", error.ToString()); Environment.ExitCode = 1; return; }
            Log(error.ToString()); MessageBox.Show(error.Message, "Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
    public static void Log(string text)
    {
        try { Directory.CreateDirectory(DataRoot); File.AppendAllText(Path.Combine(DataRoot, "launcher.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + text + Environment.NewLine, Encoding.UTF8); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
