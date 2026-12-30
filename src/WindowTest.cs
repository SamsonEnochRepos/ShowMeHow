using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ShowMeHow;

/// <summary>Saves pictures of the guide and settings windows, light and dark, so a person can check them. Uses no mouse and keeps the windows off the screen.</summary>
static class WindowTest
{
    sealed class NoTray : IShortcutOwner
    {
        public bool Paused;
        public bool ShortcutWorks => true;
        public bool UseShortcut(Shortcut shortcut) => shortcut.Key != System.Windows.Forms.Keys.F8; // as if another program had F8
        public void PauseShortcut(bool pause) => Paused = pause;
        public void StartRecording() { }
    }

    public static List<Shot> SampleShots()
    {
        var png = FileTest.Sample();
        Step Click(string text) => Step.Unnamed(StepKind.Click, text);
        return new()
        {
            new() { Step = Click("Press the Windows key, then click \"Settings\""), Png = png, Mark = new(500, 300, 160, 40) },
            new() { Step = Click("On youtube.com, search for \"how to add a printer in Windows 11\", then press Enter"), Png = png, Mark = new(60, 40, 300, 50), Style = new() { Color = "#2563EB", Shape = MarkShape.Rounded, Line = LineSize.Thick, Arrow = ArrowSide.Right } },
            new() { Step = Step.Unnamed(StepKind.Note, "Type your name") },
            new() { Step = Click("Click the highlighted spot"), Png = png, Mark = new(0, 0, 1200, 720), Style = new() { Color = "#16A34A" } },
        };
    }

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var file = Settings.FilePath;
        Settings.FilePath = Path.Combine(folder, "settings.json"); // so the person's own settings stay as they are
        try
        {
            foreach (var look in new[] { Look.Light, Look.Dark })
            {
                Settings.Change(new Settings { Look = look });
                Save(new ReviewWindow(SampleShots()), $"guide-{look}", null);
                Save(new ReviewWindow(SampleShots()), $"guide-{look}-small", w => { w.Width = w.MinWidth; w.Height = w.MinHeight; ((ListBox)w.FindName("Steps")).SelectedIndex = 1; });
                Save(new SettingsWindow(new NoTray()), $"settings-{look}", null);
            }
        }
        finally { File.Delete(Settings.FilePath); Settings.FilePath = file; }
        Console.WriteLine($"Pictures are in {folder}");
        return 0;

        void Save(Window window, string name, Action<Window>? prepare)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000;
            window.ShowActivated = window.ShowInTaskbar = false;
            prepare?.Invoke(window);
            window.Show();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); // until it has been laid out and drawn
            var root = (FrameworkElement)window.Content;
            var picture = new DrawingVisual();
            using (var dc = picture.RenderOpen())
            {
                var all = new Rect(0, 0, root.ActualWidth + root.Margin.Left + root.Margin.Right, root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
                dc.DrawRectangle(window.Background, null, all);
                dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all }, null, all);
                var bitmap = new RenderTargetBitmap((int)all.Width, (int)all.Height, 96, 96, PixelFormats.Pbgra32);
                dc.Close();
                bitmap.Render(picture);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(folder, name + ".png"));
                png.Save(stream);
            }
            if (window is ReviewWindow review) review.Discard(); else window.Close();
        }
    }

    /// <summary>Uses the real mouse and keyboard on both windows, with temporary settings and a temporary guide folder.</summary>
    public static int RunEdit(string folder)
    {
        for (int i = 0; Native.IdleSeconds() < 4; i++)
        {
            if (i > 20) { Console.WriteLine("Test skipped: the PC is in use"); return 4; }
            Thread.Sleep(250);
        }
        folder = Directory.CreateDirectory(folder).FullName;
        var guides = Directory.CreateDirectory(Path.Combine(folder, "guides")).FullName;
        var (file, run) = (Settings.FilePath, Startup.RunKey);
        const string root = @"Software\ShowMeHow-selftest-edit";
        Settings.FilePath = Path.Combine(folder, "settings.json");
        Startup.RunKey = root + @"\Run";
        Settings.Change(new Settings { Folder = guides, Look = Look.Dark });
        ReviewWindow.OpensFolder = false;
        Native.GetCursorPos(out var mouse);

        int failed = 0;
        void Check(string what, bool ok) { if (!ok) failed++; Console.WriteLine($"  {(ok ? "ok    " : "FAILED")} {what}"); }
        var tray = new NoTray();
        var shots = SampleShots();
        var (first, second) = (shots[0], shots[1]);
        var review = new ReviewWindow(shots);
        TrayApp.Show(review);
        SettingsWindow? settings = null;

        T Ui<T>(Func<T> get) => review.Dispatcher.Invoke(get, DispatcherPriority.ApplicationIdle);
        POINT Screen(FrameworkElement e, double x, double y) => Ui(() => { var p = e.PointToScreen(new System.Windows.Point(x, y)); return new POINT { X = (int)p.X, Y = (int)p.Y }; });
        void To(POINT p)
        {
            if (Native.ProcessAt(p) != System.Diagnostics.Process.GetCurrentProcess().Id) throw new InvalidOperationException("another window is in the way");
            Native.SetCursorPos(p.X, p.Y);
            Thread.Sleep(40);
        }
        void Button(bool down) { Native.mouse_event(down ? 2u : 4u, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(60); }
        void Click(FrameworkElement e, double x = -1, double y = -1) { To(Screen(e, x < 0 ? e.ActualWidth / 2 : x, y < 0 ? e.ActualHeight / 2 : y)); Button(true); Button(false); Thread.Sleep(150); }
        void Drag(POINT from, POINT to)
        {
            To(from); Button(true);
            for (int i = 1; i <= 8; i++) To(new POINT { X = from.X + (to.X - from.X) * i / 8, Y = from.Y + (to.Y - from.Y) * i / 8 });
            Button(false); Thread.Sleep(200);
        }
        void Press(params byte[] keys)
        {
            static uint Arrow(byte k) => k is >= 0x25 and <= 0x28 ? 1u : 0; // otherwise they count as number-pad keys, which cancel Shift
            foreach (var k in keys) Native.keybd_event(k, 0, Arrow(k), UIntPtr.Zero);
            foreach (var k in keys.Reverse()) Native.keybd_event(k, 0, 2 | Arrow(k), UIntPtr.Zero);
            Thread.Sleep(120);
        }
        T Named<T>(Window w, string name) where T : class => Ui(() => (T)w.FindName(name));
        Button Labelled(Window w, string text) => Ui(() => All(w).OfType<Button>().First(b => (b.Content as string) == text));

        Exception? stopped = null;
        Task.Run(() =>
        {
            try
            {
                Thread.Sleep(800);
                var board = Named<PictureBoard>(review, "Board");
                POINT At(int x, int y) => Ui(() => { var p = board.PointToScreen(board.FromPicture(new System.Drawing.Point(x, y))); return new POINT { X = (int)Math.Round(p.X), Y = (int)Math.Round(p.Y) }; });
                static bool Near(Rectangle a, Rectangle b) => Math.Abs(a.X - b.X) < 5 && Math.Abs(a.Y - b.Y) < 5 && Math.Abs(a.Right - b.Right) < 5 && Math.Abs(a.Bottom - b.Bottom) < 5;

                Drag(At(580, 320), At(680, 420));
                Check($"dragging moves the box {first.Mark}", Near(first.Mark, new(600, 400, 160, 40)));
                Drag(At(760, 440), At(860, 520));
                Check($"dragging a corner resizes it {first.Mark}", Near(first.Mark, new(600, 400, 260, 120)));
                Drag(At(100, 600), At(300, 660));
                Check($"dragging an empty area draws a new box {first.Mark}", Near(first.Mark, new(100, 600, 200, 60)));
                var box = first.Mark;
                Press(0x27); Press(0x27); Press(0x10, 0x28);
                Check($"arrow keys move and resize it {first.Mark}", first.Mark == new Rectangle(box.X + 2, box.Y, box.Width, box.Height + 1));
                Press(0x11, (byte)'Z');
                Check("one undo takes back all the arrow keys", first.Mark == box);
                Click(Named<Button>(review, "ResetBox"));
                Check("Reset box puts it back", first.Mark == new Rectangle(500, 300, 160, 40));

                var look = Named<StyleBar>(review, "Look");
                Click(Ui(() => (FrameworkElement)look.Swatches.Children[3]));
                Click(Ui(() => (FrameworkElement)look.Shape)); Press(0x28); Press(0x28); Press(0x0D);
                Check($"colour and shape can be picked {first.Style.Color} {first.Style.Shape}", first.Style is { Color: "#16A34A", Shape: MarkShape.Ellipse });
                Click(Named<Button>(review, "ApplyAll"));
                Check("Apply to all steps copies the look, not the place", second.Style == first.Style && second.Mark == new Rectangle(60, 40, 300, 50));

                var png = first.Png;
                Click(Named<FrameworkElement>(review, "CoverTool"));
                Drag(At(400, 100), At(700, 200));
                using (var image = Pictures.Decode(first.Png!)) Check("dragging with the cover tool blacks out the area", image.GetPixel(550, 150).ToArgb() == System.Drawing.Color.Black.ToArgb() && first.Mark == new Rectangle(500, 300, 160, 40));
                Click(Named<Button>(review, "UndoButton"));
                Check("covering can be undone", first.Png == png);
                Click(Named<FrameworkElement>(review, "BoxTool"));

                var steps = Named<ListBox>(review, "Steps");
                POINT Card(int i) => Screen(Ui(() => (FrameworkElement)steps.ItemContainerGenerator.ContainerFromIndex(i)), 180, 35);
                Drag(Card(0), Card(2));
                Check($"dragging a step reorders the list, now at {Ui(() => steps.Items.Cast<StepCard>().ToList().FindIndex(c => c.Shot == first))}", Ui(() => ((StepCard)steps.Items[2]).Shot) == first && Ui(() => steps.SelectedIndex) == 2);

                Drag(Card(2), Card(0));
                Check("and dragging it back up works", Ui(() => ((StepCard)steps.Items[0]).Shot) == first);

                var title = Named<TextBox>(review, "GuideTitle");
                Click(title); Press(0x11, (byte)'A');
                foreach (var c in "PRINTER") Press((byte)c);
                Check("the title can be typed", string.Equals(Ui(() => title.Text), "printer", StringComparison.OrdinalIgnoreCase));
                Click(Named<CheckBox>(review, "Live"), 40);
                Click(Labelled(review, "Export"));
                for (int i = 0; i < 80 && !Ui(() => ((TextBlock)review.FindName("Status")).Text).StartsWith("Saved in"); i++) Thread.Sleep(100);
                var made = Directory.GetFiles(Path.Combine(guides, "printer")).Select(f => Path.GetFileName(f).ToLowerInvariant()).OrderBy(n => n, StringComparer.Ordinal);
                Check("Export makes one folder with everything", made.SequenceEqual(new[] { "printer.exe", "printer.pdf", "steps.guide" }));
                Ui(() => { review.Discard(); return 0; });

                Ui(() => { settings = new SettingsWindow(tray); TrayApp.Show(settings); return 0; });
                Thread.Sleep(600);
                Click(Named<CheckBox>(settings!, "StartWithWindows"), 40);
                Check("Start with Windows can be ticked", Startup.IsOn);
                var keys = Named<TextBox>(settings!, "Keys");
                Click(keys);
                bool paused = tray.Paused;
                Press(0x11, (byte)'K');
                Press(0x11, 0x10, 0x77);
                Check("shortcuts that are risky or taken are refused", paused && Settings.Load().Shortcut == Shortcut.Default);
                Press(0x11, 0x10, 0x78);
                Check($"a new shortcut is kept {Settings.Load().Shortcut}", Settings.Load().Shortcut.ToString() == "Ctrl+Shift+F9" && !tray.Paused && Ui(() => keys.Text) == "Ctrl+Shift+F9");
                Click(Named<FrameworkElement>(settings!, "LookLight"));
                Check("the appearance changes at once", Settings.Load().Look == Look.Light && Ui(() => ((SolidColorBrush)settings!.Background).Color.R) > 200);
                Click(Named<Button>(settings!, "FolderReset"));
                Check("the folder can be reset", Settings.Load().Folder == "");
            }
            catch (Exception e) { stopped = e; }
            finally { System.Windows.Forms.Application.Exit(); }
        });
        System.Windows.Forms.Application.Run();
        if (settings == null) review.Discard(); else settings.Close();
        Native.SetCursorPos(mouse.X, mouse.Y);
        (Settings.FilePath, Startup.RunKey) = (file, run);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false);
        if (stopped != null) { Console.WriteLine($"Test stopped: {stopped.Message}"); return 3; }
        Console.WriteLine(failed == 0 ? "All window checks passed." : $"{failed} window checks FAILED.");
        return failed == 0 ? 0 : 1;
    }

    static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in All(child)) yield return deeper;
        }
    }
}
