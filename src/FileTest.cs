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

            CheckShell();
            CheckWeb();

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

    /// <summary>Uses what Windows 11 really reported for the Start menu and Search.</summary>
    static void CheckShell()
    {
        static PanelItem Item(string id, string name, string type, string style, int x, int y, int w, int h, bool selected = false) =>
            new(Shell.Clean(new(id, name, "ControlType." + type, style)), new Rectangle(x, y, w, h), selected);

        var start = new Panel { Process = "StartMenuExperienceHost", Title = "Start", Items = new()
        {
            Item("AppsList", "", "List", "GridView", 403, 219, 832, 736),
            Item("PinnedList", "Pinned", "List", "GridView", 435, 283, 772, 252),
            Item("tile-W~C:\\Users\\someone\\app.exe", "Herdr", "ListItem", "GridViewItem", 627, 451, 96, 84),
            Item("tile-P~windows.immersivecontrolpanel", "Settings", "ListItem", "GridViewItem", 1011, 283, 96, 84),
            Item("", "Productivity category with 22 Items, Firefox, File Explorer", "ListItem", "GridViewItem", 467, 791, 156, 164),
            Item("W~308046B0AF4A39CB", "Firefox, New", "Button", "Button", 477, 801, 68, 68),
            Item("RecommendedItemRoot3", "Plan. 7m ago. C:\\.\\Private\\Plan.", "ListItem", "GridViewItem", 455, 663, 236, 56),
        } };
        var settings = start.At(new Point(1060, 325));
        Check("a Start menu click boxes only the app", settings is { Label: "Settings", Bounds: { X: 1011, Y: 283, Width: 96, Height: 84 } });
        Check("an app inside a Start menu group is chosen over the group", start.At(new Point(500, 830))?.Label == "Firefox");
        Check("the gap between apps is not a target", start.At(new Point(420, 600)) == null);
        Check("Start menu names keep no paths", start.Items.All(i => !i.Info.Id.Contains("Users") && !i.Info.Name.Contains("Private")) && start.At(new Point(500, 690))?.Label == "Plan");
        Check("Start menu wording", Shell.ClickText(null, start, settings!, StepKind.Click) == "Click \"Settings\""
            && Shell.ClickText("Press the Windows key", start, settings!, StepKind.Click) == "Press the Windows key, then click \"Settings\""
            && Shell.ClickText(null, start, settings!, StepKind.RightClick) == "Right-click \"Settings\"");

        var search = new Panel { Process = "SearchHost", Title = "Search", HasQuery = true, Items = new()
        {
            Item("SearchTextBox", "Search box", "Edit", "RichEditBox", 576, 171, 768, 32),
            Item("", "Find results in AppsApps", "ListItem", "MouseHoverTooltip", 649, 214, 61, 44),
            Item("l1scope1", "Apps", "Button", "scope-tile focusable", 649, 214, 61, 44, true),
            Item("userProfileButton", "someone@example.com", "Button", "scope-tile", 1226, 214, 40, 44),
            Item("C:\\Program Files\\Notepad.exe", "\uE8A7 notepad, Run command, Press right to switch preview", "ListItem", "suggestion cf selectable selected ", 566, 314, 325, 56, true),
            Item("PPNotepad", "\uE8A7 Notepad, App, Press right to view options", "ListItem", "suggestion cf selectable", 566, 414, 325, 56),
        } };
        Check("Enter in Search uses the selected result", Shell.EnterText("Press the Windows key", search.Selected) == "Press the Windows key, search for \"notepad\", then press Enter" && search.Selected!.Bounds.Y == 314);
        Check("a clicked search result is boxed and named", search.At(new Point(700, 440)) is { Bounds: { Y: 414, Height: 56 } } hit && Shell.ClickText(null, search, hit, StepKind.Click) == "Search for \"Notepad\", then click it");
        Check("a button around a list row is preferred", search.At(new Point(680, 230))?.Label == "Apps");
        Check("the account button's address is removed", search.Items[3].Info.Name == "");
        Check("Run box wording", Shell.RunText("Press Windows key + R", "notepad", true) == "Press Windows key + R, type \"notepad\", then press Enter" && Shell.RunText(null, "", false) == "In the Run box, type the command, then click \"OK\"");

        var typed = search.ToStep(search.SearchBox!, StepKind.Type, "Search");
        Check("a typing step survives saving", typed.CanPoint && new Guide(2, new() { typed }).ToJson().Contains("\"Kind\":\"Type\""));
        Check("the Start menu's list of hidden windows can be read", Shell.Find(typed) != null && Shell.Find(Step.Unnamed(StepKind.Click)) == null);
    }

    static void CheckWeb()
    {
        Check("websites are named simply", Web.SiteOf("https://www.youtube.com/watch?v=1") == "youtube.com" && Web.SiteOf("http://localhost:80/") == "localhost" && Web.SiteOf("file:///C:/Users/x/a.html") == "" && Web.SiteOf("edge://settings") == "" && Web.SiteOf("") == "");
        Check("web addresses lose anything that could be a sign-in code", Web.CleanTyped("https://www.example.com/a/?token=abc#x", true) == "example.com/a" && Web.CleanTyped("youtube.com", true) == "youtube.com" && Web.CleanTyped("localhost:80/?k=1", true) == "localhost:80");
        Check("searches are kept as typed", Web.CleanTyped("  what is c#?  ", true) == "what is c#?" && Web.CleanTyped("a/b?c", false) == "a/b?c");
        Check("email addresses and file paths are not kept", new[] { "someone@example.com", "https://me:pw@example.com/", "file:///C:/Users/me/x", @"C:\Users\me" }.All(t => Web.CleanTyped(t, true) == ""));
        Check("only search boxes are read", Web.IsSearch("", "Search", "") && Web.IsSearch("q", "", "") && Web.IsSearch("twotabsearchtextbox", "", "") && !Web.IsSearch("message", "Type a message", "edit") && !Web.IsSearch("", "Describe your research", "edit"));

        var box = new ElementInfo("", "Search", "ControlType.ComboBox", "");
        var step = new Step("msedge", new("", "YouTube", "ControlType.Window", "Chrome_WidgetWin_1"), "msedge", box, new()) { Kind = StepKind.Type, Site = "youtube.com" };
        var search = new SearchField(step, Rectangle.Empty, "cats", false, "youtube.com", "1", IntPtr.Zero);
        var address = search with { Value = "https://www.youtube.com/", IsAddressBar = true, Site = "" };
        Check("browser search wording", Web.EnterText(search) == "On youtube.com, search for \"cats\", then press Enter" && Web.EnterText(address) == "Type \"youtube.com\" in the address bar, then press Enter" && Web.EnterText(search with { Value = "a@b.co" }) == "On youtube.com, type your search, then press Enter");
        Check("browser click wording", Web.ClickText("youtube.com", null, "\n Shorts ", StepKind.Click) == "On youtube.com, click \"Shorts\"" && Web.ClickText("", null, "Shorts", StepKind.DoubleClick) == "Double-click \"Shorts\""
            && Web.ClickText("", search, "Search", StepKind.Click) == "On youtube.com, search for \"cats\", then click \"Search\"" && Web.ClickText("", null, "", StepKind.Click) == "Click the highlighted spot"
            && Web.ClickText("", null, string.Join(" ", Enumerable.Repeat("word", 60)), StepKind.Click).Length < 95);
        Check("the website survives saving", new Guide(2, new() { step }).ToJson().Contains("\"Site\":\"youtube.com\""));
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
