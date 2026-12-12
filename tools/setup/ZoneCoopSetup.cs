using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Zone Coop Setup")]
[assembly: AssemblyProduct("Zone Coop")]

namespace ZoneCoopSetup
{
    internal static class Entry
    {
        [STAThread] private static void Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length == 2 && args[0] == "--verify") { Installer.Verify(args[1]); return; }
                if (args.Length == 2 && args[0] == "--preview") { using (var view = new Wizard()) { view.ShowInTaskbar = false; view.StartPosition = FormStartPosition.Manual; view.Location = new Point(-30000, -30000); view.Opacity = 0; view.Show(); Application.DoEvents(); using (var bitmap = new Bitmap(view.Width, view.Height)) { view.DrawToBitmap(bitmap, new Rectangle(Point.Empty, view.Size)); bitmap.Save(args[1]); } } return; }
                if (args.Length != 0) throw new InvalidDataException("Невідомі параметри встановлення.");
                Application.Run(new Wizard());
            }
            catch (Exception error) { if (args.Length == 2) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))); File.WriteAllText(args[1] + ".error.txt", error.ToString()); Environment.ExitCode = 1; } else MessageBox.Show(error.Message, "Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }

    internal sealed class Wizard : Form
    {
        private readonly Image artwork;
        private readonly Label title, description, status;
        private readonly TextBox folder;
        private readonly Button next, browse;
        private readonly CheckBox shortcut, launch;
        private readonly ProgressBar progress;
        private bool installed, working;
        private readonly Color gold = Color.FromArgb(220, 185, 116);
        internal Wizard()
        {
            Text = "Встановлення Zone Coop"; ClientSize = new Size(980, 600); MinimumSize = MaximumSize = Size; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 10); ForeColor = Color.FromArgb(239, 242, 231); BackColor = Color.FromArgb(15, 20, 19); DoubleBuffered = true;
            using (var stream = Installer.Resource("ZoneCoop.background.png")) artwork = Image.FromStream(stream).Clone() as Image;
            using (var stream = Installer.Resource("ZoneCoop.app.ico")) Icon = new Icon(stream);
            AddLabel("ZONE COOP", 34, 29, 23, gold, true);
            AddLabel("ВСТАНОВЛЕННЯ     /     ПАПКА     /     ГОТОВО", 37, 91, 9, gold, false);
            title = AddLabel("Ваша спільна Зона.", 34, 137, 28, ForeColor, true);
            description = AddLabel("Лаунчер та онлайн-пакет для готової GAMMA.\nВбудовані файли встановлюються без GitHub.\nПовну GAMMA можна завантажити пізніше з лаунчера.", 38, 207, 11, ForeColor, false); description.Size = new Size(560, 86);
            AddLabel("Місце встановлення — папку Zone Coop буде створено автоматично", 38, 313, 10, gold, false);
            folder = new TextBox { Text = Installer.InstallDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")), Location = new Point(38, 343), Width = 475, BackColor = Color.FromArgb(26, 35, 30), ForeColor = ForeColor, BorderStyle = BorderStyle.FixedSingle }; Controls.Add(folder);
            browse = MakeButton("Обрати…", 525, 339, 105, false); browse.Click += delegate { using (var picker = new FolderBrowserDialog { Description = "Оберіть місце. Всередині буде автоматично створено папку Zone Coop.", SelectedPath = Path.GetDirectoryName(folder.Text) }) { if (picker.ShowDialog(this) == DialogResult.OK) folder.Text = Installer.InstallDirectory(picker.SelectedPath); } };
            shortcut = new CheckBox { Text = "Створити ярлик на робочому столі", Checked = true, Location = new Point(38, 391), AutoSize = true, BackColor = Color.Transparent, ForeColor = ForeColor }; Controls.Add(shortcut);
            launch = new CheckBox { Text = "Відкрити Zone Coop після встановлення", Checked = true, Location = new Point(38, 423), AutoSize = true, BackColor = Color.Transparent, ForeColor = ForeColor }; Controls.Add(launch);
            status = AddLabel("Виберіть папку та натисніть «Встановити».", 38, 472, 10, ForeColor, false); status.Size = new Size(650, 30);
            progress = new ProgressBar { Location = new Point(38, 509), Size = new Size(592, 5), Visible = false }; Controls.Add(progress);
            next = MakeButton("Встановити  →", 38, 531, 230, true); next.Click += async delegate { await InstallAsync(); };
            AddLabel("Windows x64  ·  Лаунчер " + Installer.LauncherVersion + "  ·  Пакет " + Installer.GameVersion, 661, 554, 9, gold, false);
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (working) e.Cancel = true; };
        }
        private Label AddLabel(string text, int x, int y, float size, Color color, bool bold)
        { var label = new Label { Text = text, Location = new Point(x, y), AutoSize = true, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color, BackColor = Color.Transparent }; Controls.Add(label); return label; }
        private Button MakeButton(string text, int x, int y, int width, bool primary)
        { var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 42), FlatStyle = FlatStyle.Flat, BackColor = primary ? gold : Color.FromArgb(26, 35, 30), ForeColor = primary ? Color.FromArgb(15, 20, 19) : ForeColor, Font = new Font("Segoe UI", 10, primary ? FontStyle.Bold : FontStyle.Regular) }; button.FlatAppearance.BorderSize = primary ? 0 : 1; button.FlatAppearance.BorderColor = Color.FromArgb(78, 98, 81); Controls.Add(button); return button; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.DrawImage(artwork, ClientRectangle);
            using (var shade = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle, Color.FromArgb(244, 12, 20, 17), Color.FromArgb(55, 12, 20, 17), 0f)) e.Graphics.FillRectangle(shade, ClientRectangle);
        }
        private async Task InstallAsync()
        {
            if (installed) { if (launch.Checked) Process.Start(new ProcessStartInfo(Path.Combine(folder.Text, "ZoneCoop.exe")) { WorkingDirectory = folder.Text, UseShellExecute = true }); Close(); return; }
            try
            {
                var target = Installer.ValidateTarget(Installer.InstallDirectory(folder.Text)); folder.Text = target;
                working = true; next.Enabled = browse.Enabled = folder.Enabled = shortcut.Enabled = launch.Enabled = false; progress.Visible = true; progress.Style = ProgressBarStyle.Marquee; title.Text = "Встановлюємо Zone Coop…"; status.Text = "Перевіряємо вбудований пакет і зберігаємо файли.";
                await Task.Run(delegate { Installer.Install(target); });
                if (shortcut.Checked) { try { Installer.Shortcut(target); } catch (Exception error) { MessageBox.Show("Файли встановлено. Ярлик не створено: " + error.Message, "Zone Coop"); } }
                installed = true; title.Text = "Зона чекає на вас."; description.Text = "Zone Coop встановлено.\nУ налаштуваннях оберіть папку готової гри,\nа в профілях — свого персонажа."; status.Text = "Готово. Профілі персонажів та файли гри збережені."; next.Text = "Готово  →";
            }
            catch (Exception error) { title.Text = "Встановлення не завершене"; status.Text = "Попередні файли збережені. Можна повторити спробу."; MessageBox.Show(error.Message, "Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            finally { working = false; progress.Visible = false; next.Enabled = launch.Enabled = true; if (!installed) browse.Enabled = folder.Enabled = shortcut.Enabled = true; }
        }
        protected override void Dispose(bool disposing) { if (disposing && artwork != null) artwork.Dispose(); base.Dispose(disposing); }
    }

    internal static class Installer
    {
        internal static string LauncherVersion { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        internal static string GameVersion { get { return ReadResource("ZoneCoop.game-version").Trim(); } }
        internal static string InstallDirectory(string parent)
        {
            if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathRooted(parent)) throw new IOException("Оберіть локальне місце встановлення.");
            var full = Path.GetFullPath(parent); var name = new DirectoryInfo(full).Name;
            if (name.Equals("Zone Coop", StringComparison.OrdinalIgnoreCase) || name.Equals("ZoneCoop", StringComparison.OrdinalIgnoreCase) || (File.Exists(Path.Combine(full, "ZoneCoop.exe")) && File.Exists(Path.Combine(full, "launcher-config.json")))) return full;
            return Path.Combine(full, "Zone Coop");
        }
        internal static Stream Resource(string name) { var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name); if (stream == null) throw new InvalidDataException("Відсутній вбудований файл: " + name); return stream; }
        private static string ReadResource(string name) { using (var reader = new StreamReader(Resource(name))) return reader.ReadToEnd(); }
        private static string Hash(string path) { using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        private static string Full(string path) { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); }
        private static void NoLinks(string path)
        { for (var node = path; !string.IsNullOrEmpty(node); node = Path.GetDirectoryName(node)) if ((Directory.Exists(node) || File.Exists(node)) && (File.GetAttributes(node) & FileAttributes.ReparsePoint) != 0) throw new IOException("Оберіть папку без символічних посилань."); }
        internal static string ValidateTarget(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value) || value.StartsWith(@"\\")) throw new IOException("Оберіть локальну папку лаунчера.");
            var target = Full(value); NoLinks(target);
            if (target.Length < 5 || string.Equals(target, Full(Path.GetPathRoot(target)), StringComparison.OrdinalIgnoreCase) || File.Exists(target)) throw new IOException("Потрібна окрема папка лаунчера.");
            if (Directory.Exists(Path.Combine(target, "gamedata")) || Directory.Exists(Path.Combine(target, "bin")) || File.Exists(Path.Combine(target, "ModOrganizer.exe")) || File.Exists(Path.Combine(target, "coop_player.key"))) throw new IOException("Це папка гри або профілю. Оберіть окрему папку для лаунчера.");
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any() && (!File.Exists(Path.Combine(target, "ZoneCoop.exe")) || !File.Exists(Path.Combine(target, "launcher-config.json")))) throw new IOException("Оберіть порожню папку або чинну папку лаунчера Zone Coop.");
            foreach (var process in Process.GetProcessesByName("ZoneCoop")) using (process) { try { if (string.Equals(process.MainModule.FileName, Path.Combine(target, "ZoneCoop.exe"), StringComparison.OrdinalIgnoreCase)) throw new IOException("Закрийте запущений Zone Coop перед встановленням."); } catch (System.ComponentModel.Win32Exception) { throw new IOException("Не вдалося перевірити запущений Zone Coop. Закрийте лаунчер і повторіть спробу."); } }
            return target;
        }
        private static string Stage(string stage)
        {
            Directory.CreateDirectory(stage); var zip = Path.Combine(stage, "payload.zip");
            using (var source = Resource("ZoneCoop.payload.zip")) using (var output = File.Create(zip)) source.CopyTo(output);
            if (Hash(zip) != ReadResource("ZoneCoop.payload.sha256").Trim()) throw new InvalidDataException("Вбудований пакет пошкоджений. Завантажте інсталятор повторно.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
            using (var archive = ZipFile.OpenRead(zip))
            {
                if (archive.Entries.Count == 0 || archive.Entries.Count > 2000) throw new InvalidDataException("Некоректний архів встановлення.");
                foreach (var entry in archive.Entries)
                {
                    var name = entry.FullName;
                    if (!name.StartsWith("Zone-Coop/", StringComparison.Ordinal) || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0 || name.Split('/').Any(part => part == "." || part == "..") || !names.Add(name.TrimEnd('/')) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || (entry.ExternalAttributes & 0x400) != 0 || (total += entry.Length) > 512L * 1024 * 1024) throw new InvalidDataException("Небезпечний шлях в архіві встановлення.");
                    var path = Path.GetFullPath(Path.Combine(stage, name));
                    if (!path.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || name.IndexOf(".key", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidDataException("Файл поза папкою встановлення.");
                    if (name.EndsWith("/")) Directory.CreateDirectory(path); else { Directory.CreateDirectory(Path.GetDirectoryName(path)); entry.ExtractToFile(path, false); }
                }
            }
            var root = Path.Combine(stage, "Zone-Coop"); var bundle = Path.Combine(root, "bundled"); var bytes = File.ReadAllBytes(Path.Combine(bundle, "channel.json")); var signature = Convert.FromBase64String(File.ReadAllText(Path.Combine(bundle, "channel.sig")));
            using (var rsa = new RSACryptoServiceProvider()) { rsa.PersistKeyInCsp = false; rsa.FromXmlString(ReadResource("ZoneCoop.public.xml")); if (!rsa.VerifyData(bytes, CryptoConfig.MapNameToOID("SHA256"), signature)) throw new InvalidDataException("Підпис пакета Zone Coop недійсний."); }
            var channel = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes));
            if ((string)channel["product"] != "zone-coop" || (string)channel["gameVersion"] != GameVersion) throw new InvalidDataException("Некоректний пакет Zone Coop.");
            var package = (Dictionary<string, object>)channel["package"]; var file = (string)package["url"];
            if (file != "zone-coop-pack.zip" || Hash(Path.Combine(bundle, file)) != ((string)package["sha256"]).ToLowerInvariant() || new FileInfo(Path.Combine(bundle, file)).Length != Convert.ToInt64(package["bytes"])) throw new InvalidDataException("Файли пакета не відповідають підпису.");
            if (FileVersionInfo.GetVersionInfo(Path.Combine(root, "ZoneCoop.exe")).FileVersion != LauncherVersion + ".0") throw new InvalidDataException("Неправильна версія лаунчера.");
            return root;
        }
        private static void DeleteOwned(string container, string path)
        { container = Full(container); path = Full(path); if (!path.StartsWith(container + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Неприпустимий шлях очищення."); NoLinks(path); if (Directory.Exists(path)) Directory.Delete(path, true); }
        private static void Commit(string source, string target, string backup, Action<int> afterFile)
        {
            Directory.CreateDirectory(target); var completed = new List<string>();
            try
            {
                foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    var relative = file.Substring(source.Length + 1); var destination = Path.Combine(target, relative); NoLinks(destination); Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    if (File.Exists(destination)) { var saved = Path.Combine(backup, relative); Directory.CreateDirectory(Path.GetDirectoryName(saved)); File.Copy(destination, saved, false); }
                    completed.Add(relative); File.Copy(file, destination, true); if (afterFile != null) afterFile(completed.Count);
                }
            }
            catch
            {
                foreach (var relative in completed.AsEnumerable().Reverse()) { var destination = Path.Combine(target, relative); var saved = Path.Combine(backup, relative); if (File.Exists(saved)) File.Copy(saved, destination, true); else if (File.Exists(destination)) File.Delete(destination); }
                throw;
            }
        }
        internal static void Install(string target)
        {
            target = ValidateTarget(target); Directory.CreateDirectory(target);
            var stage = Path.Combine(target, ".zone-coop-setup-" + Guid.NewGuid().ToString("N"));
            try { var source = Stage(stage); Commit(source, target, Path.Combine(stage, "backup"), null); }
            catch (Exception error) { throw new IOException("Встановлення не завершене. Папку відновлення збережено: " + stage + "\n" + error.Message, error); }
            DeleteOwned(target, stage);
        }
        internal static void Shortcut(string target)
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell"); var shell = Activator.CreateInstance(shellType); object link = null;
            try
            {
                link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Zone Coop.lnk") });
                var type = link.GetType(); type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Path.Combine(target, "ZoneCoop.exe") }); type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { target }); type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { Path.Combine(target, "ZoneCoop.exe") + ",0" }); type.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            finally { if (link != null) Marshal.FinalReleaseComObject(link); Marshal.FinalReleaseComObject(shell); }
        }
        internal static void Verify(string output)
        {
            output = Path.GetFullPath(output); Directory.CreateDirectory(output); var stage = Path.Combine(output, "verify-stage-" + Guid.NewGuid().ToString("N")); var source = Stage(stage);
            var target = Path.Combine(output, "installed"); Commit(source, target, Path.Combine(output, "backup"), null);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories)) if (Hash(file) != Hash(Path.Combine(target, file.Substring(source.Length + 1)))) throw new Exception("Installed file differs.");
            var small = Path.Combine(output, "rollback-source"); var old = Path.Combine(output, "rollback-target"); Directory.CreateDirectory(small); Directory.CreateDirectory(old); File.WriteAllText(Path.Combine(small, "test.txt"), "new"); File.WriteAllText(Path.Combine(old, "test.txt"), "old"); File.WriteAllText(Path.Combine(old, "unrelated.txt"), "keep");
            try { Commit(small, old, Path.Combine(output, "rollback-backup"), delegate { throw new IOException("Injected commit failure"); }); throw new Exception("Rollback failure was not injected."); } catch (IOException) { }
            if (File.ReadAllText(Path.Combine(old, "test.txt")) != "old" || File.ReadAllText(Path.Combine(old, "unrelated.txt")) != "keep") throw new Exception("Rollback or unrelated files failed.");
            var unrelated = Path.Combine(output, "unrelated-folder"); Directory.CreateDirectory(unrelated); File.WriteAllText(Path.Combine(unrelated, "keep.txt"), "keep");
            try { ValidateTarget(unrelated); throw new Exception("Nonempty folder accepted."); } catch (IOException) { }
            if (InstallDirectory(output) != Path.Combine(output, "Zone Coop") || InstallDirectory(Path.Combine(output, "Zone Coop")) != Path.Combine(output, "Zone Coop") || InstallDirectory(target) != target) throw new Exception("Automatic setup subfolder failed.");
            var serializer = new JavaScriptSerializer(); File.WriteAllText(Path.Combine(output, "setup-result.json"), serializer.Serialize(new { version = LauncherVersion, game = GameVersion, signature = "valid", installedFiles = Directory.GetFiles(source, "*", SearchOption.AllDirectories).Length, rollbackPassed = true, unrelatedFolderRefused = true, noNetwork = true }));
            DeleteOwned(output, stage);
        }
    }
}
