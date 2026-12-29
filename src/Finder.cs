using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace ShowMeHow;

record FindResult(AutomationElement? Element, string Reason, AutomationElement? Window = null)
{
    /// <summary>Set instead of Element for the Start menu, Search and the Run box.</summary>
    public System.Drawing.Rectangle? Bounds { get; init; }
}

/// <summary>Turns a clicked point into a Step, and a Step back into an element on screen.</summary>
static class Finder
{
    public const int NamePoints = 5;
    const int IdPoints = 6, ClassPoints = 1;

    static readonly Regex Email = new(@"\S+@\S+\.\S+");

    /// <summary>
    /// .NET adds its own readers for older windows. While they are in place, web pages inside other programs, such
    /// as the results in Windows Search, are hidden from this whole process. Windows has its own readers, so remove them.
    /// </summary>
    static Finder()
    {
        try { _ = AutomationElement.RootElement.Current.Name; } // loads UI Automation, which adds the readers
        catch (Exception e) when (WindowChanged(e)) { }
        Native.UiaRegisterProviderCallback(IntPtr.Zero);
    }

    /// <summary>Does the slow first-time work now, so it does not hold up the first click.</summary>
    public static void Prepare() { }

    public static bool HasEmail(string text) => Email.IsMatch(text);

    public static readonly ControlType[] Clickable =
    {
        ControlType.Button, ControlType.ListItem, ControlType.MenuItem, ControlType.TabItem, ControlType.CheckBox,
        ControlType.RadioButton, ControlType.ComboBox, ControlType.Hyperlink, ControlType.TreeItem,
        ControlType.SplitButton, ControlType.Edit, ControlType.Slider, ControlType.DataItem,
    };

    /// <summary>File Explorer's columns look like text boxes called "Name" or "Type"; the row around them is what matters.</summary>
    static bool IsTarget(AutomationElement e) => Clickable.Contains(e.Current.ControlType) && e.Current.ClassName != "UIProperty";

    public static ElementInfo Describe(AutomationElement e) => Describe(e.Current);

    public static ElementInfo Describe(AutomationElement.AutomationElementInformation c)
    {
        var name = c.Name ?? "";
        // Some buttons put personal details in their name, e.g. the account button in Windows Settings.
        if (c.IsPassword || Email.IsMatch(name)) name = "";
        // File Explorer numbers its rows, so that ID would lead to whichever file is in the same row elsewhere.
        var id = c.ClassName == "UIItem" ? "" : c.AutomationId ?? "";
        return new(id, name, c.ControlType?.ProgrammaticName ?? "", c.ClassName ?? "");
    }

    public static string ProcessName(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch (ArgumentException) { return ""; }
    }

    /// <summary>Returns null when the click landed on nothing we could point at later.</summary>
    public static Step? Capture(POINT p) => Capture(p, out _);

    public static Step? Capture(POINT p, out AutomationElement? clicked) => Capture(p, out clicked, out _);

    /// <summary>Bounds are read as early as possible, before the click can move or animate the button.</summary>
    public static Step? Capture(POINT p, out AutomationElement? clicked, out System.Windows.Rect bounds, IntPtr under = default)
    {
        clicked = null;
        bounds = System.Windows.Rect.Empty;
        if (under == IntPtr.Zero) under = Native.GetAncestor(Native.WindowFromPoint(p), 2);
        var hit = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y));
        var chain = new List<AutomationElement>();
        bool right = false;
        for (var e = hit; e != null && e != AutomationElement.RootElement; e = TreeWalker.ControlViewWalker.GetParent(e))
        {
            chain.Add(e);
            right |= (IntPtr)e.Current.NativeWindowHandle is var h && h != IntPtr.Zero && Native.GetAncestor(h, 2) == under;
            if (bounds.IsEmpty && IsTarget(e)) bounds = e.Current.BoundingRectangle;
        }
        if (!right)
        {
            // Windows answered for another window: the clicked one has closed, or is a kind it looks straight through.
            chain.Clear();
            bounds = System.Windows.Rect.Empty;
            for (var e = ClickableAt(AutomationElement.FromHandle(under), p); e != null && e != AutomationElement.RootElement; e = TreeWalker.ControlViewWalker.GetParent(e))
                chain.Add(e);
        }
        if (chain.Count == 0) return null;

        // The hit is often a label or icon inside the real button, so climb to the button.
        int at = chain.FindIndex(IsTarget);
        if (at < 0 && ClickableAt(chain[^1], p) is { } inside)
        {
            // Custom title bars answer for the whole strip, hiding the buttons drawn on them.
            chain.Clear();
            for (var e = inside; e != null && e != AutomationElement.RootElement; e = TreeWalker.ControlViewWalker.GetParent(e))
                chain.Add(e);
            at = 0;
        }
        if (at < 0) at = 0;
        clicked = chain[at];
        if (bounds.IsEmpty) bounds = clicked.Current.BoundingRectangle;
        var target = Describe(clicked);
        if (at == chain.Count - 1 || (target.Id == "" && target.Name == "")) return null;

        var window = chain[^1];
        return new Step(ProcessName(chain[at].Current.ProcessId), Describe(window), ProcessName(window.Current.ProcessId),
            target, chain.Skip(at + 1).Take(chain.Count - at - 2).Select(Describe).ToList());
    }

    /// <summary>The smallest visible button-like element in the window that covers the point.</summary>
    static AutomationElement? ClickableAt(AutomationElement window, POINT p)
    {
        AutomationElement? best = null;
        double area = double.MaxValue;
        var types = new OrCondition(Clickable.Select(t => new PropertyCondition(AutomationElement.ControlTypeProperty, t)).ToArray<Condition>());
        foreach (AutomationElement e in window.FindAll(TreeScope.Descendants, types))
        {
            try
            {
                var r = e.Current.BoundingRectangle;
                if (r.IsEmpty || e.Current.IsOffscreen || !r.Contains(p.X, p.Y) || r.Width * r.Height >= area) continue;
                (best, area) = (e, r.Width * r.Height);
            }
            catch (Exception e2) when (WindowChanged(e2)) { }
        }
        return best;
    }

    public static IEnumerable<AutomationElement> Windows(Step s) =>
        AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>()
            .Where(w => Safe(() => w.Current.ClassName == s.Window.Class && ProcessName(w.Current.ProcessId) == s.WindowProcess))
            .OrderByDescending(w => Safe(() => w.Current.Name == s.Window.Name));

    /// <summary>Points only when one element clearly wins. Guessing would send people to the wrong button.</summary>
    public static FindResult Find(Step s)
    {
        try { return Shell.Find(s) ?? Search(s); }
        catch (Exception e) when (WindowChanged(e)) { return new(null, "the app is changing or busy"); }
    }

    static FindResult Search(Step s)
    {
        var type = typeof(ControlType).GetField(s.Target.Type.Split('.').Last())?.GetValue(null) as ControlType;
        if (type == null) return new(null, "unknown control type");
        bool sawWindow = false;
        var processes = new Dictionary<int, string>();

        foreach (var window in Windows(s))
        {
            sawWindow = true;
            var scored = new List<(AutomationElement E, int Score)>();
            foreach (AutomationElement e in FindCached(window, type))
            {
                try
                {
                    if (!processes.TryGetValue(e.Cached.ProcessId, out var process))
                        processes[e.Cached.ProcessId] = process = ProcessName(e.Cached.ProcessId);
                    if (process != s.Process) continue;
                    int score = Score(s.Target, Describe(e.Cached));
                    if (score >= NamePoints) scored.Add((e, score));
                }
                catch (Exception e2) when (WindowChanged(e2)) { } // the page changed while we were reading it
            }
            if (scored.Count == 0) continue;

            int best = scored.Max(x => x.Score);
            var top = scored.Where(x => x.Score == best).Select(x => x.E).ToList();
            if (top.Count > 1)
            {
                var ranked = top.Select(e => (E: e, Score: ParentScore(s, e))).OrderByDescending(x => x.Score).ToList();
                if (ranked[0].Score == ranked[1].Score) return new(null, $"{top.Count} equally good matches");
                top = new() { ranked[0].E };
            }
            return new(top[0], $"score {best}", window);
        }
        return new(null, sawWindow ? "not on this screen; try making the window bigger" : "app window not open");
    }

    /// <summary>Reads all details in one request. Asking button by button takes seconds in Word and Chrome.</summary>
    static AutomationElementCollection FindCached(AutomationElement window, ControlType type)
    {
        var cache = new CacheRequest();
        foreach (var p in new[] { AutomationElement.AutomationIdProperty, AutomationElement.NameProperty, AutomationElement.ClassNameProperty,
            AutomationElement.ControlTypeProperty, AutomationElement.ProcessIdProperty, AutomationElement.IsPasswordProperty }) cache.Add(p);
        using (cache.Activate())
            return window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
    }

    /// <summary>
    /// Where to point, scrolling the target into view if needed; empty if it cannot be seen yet.
    /// Checks the window's edges too, because apps sometimes report clipped items as visible.
    /// </summary>
    public static System.Windows.Rect VisibleRect(FindResult found)
    {
        try
        {
            if (found.Bounds is { } b) return new(b.X, b.Y, b.Width, b.Height);
            if (found.Element is not { } e || found.Window is not { } w) return System.Windows.Rect.Empty;
            if (Look() is { IsEmpty: false } now) return now;
            if (e.TryGetCurrentPattern(ScrollItemPattern.Pattern, out var scroll)) ((ScrollItemPattern)scroll).ScrollIntoView();
            return Look();

            System.Windows.Rect Look()
            {
                var r = e.Current.BoundingRectangle;
                return !e.Current.IsOffscreen && !r.IsEmpty && w.Current.BoundingRectangle.Contains(r) ? r : System.Windows.Rect.Empty;
            }
        }
        catch (Exception ex) when (WindowChanged(ex)) { return System.Windows.Rect.Empty; }
    }

    public static int Score(ElementInfo want, ElementInfo have) =>
        (want.Id != "" && want.Id == have.Id ? IdPoints : 0) +
        (want.Name != "" && want.Name == have.Name ? NamePoints : 0) +
        (want.Class != "" && want.Class == have.Class ? ClassPoints : 0);

    static int ParentScore(Step s, AutomationElement e)
    {
        int score = 0;
        try
        {
            var parent = TreeWalker.ControlViewWalker.GetParent(e);
            foreach (var want in s.Parents)
            {
                if (parent == null || parent == AutomationElement.RootElement) break;
                score += Score(want, Describe(parent));
                parent = TreeWalker.ControlViewWalker.GetParent(parent);
            }
        }
        catch (Exception e2) when (WindowChanged(e2)) { }
        return score;
    }

    /// <summary>
    /// True for the errors Windows gives when an app closes, changes page or is busy while being read.
    /// They are normal here, and mean "look again", never "stop".
    /// </summary>
    public static bool WindowChanged(Exception e) =>
        e is ElementNotAvailableException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or TimeoutException;

    static bool Safe(Func<bool> f)
    {
        try { return f(); } catch (Exception e2) when (WindowChanged(e2)) { return false; }
    }
}
