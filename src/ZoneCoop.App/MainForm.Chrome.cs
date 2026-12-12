using System.Runtime.InteropServices;
namespace ZoneCoop;
internal sealed partial class MainForm
{
    private Panel BuildChrome()
    {
        var chrome = ClearPanel(); var mark = new BrandMark { Size = new Size(23, 23), Location = new Point(18, 9) }; chrome.Controls.Add(mark);
        var title = TextLabel("Zone Coop", 9, Color.FromArgb(201, 216, 198)); title.Location = new Point(51, 11); chrome.Controls.Add(title);
        var commands = new SurfaceFlow { Dock = DockStyle.Right, Width = 144, BackColor = Color.Transparent, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
        var minimize = ChromeButton("—", "Згорнути"); var maximize = ChromeButton("□", "Розгорнути / відновити"); var close = ChromeButton("×", "Закрити");
        commands.Controls.Add(minimize); commands.Controls.Add(maximize); commands.Controls.Add(close); chrome.Controls.Add(commands);
        minimize.Click += (_, _) => WindowState = FormWindowState.Minimized; maximize.Click += (_, _) => ToggleMaximize(); close.Click += (_, _) => Close();
        foreach (var control in new Control[] { chrome, title, mark }) { control.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero); } }; control.DoubleClick += (_, _) => ToggleMaximize(); }
        return chrome;
    }
    private static LauncherButton ChromeButton(string text, string accessible) => new() { Text = text, AccessibleName = accessible, Navigation = true, Width = 48, Height = 40, Margin = Padding.Empty, Font = new Font("Segoe UI", 12) };
    private void ToggleMaximize() { MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0083) { message.Result = IntPtr.Zero; return; }
        base.WndProc(ref message); if (message.Msg != 0x0084 || WindowState != FormWindowState.Normal) return;
        long packed = message.LParam.ToInt64(); var point = PointToClient(new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff))); int edge = Math.Max(5, DeviceDpi * 6 / 96);
        bool left = point.X < edge, right = point.X >= ClientSize.Width - edge, top = point.Y < edge, bottom = point.Y >= ClientSize.Height - edge;
        int hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 1;
        if (hit != 1) message.Result = new IntPtr(hit);
    }
    protected override CreateParams CreateParams { get { var parameters = base.CreateParams; parameters.Style |= 0x00040000 | 0x00010000 | 0x00020000; parameters.ExStyle |= 0x02000000; return parameters; } }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (!IsDisposed) { PerformLayout(); Invalidate(true); } }
    protected override void OnPaintBackground(PaintEventArgs e) { if (ClientSize.Width > 0 && ClientSize.Height > 0) SurfacePainting.Paint(this, e.Graphics); }
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr word, IntPtr longWord);
}
