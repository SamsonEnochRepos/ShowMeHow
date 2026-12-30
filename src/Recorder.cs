using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace ShowMeHow;

/// <summary>A recorded step with its picture. Mark is where the click went, in picture pixels.</summary>
sealed class Shot
{
    public Step Step = Step.Unnamed(StepKind.Note);
    public byte[]? Png;
    public Rectangle Mark;
    public MarkStyle Style = MarkStyle.Default;
}

/// <summary>Records clicks, apps opened from Search or the Run box, and searches in a browser, from creation until Stop. Create it on a thread with a message loop.</summary>
sealed class Recording : IDisposable
{
    sealed class Click
    {
        public POINT At;
        public IntPtr Window, Foreground;
        public volatile StepKind Kind;
        public Bitmap? Image;
        public Rectangle Area;
        public Step? Step;
        public Rectangle Target;
        public byte[]? Png;
        public string? Opener;        // how the panel was opened by keyboard, if it was
        public bool Fresh;            // Before or Hovered is recent enough to trust over a look made after the click
        public Panel? Before;         // the Start menu or Search just before the click
        public Task<Panel?>? Now;     // and as it is at the click; it may already be closing
        public Task<PageSpot?>? Page; // what was clicked, when it was in a browser
        public PageSpot? Hovered;     // and what the mouse was resting on just before
        public SearchField? Typed;    // what was typed in a browser since the last step
        public Func<StepKind, string>? Words; // asked at the end, because a click can still turn into a double-click
        public readonly ManualResetEventSlim Photographed = new();
    }

    static readonly int OwnProcess = Process.GetCurrentProcess().Id;

    readonly BlockingCollection<Click> _toPhotograph = new(), _toIdentify = new();
    readonly List<Click> _done = new();
    readonly bool _pictures;
    readonly Task _photographer, _identifier;
    readonly MouseWatcher _mouse;
    readonly KeyWatcher _keys;
    readonly ManualResetEventSlim _stopped = new();
    volatile Tuple<IntPtr, Panel>? _seen;
    volatile PageSpot? _hovered;
    volatile SearchField? _field;
    volatile string _fieldBefore = "";  // what the field held before the person typed in it
    volatile bool _keyPressed;          // since the last step; pages also change their own fields
    string _submitted = "";
    string _site = "";                  // the last website named in the guide; used only while identifying
    string? _opener;
    Click? _last;
    int _lastTime;

    /// <summary>Called on a background thread after each click has been looked up. Null means it could not be named.</summary>
    public event Action<Step?>? Recorded;

    public Recording(bool pictures)
    {
        _pictures = pictures;
        Finder.Prepare();
        // Neither job may run inside the mouse hook: they are slow, and would make the mouse lag.
        _photographer = Task.Factory.StartNew(Photograph, TaskCreationOptions.LongRunning);
        _identifier = Task.Factory.StartNew(Identify, TaskCreationOptions.LongRunning);
        Task.Factory.StartNew(WatchPanels, TaskCreationOptions.LongRunning);
        Task.Factory.StartNew(WatchBrowser, TaskCreationOptions.LongRunning);
        _mouse = new MouseWatcher(OnButton);
        _keys = new KeyWatcher(how => _opener = how, OnEnter, () => _keyPressed = true);
    }

    /// <summary>
    /// Keeps a recent look at the search box in use and at what the mouse is resting on, because a click or Enter
    /// can replace the whole page. Browsers also describe their pages only once something has started asking.
    /// </summary>
    void WatchBrowser()
    {
        while (!_stopped.Wait(120))
        {
            var front = Native.GetForegroundWindow();
            if (Web.IsBrowser(front) && Web.Field(front) is { } field)
            {
                if (_field?.Key != field.Key || _field.Window != front || !_keyPressed) _fieldBefore = field.Value;
                _field = field;
            }
            Native.GetCursorPos(out var p);
            var under = Native.GetAncestor(Native.WindowFromPoint(p), 2);
            _hovered = Web.IsBrowser(under) ? Web.Look(p, under) : null;
        }
    }

    /// <summary>What was typed in this browser window but not yet part of a step.</summary>
    SearchField? TakeTyped(IntPtr window)
    {
        var typed = _keyPressed && _field is { } f && f.Window == window && f.Value.Trim() != "" && f.Value != _fieldBefore ? f : null;
        if (typed != null) _fieldBefore = typed.Value;
        _keyPressed = false;
        return typed;
    }

    /// <summary>Enter in the address bar or a website's search box. In any other field it is ordinary typing, and is ignored.</summary>
    void OnEnterInBrowser(IntPtr window)
    {
        // The browser gets the key only after this returns, so the page is still there to read. Windows allows little time, though.
        var reading = Task.Run(() => Web.Field(window));
        var field = reading.Wait(120) ? reading.Result : _field is { Age: < 600 } recent && recent.Window == window ? recent : null;
        bool typed = _keyPressed;
        _keyPressed = false;
        if (field == null || field.Value.Trim() == "") return;
        _fieldBefore = field.Value;
        var submitted = field.Key + "\n" + field.Value;
        if (!typed && submitted == _submitted) return; // Enter pressed again while the page loads
        _submitted = submitted;
        _last = null;
        _opener = null;
        var click = new Click
        {
            Kind = StepKind.Type, Window = window, Foreground = window, Target = field.Bounds, Words = _ => Web.EnterText(field),
            At = new POINT { X = field.Bounds.X + field.Bounds.Width / 2, Y = field.Bounds.Y + field.Bounds.Height / 2 },
            Step = field.Step with { Text = Web.EnterText(field) },
        };
        TakePicture(click);
        click.Photographed.Set();
        _toIdentify.Add(click);
    }

    /// <summary>
    /// Keeps a recent look at the Start menu or Search while one is in use. They close as soon as something
    /// in them is chosen, which can be sooner than they can be read.
    /// </summary>
    void WatchPanels()
    {
        while (!_stopped.Wait(120))
        {
            Native.GetCursorPos(out var p);
            var under = Native.GetAncestor(Native.WindowFromPoint(p), 2);
            var window = Shell.IsPanel(under) ? under : Native.GetForegroundWindow();
            if (Shell.IsPanel(window) && Native.IsShown(window) && Shell.Read(window) is { } panel) _seen = Tuple.Create(window, panel);
        }
    }

    void LookAtPanel(Click click)
    {
        if (!Shell.IsPanel(click.Window)) return;
        if (_seen is { } seen && seen.Item1 == click.Window && seen.Item2.Age is < 2500 and var age) (click.Before, click.Fresh) = (seen.Item2, age < 500);
        click.Now = Task.Run(() => Shell.Read(click.Window));
    }

    /// <summary>Enter only counts in Search and the Run box, where it opens an app. Anywhere else it is typing.</summary>
    void OnEnter()
    {
        var window = Native.GetForegroundWindow();
        if (!_toPhotograph.IsAddingCompleted && Web.IsBrowser(window)) { OnEnterInBrowser(window); return; }
        bool run = Shell.IsRun(window);
        if (_toPhotograph.IsAddingCompleted || !run && !Shell.IsPanel(window)) return;
        var click = new Click { Kind = StepKind.Type, Window = window, Foreground = window, Opener = _opener };
        _last = null;
        if (run)
        {
            click.Step = Shell.CaptureRun(window, null, _opener, out click.Target);
            if (click.Step == null) return;
        }
        else LookAtPanel(click);
        _opener = null;
        var area = Native.WindowRect(window);
        click.At = new POINT { X = area.X + area.Width / 2, Y = area.Y + area.Height / 2 };
        // Taken here, before Windows passes the key on, because the box closes at once. It takes a few hundredths of a second.
        TakePicture(click);
        click.Photographed.Set();
        _toIdentify.Add(click);
    }

    void OnButton(int msg, POINT p)
    {
        if (msg is not (Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN) || _toPhotograph.IsAddingCompleted) return;
        var window = Native.WindowFromPoint(p);
        Native.GetWindowThreadProcessId(window, out int pid);
        if (pid == OwnProcess) { _last = null; return; }

        var kind = msg == Native.WM_RBUTTONDOWN ? StepKind.RightClick : StepKind.Click;
        int now = Environment.TickCount;
        if (kind == StepKind.Click && _last is { Kind: StepKind.Click } last && unchecked((uint)(now - _lastTime)) <= Native.GetDoubleClickTime()
            && Math.Abs(p.X - last.At.X) <= 4 && Math.Abs(p.Y - last.At.Y) <= 4)
        {
            last.Kind = StepKind.DoubleClick;
            _last = null;
            return;
        }
        _last = new Click { At = p, Kind = kind, Window = Native.GetAncestor(window, 2), Foreground = Native.GetForegroundWindow() };
        _lastTime = now;
        _last.Opener = _opener;
        _opener = null;
        LookAtPanel(_last);
        if (Web.IsBrowser(_last.Window))
        {
            var click = _last;
            click.Hovered = _hovered;
            click.Fresh = click.Hovered is { Age: < 500 };
            click.Typed = TakeTyped(click.Foreground);
            click.Page = Task.Run(() => Web.Look(p, click.Window));
        }
        if (kind == StepKind.Click && Shell.IsRun(_last.Window)) _last.Step = Shell.CaptureRun(_last.Window, new Point(p.X, p.Y), _last.Opener, out _last.Target);
        _toPhotograph.Add(_last);
        _toIdentify.Add(_last);
    }

    void Photograph()
    {
        foreach (var click in _toPhotograph.GetConsumingEnumerable())
        {
            try { TakePicture(click); }
            finally { click.Photographed.Set(); }
        }
    }

    void TakePicture(Click click)
    {
        if (!_pictures) return;
        try
        {
            click.Area = Area(click);
            click.Image = new Bitmap(click.Area.Width, click.Area.Height, PixelFormat.Format24bppRgb);
            using var g = Graphics.FromImage(click.Image);
            g.CopyFromScreen(click.Area.Location, Point.Empty, click.Area.Size);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException)
        {
            // Windows refuses pictures of security prompts and the lock screen.
            click.Image?.Dispose();
            click.Image = null;
        }
    }

    /// <summary>Names what was clicked in a browser, and says which website it is on when that changes.</summary>
    void IdentifyInBrowser(Click click)
    {
        // The look from just before the click cannot have been changed by it, but only counts if the mouse has not moved since.
        var before = click.Hovered is { } h && Math.Abs(h.At.X - click.At.X) <= 3 && Math.Abs(h.At.Y - click.At.Y) <= 3 ? h : null;
        var spot = click.Fresh && before is { Step: not null } ? before : click.Page!.Wait(3000) && click.Page.Result is { } now ? now : before;
        if (spot != null) (click.Step, click.Target) = (spot.Step, spot.Bounds);
        else IdentifyInWindow(click); // a tab, a toolbar button or a suggestion under the address bar

        // Loading a page can change the address bar by itself, so what it holds only counts when a suggestion was chosen.
        var typed = click.Typed is { IsAddressBar: true } && (spot != null || click.Step?.Target.Type != "ControlType.ListItem") ? null : click.Typed;
        var site = spot != null && spot.Site != _site ? spot.Site : "";
        var name = click.Step?.Target.Name ?? "";
        if (spot is { Site: { Length: > 0 } on }) _site = on;
        click.Words = kind => Web.ClickText(site, typed, name, kind);
    }

    /// <summary>Names what was chosen in the Start menu or Search. False when there is nothing to record.</summary>
    static bool IdentifyInPanel(Click click)
    {
        var now = click.Now!.Wait(2000) ? click.Now.Result : null;
        if (click.Kind == StepKind.Type)
        {
            // What is selected changes with every letter, so the latest look is best.
            var panel = now?.Selected != null ? now : click.Before?.Selected != null ? click.Before : now ?? click.Before;
            if (panel == null) return false;
            if (panel.HasQuery)
            {
                var found = panel.Selected;
                click.Step = panel.ToStep(panel.SearchBox!, StepKind.Type, Shell.EnterText(click.Opener, found));
                click.Target = (found ?? panel.SearchBox!).Bounds;
            }
            else
            {
                // Chosen with the arrow keys, which comes to the same as clicking it.
                if (panel.Focused is not { } chosen) return false;
                click.Kind = StepKind.Click;
                click.Step = panel.ToStep(chosen, StepKind.Click, Shell.ClickText(click.Opener, panel, chosen, StepKind.Click));
                click.Target = chosen.Bounds;
            }
            click.At = new POINT { X = click.Target.X + click.Target.Width / 2, Y = click.Target.Y + click.Target.Height / 2 };
            CropTo(click, panel);
            return true;
        }

        var at = new Point(click.At.X, click.At.Y);
        // A look from just before the click cannot have been changed by it.
        foreach (var panel in new[] { click.Fresh ? click.Before : null, now, click.Before })
        {
            if (panel?.At(at) is not { } item) continue;
            click.Step = panel.ToStep(item, click.Kind, Shell.ClickText(click.Opener, panel, item, click.Kind));
            click.Target = item.Bounds;
            CropTo(click, panel);
            break;
        }
        return true;
    }

    /// <summary>The Start menu's window covers the screen, so the picture would show whatever is open behind it.</summary>
    static void CropTo(Click click, Panel panel)
    {
        click.Photographed.Wait();
        var area = Rectangle.Intersect(click.Area, panel.Area);
        if (click.Image == null || area == click.Area || !area.Contains(click.Target) || area.Width < 200 || area.Height < 200) return;
        var inside = area;
        inside.Offset(-click.Area.X, -click.Area.Y);
        var cropped = click.Image.Clone(inside, click.Image.PixelFormat);
        click.Image.Dispose();
        (click.Image, click.Area) = (cropped, area);
    }

    /// <summary>The clicked window, plus the app behind it when a menu was clicked.</summary>
    static Rectangle Area(Click click)
    {
        var at = new Point(click.At.X, click.At.Y);
        var screen = Screen.FromPoint(at).Bounds;
        // The Run box explains itself, so leave out whatever is open around it.
        if (Shell.IsRun(click.Window)) return Rectangle.Intersect(Native.WindowRect(click.Window), screen);
        var area = Native.WindowRect(click.Window);
        Native.GetWindowThreadProcessId(click.Window, out int clicked);
        Native.GetWindowThreadProcessId(click.Foreground, out int foreground);
        if (clicked == foreground) area = Rectangle.Union(area, Native.WindowRect(click.Foreground));
        if (!area.Contains(at)) area = new Rectangle(at, new Size(1, 1));
        // Small things such as the taskbar need some surroundings to be recognisable.
        if (area.Width < 700) area.Inflate((701 - area.Width) / 2, 0);
        if (area.Height < 450) area.Inflate(0, (451 - area.Height) / 2);
        return Rectangle.Intersect(area, screen);
    }

    void Identify()
    {
        foreach (var click in _toIdentify.GetConsumingEnumerable())
        {
            try
            {
                if (click.Now != null) { if (!IdentifyInPanel(click)) { click.Photographed.Wait(); click.Image?.Dispose(); continue; } }
                else if (click.Page != null) IdentifyInBrowser(click);
                else if (click.Step == null) IdentifyInWindow(click);
                if (click.Step is { Site: { Length: > 0 } site }) _site = site; // a search
            }
            catch (Exception e) when (e is not OutOfMemoryException) { } // apps can fail in many ways while closing or changing page; the picture still helps
            click.Photographed.Wait();
            if (click.Image != null)
            {
                using var stream = new MemoryStream();
                click.Image.Save(stream, ImageFormat.Png);
                click.Png = stream.ToArray();
                click.Image.Dispose();
                click.Image = null;
            }
            lock (_done) _done.Add(click);
            Recorded?.Invoke(click.Step);
        }
    }

    void IdentifyInWindow(Click click)
    {
        click.Step = Finder.Capture(click.At, out var element, out var target, click.Window);
        if (click.Step != null)
        {
            // A click can start an animation that briefly stretches the button. If nobody is waiting, look again once it settles.
            if (_pictures && _toIdentify.Count == 0 && !_toIdentify.IsAddingCompleted) Thread.Sleep(350);
            try
            {
                var later = element!.Current.BoundingRectangle;
                if (later.Contains(click.At.X, click.At.Y) && later.Width * later.Height < target.Width * target.Height) target = later;
            }
            catch (Exception e) when (Finder.WindowChanged(e)) { } // the click closed it; the first look still counts
        }
        if (!target.IsEmpty) click.Target = new Rectangle((int)target.X, (int)target.Y, (int)target.Width, (int)target.Height);
    }

    /// <summary>Stops listening and returns every step once the last ones have been looked up.</summary>
    public async Task<List<Shot>> Stop()
    {
        StopListening();
        _toPhotograph.CompleteAdding();
        _toIdentify.CompleteAdding();
        await Task.WhenAll(_photographer, _identifier).ConfigureAwait(false);
        lock (_done) return _done.Select(ToShot).ToList();
    }

    void StopListening()
    {
        _mouse.Dispose();
        _keys.Dispose();
        _stopped.Set();
    }

    public static bool FillsMost(Size box, Size picture) => (long)box.Width * box.Height * 2 > (long)picture.Width * picture.Height;

    static Shot ToShot(Click c)
    {
        var at = new Point(c.At.X, c.At.Y);
        // The screen may have changed before the button was looked up; then trust only the click itself.
        var mark = c.Target.Contains(at) ? Rectangle.Intersect(c.Target, c.Area) : Rectangle.Empty;
        // A box around a whole nameless window says nothing, so show the spot that was clicked.
        if (mark.IsEmpty || (c.Step?.Target.Name ?? "") == "" && FillsMost(mark.Size, c.Area.Size)) mark = Rectangle.Intersect(new Rectangle(at.X - 22, at.Y - 22, 44, 44), c.Area);
        mark.Offset(-c.Area.X, -c.Area.Y);
        var step = (c.Step ?? Step.Unnamed(c.Kind)) with { Kind = c.Kind };
        return new Shot { Step = c.Words == null ? step : step with { Text = c.Words(c.Kind) }, Png = c.Png, Mark = mark };
    }

    public void Dispose()
    {
        StopListening();
        _toPhotograph.CompleteAdding();
        _toIdentify.CompleteAdding();
    }
}

static class Recorder
{
    /// <summary>Command-line recording: stops by itself after a number of recognised clicks.</summary>
    public static Guide Record(int clicks, Action? onReady = null)
    {
        using var ui = new Control();
        _ = ui.Handle; // creates the window so other threads can post back to this one
        int count = 0;
        using var recording = new Recording(pictures: false);
        recording.Recorded += step =>
        {
            if (step == null) { Console.WriteLine("  (skipped: nothing recognisable there)"); return; }
            if (++count > clicks) return;
            Console.WriteLine($"  {count}. {step.Target.Name} [{step.Target.Type}] in {step.Process}");
            if (count == clicks) ui.BeginInvoke(new Action(Application.ExitThread));
        };
        // Announce readiness only once the message loop runs; earlier clicks would be lost.
        ui.BeginInvoke(new Action(() => { Console.WriteLine("  Ready: start clicking."); onReady?.Invoke(); }));
        Application.Run();
        var shots = recording.Stop().GetAwaiter().GetResult();
        return new Guide(2, shots.Select(s => s.Step).Where(s => s.CanPoint).Take(clicks).ToList());
    }
}
