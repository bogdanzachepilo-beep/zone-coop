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
            if (args.Length == 2 && args[0] == "--preview")
            {
                using var form = new MainForm(true); form.PreparePreview();
                form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-30000, -30000); form.Opacity = 0;
                form.Show(); Application.DoEvents(); form.PerformLayout();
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
