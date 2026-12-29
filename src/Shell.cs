using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace ShowMeHow;

/// <summary>One thing inside the Start menu or Windows Search.</summary>
record PanelItem(ElementInfo Info, Rectangle Bounds, bool Selected = false, bool Focused = false)
{
    /// <summary>The name a person would use: "Notepad", not "Notepad, App, Press right to view options".</summary>
    public string Label =>
        Info.Name.IndexOf(", ", StringComparison.Ordinal) is > 0 and var comma
        && (Info.Type == "ControlType.ListItem" || Info.Id.StartsWith("W~") || Info.Id.StartsWith("P~"))
            ? Info.Name.Substring(0, comma) : Info.Name;

    public bool IsResult => Info.Class.Split(' ').Contains("suggestion");
}

/// <summary>
/// What the Start menu or Windows Search showed at one moment.
/// Asking Windows "what is at this point?" looks straight through these two at the app behind them,
/// so they have to be read as a whole and searched here.
/// </summary>
sealed class Panel
{
    public string Process = "", Title = "";
    public List<PanelItem> Items = new();
    public bool HasQuery; // whether something was typed; the text itself is never kept
    public int Time = Environment.TickCount;

    public int Age => unchecked(Environment.TickCount - Time);

    public PanelItem? At(Point p)
    {
        PanelItem? best = null;
        foreach (var i in Items)
            // On a tie the later one wins, because it is deeper: a button rather than the list row around it.
            if (i.Bounds.Contains(p) && CanClick(i) && (best == null || Size(i) <= Size(best))) best = i;
        return best;

        static long Size(PanelItem i) => (long)i.Bounds.Width * i.Bounds.Height;
    }

    public PanelItem? SearchBox => Items.FirstOrDefault(i => i.Info.Id == "SearchTextBox");

    /// <summary>The result that Enter would open.</summary>
    public PanelItem? Selected => Items.FirstOrDefault(i => i.Selected && i.IsResult);

    public PanelItem? Focused => Items.FirstOrDefault(i => i.Focused && CanClick(i) && i.Info.Type != "ControlType.Edit");

    /// <summary>The part of the screen the panel really covers. The Start menu's window is as big as the screen.</summary>
    public Rectangle Area => Items.Count == 0 ? Rectangle.Empty : Items.Select(i => i.Bounds).Aggregate(Rectangle.Union);

    static bool CanClick(PanelItem i) => (i.Info.Name != "" || i.Info.Id != "") && Finder.Clickable.Any(t => t.ProgrammaticName == i.Info.Type);

    public Step ToStep(PanelItem target, StepKind kind, string text) =>
        new(Process, new("", Title, "ControlType.Window", Shell.PanelClass), Process, target.Info, new()) { Kind = kind, Text = text };
}

/// <summary>The parts of Windows people open apps with: the Start menu, Search and the Run box.</summary>
static class Shell
{
    public const string PanelClass = "Windows.UI.Core.CoreWindow";
    const string RunClass = "#32770", RunProcess = "explorer";
    const int RunOk = 1, RunBox = 12298;

    static readonly string[] PanelProcesses = { "StartMenuExperienceHost", "SearchHost", "SearchApp", "SearchUI" };

    public static string ProcessOf(IntPtr window)
    {
        Native.GetWindowThreadProcessId(window, out int pid);
        try { return Finder.ProcessName(pid); } catch (InvalidOperationException) { return ""; }
    }

    public static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(100);
        Native.GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    public static bool IsPanel(IntPtr window) => ClassOf(window) == PanelClass && PanelProcesses.Contains(ProcessOf(window));

    /// <summary>Checks control numbers rather than the title, which is translated.</summary>
    public static bool IsRun(IntPtr window) =>
        ClassOf(window) == RunClass && Native.GetDlgItem(window, RunBox) != IntPtr.Zero && Native.GetDlgItem(window, 12288) != IntPtr.Zero && ProcessOf(window) == RunProcess;

    // ---- Wording ----

    static string After(string? opener, string rest) => opener == null ? char.ToUpperInvariant(rest[0]) + rest.Substring(1) : $"{opener}, {rest}";

    /// <summary>Empty means the standard wording is fine.</summary>
    public static string ClickText(string? opener, Panel panel, PanelItem item, StepKind kind)
    {
        var verb = kind == StepKind.RightClick ? "right-click" : "click";
        if (panel.HasQuery && item.IsResult) return After(opener, $"search for \"{item.Label}\", then {verb} it");
        if (panel.HasQuery && panel.Selected is { } found && item.Info.Id != "SearchTextBox") return After(opener, $"search for \"{found.Label}\", then {verb} \"{item.Label}\"");
        if (item.Label == "") return "";
        return opener == null ? After(null, $"{verb} \"{item.Label}\"") : After(opener, $"then {verb} \"{item.Label}\"");
    }

    public static string EnterText(string? opener, PanelItem? found) =>
        After(opener, found == null ? "search for the app, then press Enter" : $"search for \"{found.Label}\", then press Enter");

    public static string RunText(string? opener, string command, bool enter)
    {
        var type = command == "" ? "type the command" : $"type \"{command}\"";
        return $"{opener ?? "In the Run box"}, {type}, then {(enter ? "press Enter" : "click \"OK\"")}";
    }

    // ---- The Run box ----

    /// <summary>
    /// Reads the Run box. It must be called before Windows handles the key or click, because the box closes at once.
    /// Null means the click was not on OK, or there is nothing to run.
    /// </summary>
    public static Step? CaptureRun(IntPtr window, Point? click, string? opener, out Rectangle bounds)
    {
        bounds = Native.WindowRect(Native.GetDlgItem(window, click == null ? RunBox : RunOk));
        if (click is { } p && !bounds.Contains(p)) return null;
        var text = new StringBuilder(1000);
        Native.SendMessageTimeout(Native.GetDlgItem(window, RunBox), 0xD /* WM_GETTEXT */, (IntPtr)text.Capacity, text, 2 /* give up if hung */, 100, out _);
        var command = text.ToString().Trim();
        if (command == "") return null;
        var target = click == null ? new ElementInfo($"{RunBox}", "", "ControlType.Edit", "ComboBox") : new ElementInfo($"{RunOk}", "OK", "ControlType.Button", "Button");
        return new Step(RunProcess, new("", "", "ControlType.Window", RunClass), RunProcess, target, new())
        {
            Kind = click == null ? StepKind.Type : StepKind.Click,
            Text = RunText(opener, Finder.HasEmail(command) ? "" : command, click == null),
        };
    }

    // ---- Finding things again ----

    /// <summary>Null when the step is not about one of these, so the normal search should be used.</summary>
    public static FindResult? Find(Step s)
    {
        if (s.Window.Class == PanelClass && PanelProcesses.Contains(s.WindowProcess))
        {
            if (Windows(PanelClass).FirstOrDefault(w => ProcessOf(w) == s.WindowProcess) is var window && window == IntPtr.Zero) return new(null, "it is not open yet");
            if (Read(window) is not { } panel) return new(null, "it is still opening");
            var scored = panel.Items.Where(i => i.Info.Type == s.Target.Type).Select(i => (Item: i, Score: Finder.Score(s.Target, i.Info))).Where(x => x.Score >= Finder.NamePoints).ToList();
            if (scored.Count == 0) return new(null, "not on this screen");
            int best = scored.Max(x => x.Score);
            var top = scored.Where(x => x.Score == best).ToList();
            return top.Count > 1 ? new(null, $"{top.Count} equally good matches") : new(null, $"score {best}") { Bounds = top[0].Item.Bounds };
        }
        if (s.Window.Class == RunClass && s.WindowProcess == RunProcess && s.Target.Id is ("1" or "12298") && s.Window.Name == "")
        {
            var run = Windows(RunClass).FirstOrDefault(IsRun);
            return run == IntPtr.Zero ? new(null, "the Run box is not open yet") : new(null, "found") { Bounds = Native.WindowRect(Native.GetDlgItem(run, int.Parse(s.Target.Id))) };
        }
        return null;
    }

    /// <summary>Windows leaves the Start menu and Search out of its normal window list, and only hides them when they close.</summary>
    static IEnumerable<IntPtr> Windows(string type)
    {
        for (var w = IntPtr.Zero; (w = Native.FindWindowEx(IntPtr.Zero, w, type, null)) != IntPtr.Zero;)
            if (Native.IsShown(w)) yield return w;
    }

    // ---- Reading the panels ----

    static readonly int[] Properties = { NameId, AutomationId, ClassId, TypeId, BoundsId, OffscreenId, SelectedId, FocusId, ValueId };
    const int NameId = 30005, AutomationId = 30011, ClassId = 30012, TypeId = 30003, BoundsId = 30001, OffscreenId = 30022, SelectedId = 30079, FocusId = 30008, ValueId = 30045;

    /// <summary>
    /// Null when the panel is closed or busy. Search results are a web page inside the panel, which only
    /// the newer accessibility interface can see into; the one that comes with .NET stops at its edge.
    /// </summary>
    public static Panel? Read(IntPtr window)
    {
        try
        {
            var ui = (IUIAutomation)new CUIAutomation();
            var cache = ui.CreateCacheRequest();
            foreach (var p in Properties) cache.AddProperty(p);
            var root = ui.ElementFromHandle(window);
            var title = new StringBuilder(100);
            Native.GetWindowText(window, title, title.Capacity);
            var panel = new Panel { Process = ProcessOf(window), Title = title.ToString() };
            var all = root.FindAllBuildCache(4 /* descendants */, ui.CreateTrueCondition(), cache);
            var frame = Native.WindowRect(window);
            for (int i = 0, n = all.Length; i < n; i++)
            {
                var e = all.GetElement(i);
                string Text(int id) => e.GetCachedPropertyValue(id) as string ?? "";
                bool Is(int id) => e.GetCachedPropertyValue(id) is true;
                if (e.GetCachedPropertyValue(BoundsId) is not double[] { Length: 4 } r || Is(OffscreenId)) continue;
                var bounds = Rectangle.Intersect(frame, new Rectangle((int)r[0], (int)r[1], (int)r[2], (int)r[3]));
                if (bounds.Width < 2 || bounds.Height < 2) continue;
                var info = Clean(new(Text(AutomationId), Text(NameId), e.GetCachedPropertyValue(TypeId) is int type ? ControlType.LookupById(type)?.ProgrammaticName ?? "" : "", Text(ClassId)));
                if (info.Id == "SearchTextBox") panel.HasQuery = Text(ValueId).Trim() != "";
                panel.Items.Add(new(info, bounds, Is(SelectedId), Is(FocusId)));
            }
            return panel.Items.Count == 0 ? null : panel;
        }
        catch (Exception e) when (Finder.WindowChanged(e) || e is InvalidCastException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Removes what would be private, or would point at something else on another PC.</summary>
    public static ElementInfo Clean(ElementInfo e)
    {
        var name = Regex.Replace(e.Name, @"[\uE000-\uF8FF]", "").Trim(); // icons drawn as letters
        var id = e.Id;
        if (id.StartsWith("RecommendedItemRoot"))
        {
            // These are numbered by position, and add the file's age and folder to its name.
            id = "";
            if (name.IndexOf(". ", StringComparison.Ordinal) is > 0 and var end) name = name.Substring(0, end);
        }
        if (id.Contains(@":\")) id = ""; // a path can hold the account name
        if (Finder.HasEmail(name)) name = "";
        return e with { Id = Finder.HasEmail(id) ? "" : id, Name = name };
    }

    // Only the methods used here have names. The others keep the ones after them in the right place.
#pragma warning disable IDE1006
    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class CUIAutomation { }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomation
    {
        void _3(); void _4(); void _5();
        IUIAutomationElement ElementFromHandle(IntPtr window);
        void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19();
        IUIAutomationCacheRequest CreateCacheRequest();
        [return: MarshalAs(UnmanagedType.IUnknown)] object CreateTrueCondition();
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElement
    {
        void _3(); void _4(); void _5(); void _6(); void _7();
        IUIAutomationElementArray FindAllBuildCache(int scope, [MarshalAs(UnmanagedType.IUnknown)] object condition, IUIAutomationCacheRequest cache);
        void _9(); void _10(); void _11();
        object GetCachedPropertyValue(int property);
    }

    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElementArray
    {
        int Length { get; }
        IUIAutomationElement GetElement(int index);
    }

    [ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationCacheRequest
    {
        void AddProperty(int property);
    }
#pragma warning restore IDE1006
}
