using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace ShowMeHow;

/// <summary>What was under the mouse in a web page. Step is null when it has no name, and Bounds empty when nothing small enough was there.</summary>
sealed record PageSpot(Step? Step, Rectangle Bounds, string Site, Point At)
{
    public int Time { get; } = Environment.TickCount;
    public int Age => unchecked(Environment.TickCount - Time);
}

/// <summary>The address bar, or a website's search box, while the person is typing in it.</summary>
sealed record SearchField(Step Step, Rectangle Bounds, string Value, bool IsAddressBar, string Site, string Key, IntPtr Window)
{
    public int Time { get; } = Environment.TickCount;
    public int Age => unchecked(Environment.TickCount - Time);
}

/// <summary>Web browsers: which site is open, what was clicked on the page, and what was searched for.</summary>
static class Web
{
    static readonly string[] Browsers = { "msedge", "chrome", "firefox", "brave", "opera", "vivaldi", "arc", "chromium" };

    // Only fields that say they are for searching are read, so messages, forms and sign-ins are left alone.
    static readonly Regex SearchWords = new(@"(?<!re)search|(?<!re)suche|recherche|buscar|busca\b|pesquis|cerca\b|zoek|поиск|搜索|搜尋|検索|검색|खोज|بحث", RegexOptions.IgnoreCase);

    public static bool IsBrowser(string process) => Browsers.Contains(process.ToLowerInvariant());

    public static bool IsBrowser(IntPtr window)
    {
        var type = Shell.ClassOf(window);
        return (type.StartsWith("Chrome_WidgetWin_") || type.StartsWith("Mozilla")) && IsBrowser(Shell.ProcessOf(window));
    }

    // ---- Wording ----

    /// <summary>"youtube.com" for "https://www.youtube.com/watch?v=1". Empty for pages that are not on a website.</summary>
    public static string SiteOf(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return "";
        return uri.Host.StartsWith("www.") ? uri.Host.Substring(4) : uri.Host;
    }

    /// <summary>What was typed, made fit to share: no email addresses, and no part of a web address that could hold a sign-in code.</summary>
    public static string CleanTyped(string typed, bool addressBar)
    {
        var text = Regex.Replace(typed, @"\s+", " ").Trim();
        if (Finder.HasEmail(text) || addressBar && Regex.IsMatch(text, @"^(file:|[a-z]:[\\/])", RegexOptions.IgnoreCase)) return ""; // a path can hold the account name
        if (addressBar && Regex.IsMatch(text, @"^([a-z][a-z0-9+.-]*://\S+|[^\s/?#]+(\.|:\d)[^\s/?#]*([/?#]\S*)?|localhost([/?#]\S*)?)$", RegexOptions.IgnoreCase))
        {
            text = Regex.Replace(text, @"^https?://(www\.)?", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"[?#].*$", "").TrimEnd('/');
        }
        return Shorten(text, 200);
    }

    static string Shorten(string text, int most)
    {
        if (text.Length <= most) return text;
        int space = text.LastIndexOf(' ', most);
        return text.Substring(0, space > most / 2 ? space : most) + "…";
    }

    static string TypingText(SearchField field)
    {
        var typed = CleanTyped(field.Value, field.IsAddressBar);
        if (field.IsAddressBar) return typed == "" ? "type the address in the address bar" : $"type \"{typed}\" in the address bar";
        return typed == "" ? "type your search" : $"search for \"{typed}\"";
    }

    static string Sentence(string site, string rest) => site == "" ? char.ToUpperInvariant(rest[0]) + rest.Substring(1) : $"On {site}, {rest}";

    public static string EnterText(SearchField field) => Sentence(field.Site, $"{TypingText(field)}, then press Enter");

    /// <param name="site">The website, if the guide has not just named it.</param>
    /// <param name="typed">What was typed since the last step, if anything.</param>
    public static string ClickText(string site, SearchField? typed, string name, StepKind kind)
    {
        var verb = kind switch { StepKind.DoubleClick => "double-click", StepKind.RightClick => "right-click", _ => "click" };
        name = Regex.Replace(name, @"\s+", " ").Trim();
        var click = name == "" ? $"{verb} the highlighted spot" : $"{verb} \"{Shorten(name, 80)}\"";
        return Sentence(typed?.Site is { Length: > 0 } on ? on : site, typed == null ? click : $"{TypingText(typed)}, then {click}");
    }

    // ---- Reading the page ----

    static readonly CacheRequest Details = MakeDetails();

    static CacheRequest MakeDetails()
    {
        var cache = new CacheRequest();
        foreach (var p in new[] { AutomationElement.AutomationIdProperty, AutomationElement.NameProperty, AutomationElement.ClassNameProperty, AutomationElement.ControlTypeProperty,
            AutomationElement.ProcessIdProperty, AutomationElement.IsPasswordProperty, AutomationElement.BoundingRectangleProperty, AutomationElement.NativeWindowHandleProperty }) cache.Add(p);
        return cache;
    }

    /// <summary>The element and everything around it, up to the window. Each level is one request, which matters on deep pages.</summary>
    static List<AutomationElement> Chain(AutomationElement start)
    {
        var chain = new List<AutomationElement>();
        for (var e = start.GetUpdatedCache(Details); e != null && e != AutomationElement.RootElement; e = TreeWalker.ControlViewWalker.GetParent(e, Details)) chain.Add(e);
        return chain;
    }

    static bool IsIn(List<AutomationElement> chain, IntPtr window) =>
        chain.Any(e => (IntPtr)e.Cached.NativeWindowHandle is var h && h != IntPtr.Zero && Native.GetAncestor(h, 2) == window);

    static Rectangle BoundsOf(AutomationElement e)
    {
        var r = e.Cached.BoundingRectangle;
        return r.IsEmpty ? Rectangle.Empty : new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
    }

    /// <summary>The outermost document is the page itself; the ones inside it are adverts and other embedded pages.</summary>
    static int PageIn(List<AutomationElement> chain) => chain.FindLastIndex(e => e.Cached.ControlType == ControlType.Document);

    static string ValueOf(AutomationElement e) => e.TryGetCurrentPattern(ValuePattern.Pattern, out var v) ? ((ValuePattern)v).Current.Value ?? "" : "";

    static Step ToStep(List<AutomationElement> chain, int at, string site)
    {
        var window = chain[^1].Cached;
        return new Step(Finder.ProcessName(chain[at].Cached.ProcessId), Finder.Describe(window), Finder.ProcessName(window.ProcessId), Finder.Describe(chain[at].Cached),
            chain.Skip(at + 1).Take(chain.Count - at - 2).Select(e => Finder.Describe(e.Cached)).ToList()) { Site = site };
    }

    /// <summary>Pages put whole blocks in list rows. A row without a name is only layout, not something to click.</summary>
    static bool IsTarget(AutomationElement e) => Finder.Clickable.Contains(e.Cached.ControlType) && (!IsRow(e) || e.Cached.Name.Trim() != "");

    static bool IsRow(AutomationElement e) => e.Cached.ControlType == ControlType.ListItem || e.Cached.ControlType == ControlType.DataItem;

    /// <summary>Null when the point is not on a web page: the browser's own buttons are ordinary buttons.</summary>
    public static PageSpot? Look(POINT p, IntPtr window)
    {
        try
        {
            var chain = Chain(AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y)));
            int page = PageIn(chain);
            if (page < 0 || page == chain.Count - 1 || !IsIn(chain, window)) return null;

            var at = new Point(p.X, p.Y);
            var frame = BoundsOf(chain[page]);
            var site = SiteOf(ValueOf(chain[page]));
            var inside = chain.Take(page).Where(e => e.Cached.ControlType != ControlType.Document).ToList();
            int target = inside.FindIndex(e => IsTarget(e) && (!IsRow(e) || !TooBig(BoundsOf(e))));
            if (target < 0) target = inside.FindIndex(e => e.Cached.Name != "" && !TooBig(BoundsOf(e)));
            if (target < 0) return new(null, inside.Select(BoundsOf).FirstOrDefault(b => b.Contains(at) && !TooBig(b)), site, at);

            // A link around a picture often reports only a thin line of text, so use the part that was really clicked.
            var bounds = BoundsOf(inside[target]);
            if (!bounds.Contains(at)) bounds = inside.Take(target).Select(BoundsOf).LastOrDefault(b => b.Contains(at) && !TooBig(b));
            var step = ToStep(chain, chain.IndexOf(inside[target]), site);
            return new(step.Target.Name == "" && step.Target.Id == "" ? null : step, Rectangle.Intersect(bounds, frame), site, at);

            bool TooBig(Rectangle b) => (long)b.Width * b.Height > (long)frame.Width * frame.Height / 3;
        }
        catch (Exception e) when (Finder.WindowChanged(e) || e is ArgumentException) { return null; }
    }

    /// <summary>Null unless the person is in the address bar or a search box of this browser window. Passwords are never read.</summary>
    public static SearchField? Field(IntPtr window)
    {
        try
        {
            var focus = AutomationElement.FocusedElement;
            if (focus == null) return null;
            var c = focus.Current;
            if (c.IsPassword || c.ControlType != ControlType.Edit && c.ControlType != ControlType.ComboBox) return null;
            bool addressBar = c.ClassName.StartsWith("Omnibox") || c.AutomationId == "urlbar-input";
            if (!addressBar && !IsSearch(c.AutomationId, c.Name, c.LocalizedControlType)) return null;

            var chain = Chain(focus);
            int page = PageIn(chain);
            if (chain.Count < 2 || !IsIn(chain, window) || !addressBar && page < 0) return null; // "Find on page" also looks like a search box
            var site = addressBar ? "" : SiteOf(ValueOf(chain[page]));
            return new(ToStep(chain, 0, site) with { Kind = StepKind.Type }, BoundsOf(chain[0]), ValueOf(focus), addressBar, site, string.Join(".", focus.GetRuntimeId()), window);
        }
        catch (Exception e) when (Finder.WindowChanged(e) || e is ArgumentException) { return null; }
    }

    public static bool IsSearch(string id, string name, string type) => id == "q" || SearchWords.IsMatch(id) || SearchWords.IsMatch(name) || SearchWords.IsMatch(type ?? "");
}
