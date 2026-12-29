using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ShowMeHow;

/// <summary>Checks guide files, zips, covering and PDFs. Needs no mouse and opens no windows.</summary>
static class FileTest
{
    static int _failed;

    static void Check(string what, bool ok)
    {
        if (!ok) _failed++;
        Console.WriteLine($"  {(ok ? "ok    " : "FAILED")} {what}");
    }

    /// <summary>Keeps the files if a folder is given, so a person can look at them.</summary>
    public static int Run(string? keep)
    {
        var folder = Directory.CreateDirectory(keep ?? Path.Combine(Path.GetTempPath(), "showmehow-test-" + Guid.NewGuid().ToString("N"))).FullName;
        string At(string name) => Path.Combine(folder, name);
        try
        {
            var button = new ElementInfo("btn", "Save \"it\" <now>", "ControlType.Button", "Button");
            var click = new Step("app", new("", "नमस्ते", "ControlType.Window", "Win"), "app", button, new() { new("p", "", "ControlType.Pane", "") });
            var guide = new Guide(2, new() { click, click with { Kind = StepKind.DoubleClick }, click with { Kind = StepKind.RightClick, Text = "Custom" }, Step.Unnamed(StepKind.Note, "अपना नाम लिखें") }) { Title = "प्रिंटर कैसे जोड़ें / test" };

            guide.Save(At("new.guide"));
            var back = Guide.Load(At("new.guide"));
            Check("a guide survives saving and loading", back.ToJson() == guide.ToJson() && back.Steps[3].Text == "अपना नाम लिखें" && back.Steps[1].Kind == StepKind.DoubleClick);

            File.WriteAllText(At("old.guide"), """{"Version": 1, "Steps": [{"Process": "a", "Window": {"Id": "", "Name": "W", "Type": "T", "Class": "C"}, "WindowProcess": "a", "Target": {"Id": "x", "Name": "Go", "Type": "ControlType.Button", "Class": ""}, "Parents": []}]}""");
            Check("guides from the first version still load", Guide.Load(At("old.guide")).Steps[0] is { Kind: StepKind.Click, CanPoint: true, Instruction: "Click \"Go\"" });

            foreach (var bad in new[] { "", "{", "[]", "null", "{\"Version\":2}", "{\"Version\":2,\"Steps\":[]}", "{\"Version\":2,\"Steps\":[5]}", "{\"Version\":2,\"Steps\":[{}]}", "{\"Version\":99,\"Steps\":[]}", "{\"Version\":\"x\",\"Steps\":[]}" })
            {
                File.WriteAllText(At("bad.guide"), bad);
                bool clear = false;
                try { Guide.Load(At("bad.guide")); } catch (InvalidDataException) { clear = true; }
                Check($"damaged guide is refused: {bad}", clear);
            }

            Package.Create(At("live.zip"), guide);
            ZipFile.ExtractToDirectory(At("live.zip"), At("live"));
            Check("the zip holds only the program and the steps", Directory.GetFiles(At("live")).Select(Path.GetFileName).OrderBy(n => n).SequenceEqual(new[] { Package.ExeFile, Package.StepsFile }));
            Check("the program in the zip is an exact copy", File.ReadAllBytes(Path.Combine(At("live"), Package.ExeFile)).SequenceEqual(File.ReadAllBytes(Package.ThisExe)));
            Check("the steps in the zip load", Guide.Load(Path.Combine(At("live"), Package.StepsFile)).Title == guide.Title);

            var temp = Path.GetTempPath();
            Check("opening inside a zip is noticed", Package.OpenedInsideZip(Path.Combine(temp, @"abc_live.zip.def\ShowMeHow.exe")) && !Package.OpenedInsideZip(@"C:\Users\x\Downloads\live.zip\ShowMeHow.exe") && !Package.OpenedInsideZip(Path.Combine(temp, @"x\ShowMeHow.exe")));
            Check("titles make safe file names", Package.SafeName("a/b:c?") == "a b c" && Package.SafeName(" .. ") == "My guide" && Package.SafeName(new string('x', 300)).Length == 80);
            Check("only https links are accepted", ReviewForm.ParseLink(" https://example.com/a?b=(1) ") != null && new[] { "", "example.com", "http://example.com", "file:///c:/x.exe", "javascript:alert(1)" }.All(l => ReviewForm.ParseLink(l) == null));

            var png = Sample();
            var covered = ReviewForm.Cover(png, new Rectangle(100, 100, 200, 50));
            using (var image = ReviewForm.Decode(covered))
                Check("covered areas are really gone", Enumerable.Range(100, 200).All(x => Enumerable.Range(100, 50).All(y => image.GetPixel(x, y).ToArgb() == Color.Black.ToArgb())) && image.GetPixel(99, 100).ToArgb() != Color.Black.ToArgb());

            var shots = guide.Steps.Select((s, i) => new Shot { Step = s, Png = i == 3 ? null : covered, Mark = i == 1 ? new(1100, 690, 90, 28) : new(500, 300, 160, 40) }).ToList();
            PdfWriter.Write(At("with link.pdf"), guide.Title, shots, new Uri("https://example.com/live.zip?id=(1)"));
            PdfWriter.Write(At("no link.pdf"), "Pictures only", shots, null);
            string pdf = Read(At("with link.pdf")), plain = Read(At("no link.pdf"));
            Check("the PDF has a link to the live guide", pdf.Contains("/URI (https://example.com/live.zip?id=%281%29)") && !plain.Contains("/URI"));
            Check("the PDF carries no attachments", !pdf.Contains("/EmbeddedFile") && !pdf.Contains("/Launch") && !pdf.Contains("/JavaScript"));
            Check("the PDF's index is correct", IndexIsRight(pdf) && IndexIsRight(plain));
            Check("the PDF page count is correct", Regex.Matches(pdf, "/Type /Page ").Count == int.Parse(Regex.Match(pdf, @"/Count (\d+)").Groups[1].Value));
            PdfWriter.Write(At("long.pdf"), string.Join(" ", Enumerable.Repeat("long title", 40)), Enumerable.Repeat(shots[0], 30).ToList(), null);
            Check("a 30-step guide is written", IndexIsRight(Read(At("long.pdf"))));
        }
        finally { if (keep == null) Directory.Delete(folder, true); else Console.WriteLine($"  Files are in {folder}"); }
        Console.WriteLine(_failed == 0 ? "All file checks passed." : $"{_failed} file checks FAILED.");
        return _failed == 0 ? 0 : 1;
    }

    static string Read(string path) => Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(path)); // one character per byte

    static bool IndexIsRight(string pdf)
    {
        int table = int.Parse(Regex.Match(pdf, @"startxref\n(\d+)").Groups[1].Value);
        var offsets = Regex.Matches(pdf.Substring(table), @"(\d{10}) 00000 n").Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).ToList();
        return pdf.Substring(table, 4) == "xref" && offsets.Count > 3 && offsets.Select((o, i) => string.CompareOrdinal(pdf, o, $"{i + 1} 0 obj", 0, $"{i + 1} 0 obj".Length) == 0).All(x => x);
    }

    static byte[] Sample()
    {
        using var image = new Bitmap(1200, 720);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(Color.AliceBlue);
            for (int i = 0; i < 12; i++) g.DrawString($"Sample window text, line {i}", SystemFonts.DefaultFont, Brushes.Navy, 60, 40 + i * 50);
        }
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
