using System.Drawing.Drawing2D;

namespace ZoneCoop;
internal static class SurfacePainting
{
    private static Bitmap? _scene;
    public static Point Origin(Control control)
    {
        var point = Point.Empty;
        for (var current = control; current is not Form && current.Parent is not null; current = current.Parent) point.Offset(current.Left, current.Top);
        return point;
    }
    public static void Paint(Control control, Graphics graphics, bool includeSelf = false)
    {
        if (control.FindForm() is not MainForm form) { using var fill = new SolidBrush(Color.FromArgb(15, 20, 19)); graphics.FillRectangle(fill, control.ClientRectangle); return; }
        if (form.ClientSize.Width < 1 || form.ClientSize.Height < 1) return;
        if (_scene is null || _scene.Size != form.ClientSize)
        {
            _scene?.Dispose(); _scene = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using var canvas = Graphics.FromImage(_scene); Artwork.Scene(canvas, new Rectangle(Point.Empty, _scene.Size));
        }
        var origin = Origin(control); graphics.DrawImage(_scene, control.ClientRectangle, new Rectangle(origin, control.ClientSize), GraphicsUnit.Pixel);
        var ancestors = new Stack<Control>(); for (Control? parent = includeSelf ? control : control.Parent; parent is not null && parent is not Form; parent = parent.Parent) ancestors.Push(parent);
        var saved = graphics.Save(); graphics.TranslateTransform(-origin.X, -origin.Y); graphics.SmoothingMode = SmoothingMode.AntiAlias;
        while (ancestors.Count > 0) if (ancestors.Pop() is GlassPanel glass)
        {
            var position = Origin(glass); using var path = BrandArt.Rounded(new RectangleF(position.X + .5f, position.Y + .5f, Math.Max(1, glass.Width - 1), Math.Max(1, glass.Height - 1)), 12 * glass.DeviceDpi / 96f);
            using var fill = new SolidBrush(Color.FromArgb(225, 17, 26, 22)); using var edge = new Pen(Color.FromArgb(75, 139, 158, 137)); graphics.FillPath(fill, path); graphics.DrawPath(edge, path);
        }
        graphics.Restore(saved);
    }
}
internal class SurfacePanel : Panel
{
    public SurfacePanel() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
}
internal sealed class SurfaceGrid : TableLayoutPanel
{
    public SurfaceGrid() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
}
internal sealed class SurfaceFlow : FlowLayoutPanel
{
    public SurfaceFlow() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
}
internal sealed class SurfaceLabel : Label
{
    public SurfaceLabel() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); }
    protected override void OnPaintBackground(PaintEventArgs e) => SurfacePainting.Paint(this, e.Graphics);
}
