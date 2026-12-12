using System.Drawing.Imaging;
using ZoneCoop;
var output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
int[] sizes = [16, 24, 32, 48, 64, 128, 256]; var frames = new List<byte[]>();
foreach (int size in sizes)
{
    using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb); using var graphics = Graphics.FromImage(bitmap); graphics.Clear(Color.Transparent); BrandArt.Draw(graphics, new RectangleF(0, 0, size, size)); using var stream = new MemoryStream(); bitmap.Save(stream, ImageFormat.Png); frames.Add(stream.ToArray());
    if (size == 256) bitmap.Save(Path.Combine(output, "zone-coop-mark.png"), ImageFormat.Png);
}
using (var writer = new BinaryWriter(File.Create(Path.Combine(output, "zone-coop.ico"))))
{
    writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length); uint offset = (uint)(6 + sizes.Length * 16);
    for (int i = 0; i < sizes.Length; i++) { writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)0); writer.Write((byte)0); writer.Write((ushort)1); writer.Write((ushort)32); writer.Write((uint)frames[i].Length); writer.Write(offset); offset += (uint)frames[i].Length; }
    foreach (var bytes in frames) writer.Write(bytes);
}
Console.WriteLine("Original Zone Coop mark and seven-size Windows icon created.");
