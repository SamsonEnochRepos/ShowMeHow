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
}

/// <summary>Records clicks from creation until Stop. Create it on a thread with a message loop.</summary>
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
        public readonly ManualResetEventSlim Photographed = new();
    }

    static readonly int OwnProcess = Process.GetCurrentProcess().Id;

    readonly BlockingCollection<Click> _toPhotograph = new(), _toIdentify = new();
    readonly List<Click> _done = new();
    readonly bool _pictures;
    readonly Task _photographer, _identifier;
    readonly MouseWatcher _mouse;
    Click? _last;
    int _lastTime;

    /// <summary>Called on a background thread after each click has been looked up. Null means it could not be named.</summary>
    public event Action<Step?>? Recorded;

    public Recording(bool pictures)
    {
        _pictures = pictures;
        // Neither job may run inside the mouse hook: they are slow, and would make the mouse lag.
        _photographer = Task.Factory.StartNew(Photograph, TaskCreationOptions.LongRunning);
        _identifier = Task.Factory.StartNew(Identify, TaskCreationOptions.LongRunning);
        _mouse = new MouseWatcher(OnButton);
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
        _toPhotograph.Add(_last);
        _toIdentify.Add(_last);
    }

    void Photograph()
    {
        foreach (var click in _toPhotograph.GetConsumingEnumerable())
        {
            try
            {
                if (!_pictures) continue;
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
            finally { click.Photographed.Set(); }
        }
    }

    /// <summary>The clicked window, plus the app behind it when a menu was clicked.</summary>
    static Rectangle Area(Click click)
    {
        var at = new Point(click.At.X, click.At.Y);
        var screen = Screen.FromPoint(at).Bounds;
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
        try { _ = AutomationElement.RootElement.Current.Name; } // loads UI Automation, which is slow the first time
        catch (Exception) { }
        foreach (var click in _toIdentify.GetConsumingEnumerable())
        {
            try
            {
                click.Step = Finder.Capture(click.At, out var element, out var target);
                if (click.Step != null)
                {
                    // A click can start an animation that briefly stretches the button. If nobody is waiting, look again once it settles.
                    if (_pictures && _toIdentify.Count == 0 && !_toIdentify.IsAddingCompleted) Thread.Sleep(350);
                    var later = element!.Current.BoundingRectangle;
                    if (later.Contains(click.At.X, click.At.Y) && later.Width * later.Height < target.Width * target.Height) target = later;
                }
                if (!target.IsEmpty) click.Target = new Rectangle((int)target.X, (int)target.Y, (int)target.Width, (int)target.Height);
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

    /// <summary>Stops listening and returns every step once the last ones have been looked up.</summary>
    public async Task<List<Shot>> Stop()
    {
        _mouse.Dispose();
        _toPhotograph.CompleteAdding();
        _toIdentify.CompleteAdding();
        await Task.WhenAll(_photographer, _identifier).ConfigureAwait(false);
        lock (_done) return _done.Select(ToShot).ToList();
    }

    static Shot ToShot(Click c)
    {
        var at = new Point(c.At.X, c.At.Y);
        // The screen may have changed before the button was looked up; then trust only the click itself.
        var mark = c.Target.Contains(at) ? Rectangle.Intersect(c.Target, c.Area) : new Rectangle(at.X - 22, at.Y - 22, 44, 44);
        mark.Offset(-c.Area.X, -c.Area.Y);
        return new Shot { Step = (c.Step ?? Step.Unnamed(c.Kind)) with { Kind = c.Kind }, Png = c.Png, Mark = mark };
    }

    public void Dispose()
    {
        _mouse.Dispose();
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
