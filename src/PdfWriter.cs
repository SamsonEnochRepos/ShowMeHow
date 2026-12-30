using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;

namespace ShowMeHow;

/// <summary>
/// Writes a guide as an A4 PDF. Each page is drawn as a picture, because Windows' own text
/// drawing handles every script (Hindi, Arabic...) without embedding fonts. The button is a real link.
/// </summary>
static class PdfWriter
{
    const int W = 1654, H = 2339, Margin = 130; // A4 at 200 dots per inch
    const int Bottom = H - Margin, Inner = W - 2 * Margin;
    const float Points = 72f / 200;

    /// <summary>How thick the box is drawn on a page. The guide window uses this and Zoom to look the same.</summary>
    public const float MarkScale = 1.2f;
    public static float Zoom(Size picture) => Math.Min(Math.Min((float)Inner / picture.Width, 860f / picture.Height), 1.5f);

    /// <summary>What page 1 says about the live guide: how to open the one beside the PDF, and what to do with a downloaded one.</summary>
    public static (string Open, string Download) Intro(string? program, bool link) =>
        (program == null ? "" : $"Open \"{program}\" in the same folder as this PDF, then press Start. Keep the file \"{Package.StepsFile}\" beside it. Nothing gets installed.",
         !link ? "" : $"{(program == null ? "" : "No program beside this PDF? Download it with the button. ")}If it arrives as a zip, right-click it and choose \"Extract All\" first. Then open {(program == null ? "the program" : $"\"{program}\"")} and press Start.");

    public static void Write(string path, string title, IReadOnlyList<Shot> shots, Uri? link = null, string? program = null)
    {
        var pages = new List<byte[]>();
        var button = Rectangle.Empty;
        using var page = new Bitmap(W, H, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(page);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.Clear(Color.White);
        using Font big = Make(64, FontStyle.Bold), heading = Make(38, FontStyle.Bold), body = Make(32), small = Make(26);
        int y = Margin;

        void Text(string text, Font font, Brush brush, int after)
        {
            int height = Measure(g, text, font);
            if (y + height > Bottom) NewPage();
            g.DrawString(text, font, brush, new RectangleF(Margin, y, Inner, height + 4));
            y += height + after;
        }

        void NewPage()
        {
            g.DrawString($"{pages.Count + 1}", small, Brushes.Gray, W / 2f, H - Margin + 40);
            pages.Add(Jpeg(page));
            g.Clear(Color.White);
            y = Margin;
        }

        Text(title, big, Brushes.Black, 40);
        if (link != null || program != null)
        {
            Text("There are two ways to do this. Pick one:", body, Brushes.Black, 40);
            Text("1. Let arrows on your screen show you (Windows PC)", heading, Brushes.Black, 20);
            var (open, download) = Intro(program, link != null);
            if (open != "") Text(open, body, Brushes.Black, 24);
            if (link != null)
            {
                button = new Rectangle(Margin, y, 620, 100);
                g.FillRectangle(Brushes.OrangeRed, button);
                using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("Download live guide", heading, Brushes.White, button, centre);
                y += 125;
                Text(download, body, Brushes.Black, 14);
            }
            Text("Continue only if you trust the person who sent this. Otherwise, use the pictures below.", small, Brushes.DimGray, 50);
            Text("2. Follow the pictures", heading, Brushes.Black, 40);
        }

        for (int i = 0; i < shots.Count; i++)
        {
            var text = $"Step {i + 1}: {shots[i].Step.Instruction}";
            int textHeight = Measure(g, text, heading);
            if (shots[i].Png is not { } png) { Text(text, heading, Brushes.Black, 60); continue; }

            using var image = Pictures.Decode(png);
            float zoom = Zoom(image.Size);
            var size = new Size((int)(image.Width * zoom), (int)(image.Height * zoom));
            if (y + textHeight + 24 + size.Height > Bottom && y > Margin) NewPage(); // keep the words with their picture
            Text(text, heading, Brushes.Black, 24);
            var area = new Rectangle(Margin, y, size.Width, size.Height);
            g.DrawImage(image, area);
            g.DrawRectangle(Pens.Silver, area);
            var m = shots[i].Mark;
            g.SetClip(Rectangle.Inflate(area, 12, 12));
            Mark.Draw(g, Rectangle.Round(new RectangleF(area.X + m.X * zoom, area.Y + m.Y * zoom, m.Width * zoom, m.Height * zoom)), area, MarkScale, 0, shots[i].Style);
            g.ResetClip();
            y += size.Height + 70;
        }
        NewPage();

        var temp = path + ".tmp"; // so a failure never leaves a broken PDF behind
        try
        {
            using (var file = File.Create(temp)) Assemble(file, title, pages, link, button);
            File.Copy(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    static Font Make(int pixels, FontStyle style = FontStyle.Regular) => new("Segoe UI", pixels, style, GraphicsUnit.Pixel);

    static int Measure(Graphics g, string text, Font font) => (int)Math.Ceiling(g.MeasureString(text, font, Inner).Height);

    static byte[] Jpeg(Bitmap page)
    {
        using var stream = new MemoryStream();
        using var options = new EncoderParameters(1);
        options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
        page.Save(stream, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), options);
        return stream.ToArray();
    }

    static void Assemble(Stream file, string title, List<byte[]> pages, Uri? link, Rectangle button)
    {
        var offsets = new List<long>();
        void Raw(string s) { var b = Encoding.ASCII.GetBytes(s); file.Write(b, 0, b.Length); }
        void Object(string dictionary, byte[]? stream = null)
        {
            offsets.Add(file.Position);
            Raw($"{offsets.Count} 0 obj\n{dictionary}\n");
            if (stream != null) { Raw("stream\n"); file.Write(stream, 0, stream.Length); Raw("\nendstream\n"); }
            Raw("endobj\n");
        }
        static string N(float pixels) => (pixels * Points).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        // Objects 1-3 are fixed, then three per page (page, drawing, picture), then the link.
        Raw("%PDF-1.4\n");
        Object("<< /Type /Catalog /Pages 2 0 R /ViewerPreferences << /DisplayDocTitle true >> >>");
        Object($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ", pages.Select((_, i) => $"{4 + i * 3} 0 R"))}] >>");
        Object($"<< /Producer (ShowMeHow) /Title <FEFF{string.Concat(Encoding.BigEndianUnicode.GetBytes(title).Select(b => b.ToString("X2")))}> >>");
        for (int i = 0; i < pages.Count; i++)
        {
            int id = 4 + i * 3;
            var annotations = i == 0 && link != null ? $" /Annots [{4 + pages.Count * 3} 0 R]" : "";
            Object($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(W)} {N(H)}] /Resources << /XObject << /P {id + 2} 0 R >> >> /Contents {id + 1} 0 R{annotations} >>");
            var draw = Encoding.ASCII.GetBytes($"q {N(W)} 0 0 {N(H)} 0 0 cm /P Do Q");
            Object($"<< /Length {draw.Length} >>", draw);
            Object($"<< /Type /XObject /Subtype /Image /Width {W} /Height {H} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {pages[i].Length} >>", pages[i]);
        }
        if (link != null)
        {
            var address = link.AbsoluteUri.Replace("\\", "%5C").Replace("(", "%28").Replace(")", "%29");
            Object($"<< /Type /Annot /Subtype /Link /Border [0 0 0] /Rect [{N(button.Left)} {N(H - button.Bottom)} {N(button.Right)} {N(H - button.Top)}] /A << /S /URI /URI ({address}) >> >>");
        }
        long table = file.Position;
        Raw($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Raw($"{o:0000000000} 00000 n \n");
        Raw($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 3 0 R >>\nstartxref\n{table}\n%%EOF\n");
    }
}
