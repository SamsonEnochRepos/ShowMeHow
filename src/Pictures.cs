using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace ShowMeHow;

static class Pictures
{
    /// <summary>Paints a solid block into the picture itself. A blur could sometimes be reversed.</summary>
    public static byte[] Cover(byte[] png, Rectangle area)
    {
        using var image = Decode(png);
        using (var g = Graphics.FromImage(image)) g.FillRectangle(Brushes.Black, area);
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public static Bitmap Decode(byte[] png)
    {
        using var stream = new MemoryStream(png);
        using var image = Image.FromStream(stream);
        return new Bitmap(image); // a copy, so the stream can be closed
    }
}
