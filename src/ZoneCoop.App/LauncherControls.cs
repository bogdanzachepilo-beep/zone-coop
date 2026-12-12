using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Diagnostics;
using System.ComponentModel;

namespace ZoneCoop;

internal static class Artwork
{
    public static readonly Image Background = LoadImage();
    private static Image LoadImage() { using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZoneCoop.background.png") ?? throw new IOException("Відсутній фон Zone Coop."); using var image = Image.FromStream(stream); return new Bitmap(image); }
    public static Icon Icon() { using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZoneCoop.app.ico") ?? throw new IOException("Відсутня іконка Zone Coop."); return new Icon(stream, 48, 48); }
    public static void Scene(Graphics g, Rectangle bounds, int darken = 0)
    {
        var scale = Math.Max((float)bounds.Width / Background.Width, (float)bounds.Height / Background.Height);
        var w = Background.Width * scale; var h = Background.Height * scale;
        g.DrawImage(Background, bounds.Right - w, bounds.Y + (bounds.Height - h) / 2, w, h);
        using var shade = new LinearGradientBrush(bounds, Color.FromArgb(115 + darken, 9, 17, 14), Color.FromArgb(15 + darken, 9, 17, 14), 0f); g.FillRectangle(shade, bounds);
    }
}
internal sealed class ScenePanel : SurfacePanel
{
    public ScenePanel() { DoubleBuffered = true; ResizeRedraw = true; }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
}
internal sealed class GlassPanel : SurfacePanel
{
    public GlassPanel() { SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); BackColor = Color.Transparent; }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics, true);
}
internal sealed class BrandMark : Control
{
    public BrandMark() { SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); BackColor = Color.Transparent; }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
    protected override void OnPaint(PaintEventArgs e) => BrandArt.Draw(e.Graphics, new RectangleF(0, 0, Width, Height));
}
internal sealed class LauncherButton : Button
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Primary { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Navigation { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Selected { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string Glyph { get; set; } = "";
    private bool _hover;
    public LauncherButton() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false; DoubleBuffered = true; Cursor = Cursors.Hand; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; SurfacePainting.Paint(this, g); g.SmoothingMode = SmoothingMode.AntiAlias; float dpi = DeviceDpi / 96f;
        var fill = Primary ? Color.FromArgb(220, 185, 116) : Selected ? Color.FromArgb(50, 65, 52) : _hover && Enabled ? Color.FromArgb(43, 57, 46) : Color.FromArgb(27, 39, 32);
        if (!Enabled) fill = Color.FromArgb(28, 34, 30);
        using var shape = BrandArt.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 8 * dpi); using var brush = new SolidBrush(fill); g.FillPath(brush, shape);
        using var edge = new Pen(Primary ? fill : Color.FromArgb(65, 88, 69)); if (!Navigation || Selected) g.DrawPath(edge, shape);
        var ink = !Enabled ? Color.FromArgb(110, 124, 112) : Primary ? Color.FromArgb(22, 28, 23) : Selected ? Color.FromArgb(230, 202, 143) : Color.FromArgb(217, 227, 216);
        int textX = (int)(14 * dpi); if (Glyph.Length > 0) { DrawGlyph(g, new RectangleF(14 * dpi, (Height - 20 * dpi) / 2, 20 * dpi, 20 * dpi), Glyph, ink); textX = (int)(45 * dpi); }
        var text = new Rectangle(textX, 1, Width - textX - (int)(12 * dpi), Height - 2);
        TextRenderer.DrawText(g, Text, Font, text, ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | (Navigation || Glyph.Length > 0 ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(5, 5, Width - 10, Height - 10), ink, fill);
    }
    private static void DrawGlyph(Graphics g, RectangleF bounds, string name, Color color)
    {
        var saved = g.Save(); g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 24, bounds.Height / 24); using var p = new Pen(color, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (name)
        {
            case "play": g.DrawPolygon(p, [new PointF(7, 4), new PointF(20, 12), new PointF(7, 20)]); break;
            case "download": g.DrawLines(p, [new PointF(5, 17), new PointF(5, 21), new PointF(20, 21), new PointF(20, 17)]); g.DrawLine(p, 12, 3, 12, 15); g.DrawLines(p, [new PointF(7, 11), new PointF(12, 16), new PointF(17, 11)]); break;
            case "settings": g.DrawEllipse(p, 4, 4, 16, 16); g.DrawEllipse(p, 9, 9, 6, 6); for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(p, 12 + (float)Math.Cos(a) * 9, 12 + (float)Math.Sin(a) * 9, 12 + (float)Math.Cos(a) * 11, 12 + (float)Math.Sin(a) * 11); } break;
            case "folder": g.DrawLines(p, [new PointF(3, 19), new PointF(3, 5), new PointF(10, 5), new PointF(13, 8), new PointF(21, 8), new PointF(21, 19), new PointF(3, 19)]); break;
            case "help": g.DrawEllipse(p, 3, 3, 18, 18); g.DrawArc(p, 8, 6, 8, 8, 205, 250); g.DrawLine(p, 12, 13, 12, 15); g.DrawEllipse(p, 11.5f, 18, 1, 1); break;
            case "desktop": g.DrawRectangle(p, 2, 4, 20, 13); g.DrawLine(p, 12, 17, 12, 21); g.DrawLine(p, 8, 21, 16, 21); g.DrawLine(p, 6, 13, 15, 7); g.DrawLines(p, [new PointF(10, 7), new PointF(15, 7), new PointF(15, 12)]); break;
            case "profile": g.DrawEllipse(p, 8, 3, 8, 8); g.DrawArc(p, 4, 14, 16, 14, 180, 180); break;
        }
        g.Restore(saved);
    }
}
internal sealed class LauncherProgress : Control
{
    private int _value;
    public event EventHandler? ValueChanged;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public int Value { get => _value; set { _value = Math.Clamp(value, 0, 100); Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty); } }
    public LauncherProgress() { DoubleBuffered = true; AccessibleRole = AccessibleRole.ProgressBar; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.FromArgb(42, 56, 45)); if (_value <= 0 || Width <= 0) return;
        using var fill = new LinearGradientBrush(ClientRectangle, Color.FromArgb(133, 161, 115), Color.FromArgb(220, 185, 116), 0f); e.Graphics.FillRectangle(fill, 0, 0, Width * _value / 100f, Height);
    }
}
internal sealed class StartupOverlay : Control
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private string _message = "Готуємо спільну Зону…";
    private float _reveal;
    private Bitmap? _workspace;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string Message { get => _message; set { _message = value; Invalidate(); } }
    public StartupOverlay() { DoubleBuffered = true; Dock = DockStyle.Fill; _timer.Tick += (_, _) => Invalidate(); _timer.Start(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.SetClip(ClientRectangle, CombineMode.Intersect);
        var form = FindForm(); var origin = form is null ? Point.Empty : form.PointToClient(PointToScreen(Point.Empty));
        Artwork.Scene(g, form is null ? ClientRectangle : new Rectangle(-origin.X, -origin.Y, form.ClientSize.Width, form.ClientSize.Height)); using var dim = new SolidBrush(Color.FromArgb(80, 9, 17, 14)); g.FillRectangle(dim, ClientRectangle);
        var dpi = DeviceDpi / 96f; float cx = Width / 2f, cy = Height / 2f - 40 * dpi;
        BrandArt.Draw(g, new RectangleF(cx - 43 * dpi, cy - 105 * dpi, 86 * dpi, 86 * dpi));
        using var title = new Font("Segoe UI", 26, FontStyle.Bold); using var body = new Font("Segoe UI", 10); using var detail = new Font("Segoe UI", 9);
        TextRenderer.DrawText(g, "ZONE COOP", title, new Rectangle(0, (int)(cy + 2 * dpi), Width, (int)(50 * dpi)), Color.FromArgb(238, 240, 222), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Message, body, new Rectangle((int)(cx - 330 * dpi), (int)(cy + 63 * dpi), (int)(660 * dpi), (int)(50 * dpi)), Color.FromArgb(187, 202, 184), TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        float width = 260 * dpi, x = cx - width / 2, y = cy + 126 * dpi; using var track = new SolidBrush(Color.FromArgb(65, 82, 66)); using var scan = new SolidBrush(Color.FromArgb(220, 185, 116)); g.FillRectangle(track, x, y, width, 3 * dpi);
        float phase = (float)(_elapsed.Elapsed.TotalSeconds % 1.8 / 1.8); g.FillRectangle(scan, x + (width - 52 * dpi) * phase, y, 52 * dpi, 3 * dpi);
        TextRenderer.DrawText(g, "Лаунчер " + Program.AppVersion + "  ·  G.A.M.M.A. / Zone Coop", detail, new Rectangle(0, Height - (int)(54 * dpi), Width, (int)(30 * dpi)), Color.FromArgb(148, 164, 146), TextFormatFlags.HorizontalCenter);
        if (_workspace is not null) { using var attr = new ImageAttributes(); var matrix = new ColorMatrix { Matrix33 = _reveal }; attr.SetColorMatrix(matrix); g.DrawImage(_workspace, ClientRectangle, 0, 0, _workspace.Width, _workspace.Height, GraphicsUnit.Pixel, attr); }
    }
    public async Task RevealAsync(Bitmap workspace)
    {
        _workspace = workspace; var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 380 && !IsDisposed) { float t = Math.Min(1, watch.ElapsedMilliseconds / 380f); _reveal = t * t * (3 - 2 * t); Invalidate(); await Task.Delay(16); }
        _timer.Stop(); Visible = false; _workspace.Dispose(); _workspace = null;
    }
    protected override void Dispose(bool disposing) { if (disposing) { _timer.Dispose(); _workspace?.Dispose(); } base.Dispose(disposing); }
}
