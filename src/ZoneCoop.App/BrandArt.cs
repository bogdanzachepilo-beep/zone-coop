using System.Drawing.Drawing2D;

namespace ZoneCoop;

internal static class BrandArt
{
    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
    }
    public static void Draw(Graphics graphics, RectangleF bounds)
    {
        var saved = graphics.Save(); graphics.TranslateTransform(bounds.X, bounds.Y); graphics.ScaleTransform(bounds.Width / 100f, bounds.Height / 100f); graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = Rounded(new RectangleF(2, 2, 96, 96), 23);
        using var surface = new LinearGradientBrush(new Rectangle(0, 0, 100, 100), Color.FromArgb(42, 54, 45), Color.FromArgb(13, 22, 19), 55f);
        graphics.FillPath(surface, shape); using var edge = new Pen(Color.FromArgb(85, 111, 91), 1.5f); graphics.DrawPath(edge, shape);
        using var ring = new Pen(Color.FromArgb(220, 185, 116), 4.5f); graphics.DrawArc(ring, 20, 20, 60, 60, 47, 266);
        using var tip = new SolidBrush(Color.FromArgb(220, 185, 116)); graphics.FillPolygon(tip, [new(50, 11), new(43, 23), new(57, 23)]);
        using var flame = new GraphicsPath(); flame.StartFigure(); flame.AddBezier(51, 29, 56, 42, 72, 48, 63, 61); flame.AddBezier(63, 61, 58, 69, 39, 68, 36, 57); flame.AddBezier(36, 57, 32, 45, 43, 42, 51, 29); flame.CloseFigure(); graphics.FillPath(tip, flame);
        using var inner = new SolidBrush(Color.FromArgb(241, 239, 218)); using var core = new GraphicsPath(); core.AddBezier(51, 47, 50, 54, 43, 55, 47, 61); core.AddBezier(47, 61, 53, 67, 61, 59, 51, 47); graphics.FillPath(inner, core);
        using var wood = new Pen(Color.FromArgb(241, 239, 218), 3.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; graphics.DrawLine(wood, 38, 73, 61, 68); graphics.DrawLine(wood, 38, 68, 61, 73);
        graphics.Restore(saved);
    }
}
