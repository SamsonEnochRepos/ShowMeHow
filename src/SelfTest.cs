using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace ShowMeHow;

/// <summary>
/// Records five real clicks in Windows Settings, then replays them under different conditions.
/// A step passes only if clicking where the arrow points opens the expected page.
/// It only opens pages, and refuses to click anything outside Settings.
/// </summary>
static class SelfTest
{
    // Button to click, and the page heading that proves the click went to the right place.
    static readonly (string Name, string Page)[] Route =
    {
        ("Personalization", "Personalization"), ("Taskbar", "Taskbar"), ("Back", "Personalization"),
        ("System", "System"), ("About", "About"),
    };

    static Point _cursor; // where the test left the mouse; anywhere else means a person moved it

    public static int Run(string? screenshots)
    {
        if (Window() != null) { Console.WriteLine("Close Windows Settings first, so the test does not disturb your page."); return 2; }
        Native.GetCursorPos(out var mouse);
        try
        {
            WaitForIdleMouse();
            Open();
            Console.WriteLine("Recording");
            using var ready = new ManualResetEventSlim();
            var driver = Task.Run(() =>
            {
                ready.Wait();
                foreach (var (name, page) in Route)
                {
                    var e = WaitFor(() => ByName(name)) ?? throw new Exception($"Test could not find {name}");
                    if (e.Current.IsOffscreen) ((ScrollItemPattern)e.GetCurrentPattern(ScrollItemPattern.Pattern)).ScrollIntoView();
                    Thread.Sleep(700);
                    Click(Centre(e));
                    if (!OnPage(page)) throw new Exception($"Test did not reach {page}");
                    Thread.Sleep(500);
                }
            });
            // If the driver fails, the recorder would wait forever for clicks.
            driver.ContinueWith(t => { Console.WriteLine(t.Exception!.InnerException!.Message); Close(); Environment.Exit(3); },
                TaskContinuationOptions.OnlyOnFaulted);
            var file = Path.Combine(Path.GetTempPath(), "showmehow-selftest.guide.json");
            Recorder.Record(Route.Length, ready.Set).Save(file);
            driver.Wait();
            var guide = Guide.Load(file); // goes through the file, as a shared guide would
            File.Delete(file);

            var results = new List<(string, int)>
            {
                ("Same window", Replay(guide, null, screenshots)),
                ("Moved and smaller window", Replay(guide, new Rectangle(300, 80, 1250, 800), screenshots)),
                ("Narrow window", Replay(guide, new Rectangle(500, 60, 620, 800), screenshots)),
                ("Other language (names hidden)", Replay(WithoutNames(guide), null, null)),
            };
            Console.WriteLine();
            foreach (var (name, passed) in results) Console.WriteLine($"{name,-32} {passed}/{Route.Length}");
            return results.Take(2).All(r => r.Item2 == Route.Length) ? 0 : 1;
        }
        catch (Exception e) { Console.WriteLine($"Test stopped, no result: {e}"); return 3; }
        finally { Close(); Native.SetCursorPos(mouse.X, mouse.Y); }
    }

    /// <summary>Tests only recognition: opens pages through UI Automation, so the mouse stays free.</summary>
    public static int RunWithoutMouse()
    {
        if (Window() != null) { Console.WriteLine("Close Windows Settings first."); return 2; }
        try
        {
            Open();
            var steps = new List<Step>();
            foreach (var (name, page) in Route)
            {
                var e = WaitFor(() => ByName(name)) ?? throw new Exception($"Test could not find {name}");
                if (e.Current.IsOffscreen) ((ScrollItemPattern)e.GetCurrentPattern(ScrollItemPattern.Pattern)).ScrollIntoView();
                Thread.Sleep(600);
                var c = Centre(e);
                var step = Finder.Capture(new POINT { X = c.X, Y = c.Y }) ?? throw new Exception($"Nothing captured for {name}");
                Console.WriteLine($"  recorded {step.Target.Name} [{step.Target.Type}] id=\"{step.Target.Id}\" in {step.Process}");
                steps.Add(step);
                Activate(e);
                if (!OnPage(page)) throw new Exception($"Test did not reach {page}");
                Thread.Sleep(300);
            }
            var guide = new Guide(1, steps);

            var results = new List<(string, int)>();
            foreach (var (label, g, bounds) in new (string, Guide, Rectangle?)[]
            {
                ("Same window", guide, null),
                ("Moved and smaller window", guide, new Rectangle(300, 80, 1250, 800)),
                ("Narrow window", guide, new Rectangle(500, 60, 620, 800)),
                ("Other language (names hidden)", WithoutNames(guide), null),
            })
            {
                Console.WriteLine(label);
                Close();
                Open();
                Resize(bounds);
                int passed = 0;
                for (int i = 0; i < g.Steps.Count; i++)
                {
                    var found = new FindResult(null, "");
                    var watch = Stopwatch.StartNew();
                    long took = 0;
                    var e = WaitFor(() =>
                    {
                        long start = watch.ElapsedMilliseconds;
                        found = Finder.Find(g.Steps[i]);
                        took = watch.ElapsedMilliseconds - start;
                        return found.Element;
                    }, 8);
                    bool hidden = e != null && WaitFor(() => Finder.VisibleRect(found).IsEmpty ? null : e, 8) == null;
                    if (e == null || hidden) { Console.WriteLine($"  {i + 1}. {Route[i].Name}: NOT POINTED AT ({(hidden ? "off screen" : found.Reason)})"); break; }
                    Activate(e);
                    bool ok = OnPage(Route[i].Page);
                    Console.WriteLine($"  {i + 1}. {Route[i].Name}: {(ok ? "correct" : "WRONG BUTTON")} ({found.Reason}, {took} ms)");
                    if (!ok) break;
                    passed++;
                    Thread.Sleep(300);
                }
                results.Add((label, passed));
            }
            Console.WriteLine();
            foreach (var (label, passed) in results) Console.WriteLine($"{label,-32} {passed}/{Route.Length}");
            return results.Take(2).All(r => r.Item2 == Route.Length) ? 0 : 1;
        }
        catch (Exception e) { Console.WriteLine($"Test stopped, no result: {e}"); return 3; }
        finally { Close(); }
    }

    /// <summary>Saves a picture of the arrow, including for a button that starts below the visible area.</summary>
    public static int RunArrow(string folder)
    {
        if (Window() != null) { Console.WriteLine("Close Windows Settings first."); return 2; }
        try
        {
            Open();
            Activate(WaitFor(() => ByName("System"))!);
            if (!OnPage("System")) throw new Exception("System page did not open");
            foreach (var name in new[] { "Personalization", "About" })
            {
                Resize(new Rectangle(300, 80, 1250, 800));
                var step = new Step("SystemSettings", Finder.Describe(Window()!), Finder.ProcessName(Window()!.Current.ProcessId),
                    Finder.Describe(WaitFor(() => ByName(name))!), new());
                int seen = 0;
                var before = Rectangle.Empty;
                using var stop = new CancellationTokenSource(10000);
                Player.Play(new Guide(1, new() { step }), stop.Token, (_, rect, _) =>
                {
                    seen = rect == before ? seen + 1 : 0;
                    before = rect;
                    if (seen != 3) return;
                    Capture(Path.Combine(folder, $"arrow-{name}.png"));
                    Console.WriteLine($"  {name}: arrow at {rect}");
                    stop.Cancel();
                });
                if (seen < 3) Console.WriteLine($"  {name}: NO ARROW");
            }
            return 0;
        }
        catch (Exception e) { Console.WriteLine($"Test stopped, no result: {e}"); return 3; }
        finally { Close(); }
    }

    static void Activate(AutomationElement e)
    {
        if (e.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) ((InvokePattern)invoke).Invoke();
        else ((SelectionItemPattern)e.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
    }

    static void Resize(Rectangle? bounds)
    {
        if (bounds is not { } b) return;
        var w = Window()!;
        ((WindowPattern)w.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Normal);
        Thread.Sleep(500);
        Native.MoveWindow((IntPtr)w.Current.NativeWindowHandle, b.X, b.Y, b.Width, b.Height, true);
        Thread.Sleep(700);
    }

    static int Replay(Guide guide, Rectangle? bounds, string? screenshots)
    {
        Console.WriteLine($"Replaying {(bounds is { } r ? $"at {r}" : "maximised")}");
        Close();
        WaitForIdleMouse();
        Open();
        Resize(bounds);

        int passed = 0, last = -1, seen = 0;
        var previous = Rectangle.Empty;
        using var stop = new CancellationTokenSource();
        using var timer = new Timer(_ => { Console.WriteLine("  gave up: no arrow for 12 seconds"); stop.Cancel(); }, null, 12000, Timeout.Infinite);
        Player.Play(guide, stop.Token, (i, rect, reason) =>
        {
            if (i == last) return;
            seen = rect == previous ? seen + 1 : 0; // wait for page animations to settle
            previous = rect;
            if (seen < 3) return;
            last = i;
            Console.WriteLine($"  arrow for {Route[i].Name} at {rect}, window at {Window()?.Current.BoundingRectangle}");
            if (screenshots != null) Capture(Path.Combine(screenshots, $"{bounds?.Width ?? 0}-{i + 1}.png"));
            Click(new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2));
            bool ok = OnPage(Route[i].Page);
            Console.WriteLine($"  {i + 1}. {Route[i].Name}: {(ok ? "correct" : "WRONG PAGE")} ({reason})");
            if (ok) passed++; else stop.Cancel();
            timer.Change(12000, Timeout.Infinite);
        });
        return passed;
    }

    static Guide WithoutNames(Guide g)
    {
        static ElementInfo Hide(ElementInfo e) => e with { Name = "" };
        return g with { Steps = g.Steps.Select(s => s with { Window = Hide(s.Window), Target = Hide(s.Target), Parents = s.Parents.Select(Hide).ToList() }).ToList() };
    }

    static void Open()
    {
        Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true })?.Dispose();
        var w = WaitFor(Window) ?? throw new Exception("Settings did not open");
        Thread.Sleep(1500);
        ((WindowPattern)w.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Maximized);
        Thread.Sleep(1000);
        // Keep other windows from covering Settings (topmost, without moving or resizing it).
        Native.SetWindowPos((IntPtr)w.Current.NativeWindowHandle, Native.TopMost, 0, 0, 0, 0, 0x1 | 0x2);
        Native.SetForegroundWindow((IntPtr)w.Current.NativeWindowHandle);
    }

    static void Close()
    {
        if (Window() is not { } w) return;
        var pattern = (WindowPattern)w.GetCurrentPattern(WindowPattern.Pattern);
        pattern.SetWindowVisualState(WindowVisualState.Maximized); // Settings remembers its size, so leave it as it was
        pattern.Close();
        for (int i = 0; i < 20 && Window() != null; i++) Thread.Sleep(200);
        Thread.Sleep(500);
    }

    static AutomationElement? Window() =>
        AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, "ApplicationFrameWindow"))
            .Cast<AutomationElement>().FirstOrDefault(w =>
            {
                try { return w.Current.Name == "Settings"; } catch (Exception e) when (Finder.WindowChanged(e)) { return false; }
            });

    static AutomationElement? ByName(string name) => Window()?.FindFirst(TreeScope.Descendants, new AndCondition(
        new PropertyCondition(AutomationElement.NameProperty, name),
        new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.AutomationIdProperty, "NavigationViewBackButton"))));

    /// <summary>The page heading is the last breadcrumb: a button (or text) with no ID and the page's name.</summary>
    static bool OnPage(string page) => WaitFor(() =>
    {
        var crumbs = Window()?.FindAll(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.AutomationIdProperty, ""),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))).Cast<AutomationElement>()
            .Where(e => Route.Any(r => r.Page == e.Current.Name)).ToList();
        return crumbs?.LastOrDefault() is { } last && last.Current.Name == page ? last : null;
    }) != null;

    static AutomationElement? WaitFor(Func<AutomationElement?> f, int tries = 25)
    {
        for (int i = 0; i < tries; i++)
        {
            try { if (f() is { } e) return e; } catch (Exception e) when (Finder.WindowChanged(e)) { }
            Thread.Sleep(200);
        }
        return null;
    }

    static Point Centre(AutomationElement e)
    {
        var r = e.Current.BoundingRectangle;
        return new Point((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
    }

    static void WaitForIdleMouse()
    {
        for (int still = 0, tries = 0; still < 12; tries++)
        {
            if (tries > 120) throw new Exception("the mouse is in use");
            Native.GetCursorPos(out var a);
            Thread.Sleep(250);
            Native.GetCursorPos(out var b);
            still = a.X == b.X && a.Y == b.Y ? still + 1 : 0;
            _cursor = new Point(b.X, b.Y);
        }
    }

    static void Click(Point p)
    {
        Native.GetCursorPos(out var now);
        if (now.X != _cursor.X || now.Y != _cursor.Y) throw new Exception("someone moved the mouse");
        var under = Finder.ProcessName(AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y)).Current.ProcessId);
        if (under is not ("SystemSettings" or "ApplicationFrameHost")) throw new Exception($"Refusing to click: {under} is in the way");
        Native.SetCursorPos(p.X, p.Y);
        _cursor = p;
        Native.mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        Native.mouse_event(4, 0, 0, 0, UIntPtr.Zero);
    }

    static void Capture(string path)
    {
        Thread.Sleep(300);
        var r = Window()!.Current.BoundingRectangle;
        using var bmp = new Bitmap((int)r.Width, (int)r.Height);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, bmp.Size);
        bmp.Save(path);
    }
}
