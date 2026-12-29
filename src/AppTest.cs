using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using Condition = System.Windows.Automation.Condition;

namespace ShowMeHow;

/// <summary>
/// Opens a new window of an app and checks whether its visible buttons can be found again.
/// Never uses the mouse, never saves names, and only presses the one menu button it is given.
/// </summary>
static class AppTest
{
    static readonly int Sample = int.TryParse(Environment.GetEnvironmentVariable("SMH_SAMPLE"), out var n) ? n : 30;

    record Probe(Step Step, Rect Offset);

    public static int Run(string process, string title, string opener, bool names, string exe, string[] args)
    {
        AutomationElement? window = null;
        try
        {
            // Someone using the PC would cover the test window, so start in a quiet moment.
            for (int i = 0; Environment.GetEnvironmentVariable("SMH_HIDDEN") == null && Native.IdleSeconds() < 4; i++)
            {
                if (i > 100) { Console.WriteLine("  Test skipped: the PC is in use"); return 4; }
                Thread.Sleep(250);
            }
            window = Open(process, title, exe, args);
            Place(window, 1250, 850);
            var probes = Check("Main window", new() { window }, window, names);
            if (opener != "-") Menu(process, opener, window, names);

            Close(window);
            window = Open(process, title, exe, args);
            Place(window, 1250, 850);
            Again("After restart", probes, window, true, names);
            Place(window, 950, 700);
            Again("Smaller window", probes, window, false, names);
            Console.WriteLine($"  (PC last used {Native.IdleSeconds():0} s before the end)");
            return 0;
        }
        catch (Exception e) { Console.WriteLine($"  Test stopped: {e.GetType().Name}: {e.Message}\n{string.Join("\n", (e.StackTrace ?? "").Split('\n').Take(4))}"); return 3; }
        finally { if (window != null) Close(window); }
    }

    /// <summary>Records each visible button, then checks that Find returns that exact button.</summary>
    static List<Probe> Check(string label, List<AutomationElement> roots, AutomationElement main, bool names)
    {
        var good = new List<Probe>();
        var bad = new List<string>();
        int tried = 0, right = 0, wrong = 0, unsure = 0, unrecorded = 0, covered = 0;
        var coverers = new HashSet<string>();
        var slowest = TimeSpan.Zero;
        var origin = main.Current.BoundingRectangle;

        foreach (var e in Pick(roots))
        {
            try
            {
                var r = e.Current.BoundingRectangle;
                if (!OnTop(main, r, out var by)) { covered++; coverers.Add(by); continue; }
                var step = Finder.Capture(new POINT { X = (int)(r.X + r.Width / 2), Y = (int)(r.Y + r.Height / 2) }, out var clicked);
                tried++;
                string what = names ? $"\"{e.Current.Name}\" [{Type(e)}]" : Type(e);
                if (step == null || clicked == null) { unrecorded++; bad.Add($"not recordable: {what}{(names ? " <- " + Chain(r) : "")}"); continue; }
                var watch = Stopwatch.StartNew();
                var found = Finder.Find(step);
                if (watch.Elapsed > slowest) slowest = watch.Elapsed;
                if (found.Element == null) { unsure++; bad.Add($"{found.Reason}: {what}"); }
                else if (Automation.Compare(found.Element, clicked))
                {
                    right++;
                    var c = clicked.Current.BoundingRectangle;
                    origin = main.Current.BoundingRectangle;
                    good.Add(new(step, new Rect(c.X - origin.X, c.Y - origin.Y, c.Width, c.Height)));
                }
                else { wrong++; bad.Add($"WRONG BUTTON: {what} at {r}, id \"{step.Target.Id}\", but found one at {found.Element.Current.BoundingRectangle} ({found.Reason})"); }
            }
            catch (Exception e3) when (Finder.WindowChanged(e3)) { }
        }
        Console.WriteLine($"  {label}: {right}/{tried} right, {wrong} wrong, {unsure} not found, {unrecorded} not recordable, {covered} skipped{(covered > 0 ? $" (behind {string.Join(", ", coverers)})" : "")}, slowest {slowest.TotalMilliseconds:0} ms");
        foreach (var b in bad.OrderByDescending(b => b.StartsWith("WRONG")).Take(8)) Console.WriteLine($"      {b}");
        return good;
    }

    static string Type(AutomationElement e) => e.Current.ControlType?.ProgrammaticName.Split('.')[1] ?? "unknown type";

    static Point Middle(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>True when the window under this spot is the app window being tested, or a menu it opened.</summary>
    static bool OnTop(AutomationElement main, Rect r, out string by)
    {
        var mine = (IntPtr)main.Current.NativeWindowHandle;
        Native.SetWindowPos(mine, Native.TopMost, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        var top = Native.GetAncestor(Native.WindowFromPoint(new POINT { X = (int)Middle(r).X, Y = (int)Middle(r).Y }), 2);
        Native.GetWindowThreadProcessId(top, out int pid);
        var name = new System.Text.StringBuilder(200);
        Native.GetClassName(top, name, 200);
        by = $"{Finder.ProcessName(pid)}/{name}";
        return top == mine || (pid == main.Current.ProcessId && !_others.Contains(top));
    }

    static HashSet<IntPtr> _others = new(); // windows that were open before the test

    static string Chain(Rect r)
    {
        var parts = new List<string>();
        for (var e = AutomationElement.FromPoint(Middle(r)); e != null && e != AutomationElement.RootElement; e = TreeWalker.ControlViewWalker.GetParent(e))
            parts.Add($"{Type(e)}<{e.Current.ClassName}>");
        return string.Join(" in ", parts);
    }

    static void Menu(string process, string opener, AutomationElement window, bool names)
    {
        var button = window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, opener)).Cast<AutomationElement>()
            .FirstOrDefault(e => Finder.Clickable.Contains(e.Current.ControlType) && !e.Current.IsOffscreen);
        if (button == null) { Console.WriteLine($"  Menu: could not see \"{opener}\""); return; }
        var before = Tops(process).Select(Id).ToHashSet();
        var old = Items(new() { window }).Select(Id).ToHashSet();
        if (button.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec)) ((ExpandCollapsePattern)ec).Expand();
        else if (button.TryGetCurrentPattern(InvokePattern.Pattern, out var inv)) ((InvokePattern)inv).Invoke();
        else if (button.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sel)) ((SelectionItemPattern)sel).Select();
        else { Console.WriteLine($"  Menu: \"{opener}\" cannot be opened without the mouse"); return; }
        Thread.Sleep(1500);

        // A menu is either a new top-level window or new items inside the main one.
        var popups = Tops(process).Where(w => !before.Contains(Id(w))).ToList();
        var roots = popups.Count > 0 ? popups : new() { window };
        _only = popups.Count > 0 ? null : old;
        try { Check($"Menu \"{opener}\" ({(popups.Count > 0 ? "separate window" : "same window")})", roots, window, names); }
        finally { _only = null; }
        if (ec != null) try { ((ExpandCollapsePattern)ec).Collapse(); } catch (Exception e) when (Finder.WindowChanged(e)) { }
    }

    static HashSet<string>? _only; // items that existed before a menu opened, to be ignored

    static void Again(string label, List<Probe> probes, AutomationElement window, bool sameSize, bool names)
    {
        var o = window.Current.BoundingRectangle;
        int found = 0, moved = 0;
        var bad = new List<string>();
        foreach (var p in probes)
        {
            string what = names ? $"\"{p.Step.Target.Name}\"" : p.Step.Target.Type.Split('.')[1];
            var f = Finder.Find(p.Step);
            if (f.Element == null) { bad.Add($"{f.Reason}: {what}"); continue; }
            var r = f.Element.Current.BoundingRectangle;
            if (sameSize && (Math.Abs(r.X - o.X - p.Offset.X) > 15 || Math.Abs(r.Y - o.Y - p.Offset.Y) > 15)) { moved++; bad.Add($"found, but in a different place: {what}"); }
            else found++;
        }
        if (names && Environment.GetEnvironmentVariable("SMH_SHOTS") is { } dir)
        {
            using var bmp = new System.Drawing.Bitmap((int)o.Width, (int)o.Height);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen((int)o.X, (int)o.Y, 0, 0, bmp.Size);
            bmp.Save(System.IO.Path.Combine(dir, $"{Finder.ProcessName(window.Current.ProcessId)}-{label.Replace(' ', '-')}.png"));
        }
        Console.WriteLine($"  {label}: {found}/{probes.Count} found{(sameSize ? $" in the same place, {moved} elsewhere" : "")}");
        foreach (var b in bad.Take(6)) Console.WriteLine($"      {b}");
    }

    static List<AutomationElement> Items(List<AutomationElement> roots) => roots.SelectMany(w =>
    {
        var bounds = w.Current.BoundingRectangle;
        var types = new OrCondition(Finder.Clickable.Select(t => new PropertyCondition(AutomationElement.ControlTypeProperty, t)).ToArray<Condition>());
        return w.FindAll(TreeScope.Descendants, types).Cast<AutomationElement>().Where(e =>
        {
            try { var r = e.Current.BoundingRectangle; return !e.Current.IsOffscreen && !r.IsEmpty && r.Width > 4 && r.Height > 4 && bounds.Contains(r); }
            catch (Exception e3) when (Finder.WindowChanged(e3)) { return false; }
        });
    }).ToList();

    static IEnumerable<AutomationElement> Pick(List<AutomationElement> roots)
    {
        var all = Items(roots).Where(e => _only == null || !_only.Contains(Id(e))).ToList();
        return all.Count <= Sample ? all : Enumerable.Range(0, Sample).Select(i => all[i * all.Count / Sample]);
    }

    static string Id(AutomationElement e)
    {
        try { return string.Join(".", e.GetRuntimeId()); } catch (Exception e3) when (Finder.WindowChanged(e3)) { return ""; }
    }

    static List<AutomationElement> Tops(string process) => AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition)
        .Cast<AutomationElement>().Where(w =>
        {
            try { return Finder.ProcessName(w.Current.ProcessId).Equals(process, StringComparison.OrdinalIgnoreCase); }
            catch (Exception e3) when (Finder.WindowChanged(e3)) { return false; }
        }).ToList();

    static AutomationElement Open(string process, string title, string exe, string[] args)
    {
        var before = Tops(process).Select(w => w.Current.NativeWindowHandle).ToHashSet();
        _others = before.Select(h => (IntPtr)h).ToHashSet();
        var info = new ProcessStartInfo(exe) { UseShellExecute = args.Length == 0, Arguments = string.Join(" ", args.Select(Quote)) };
        Process.Start(info)?.Dispose();
        for (int i = 0; i < 60; i++)
        {
            Thread.Sleep(300);
            var w = Tops(process).FirstOrDefault(w => !before.Contains(w.Current.NativeWindowHandle)
                && w.Current.Name.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0 // never touch a window the person just opened
                && w.Current.BoundingRectangle is { IsEmpty: false, Width: > 500, Height: > 350 } && w.TryGetCurrentPattern(WindowPattern.Pattern, out _));
            if (w == null) continue;
            Thread.Sleep(3500); // let it finish loading, and wake its accessibility support
            // Apps can expose their buttons gradually, so wait until the number stops changing.
            for (int last = -1, same = 0, tries = 0; same < 3 && tries < 16; tries++)
            {
                int now = Items(new() { w }).Count;
                same = now == last ? same + 1 : 0;
                last = now;
                if (w.Current.Name.IndexOf(title, StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("the window changed page");
                Thread.Sleep(500);
            }
            return w;
        }
        throw new Exception("no new window appeared");
    }

    static string Quote(string arg) =>
        "\"" + Regex.Replace(Regex.Replace(arg, @"(\\*)""", @"$1$1\"""), @"(\\+)$", "$1$1") + "\"";

    static void Place(AutomationElement w, int width, int height)
    {
        Native.ShowWindow((IntPtr)w.Current.NativeWindowHandle, 4); // restore without taking focus
        Thread.Sleep(500);
        // Topmost so nothing covers it, and without taking the keyboard from whoever is typing.
        Native.SetWindowPos((IntPtr)w.Current.NativeWindowHandle, Native.TopMost, 150, 60, width, height, 0x10);
        Thread.Sleep(1200);
    }

    static void Close(AutomationElement w)
    {
        try { ((WindowPattern)w.GetCurrentPattern(WindowPattern.Pattern)).Close(); Thread.Sleep(2000); }
        catch (Exception e) when (Finder.WindowChanged(e)) { }
    }
}
