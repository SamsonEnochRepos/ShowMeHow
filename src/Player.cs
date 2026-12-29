using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ShowMeHow;

/// <summary>Click-through layer over every monitor that draws the arrow and instruction.</summary>
sealed class Overlay : Form
{
    Rectangle? _target;
    string _text = "";

    public Overlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        BackColor = TransparencyKey = Color.Magenta;
        ShowInTaskbar = false;
        TopMost = DoubleBuffered = true;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x20 | 0x80 | 0x80000 | 0x8000000; // transparent, tool window, layered, no-activate
            return p;
        }
    }

    public void Point(Rectangle? target, string text)
    {
        // Other always-on-top windows can cover us, so go back to the front (without moving, resizing or taking focus).
        Native.SetWindowPos(Handle, Native.TopMost, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        if (target == _target && text == _text) return;
        (_target, _text) = (target, text);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_text == "") return;
        var g = e.Graphics; // no smoothing: it would blend with the transparency colour
        using var font = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
        var size = Size.Ceiling(g.MeasureString(_text, font, 600));
        var screen = _target is { } t0 ? Screen.FromRectangle(t0).WorkingArea : Screen.PrimaryScreen!.WorkingArea;
        screen.Offset(-Left, -Top);
        Rectangle label;

        if (_target is { } t)
        {
            t.Offset(-Left, -Top);
            bool below = Mark.Draw(g, t, screen, 1, size.Height);
            int x = t.Left + t.Width / 2;
            label = new Rectangle(x - size.Width / 2 - 10, below ? t.Bottom + 61 : t.Top - 73 - size.Height, size.Width + 20, size.Height + 12);
        }
        else label = new Rectangle(screen.Left + (screen.Width - size.Width) / 2, screen.Top + 30, size.Width + 20, size.Height + 12);

        label.X = Math.Max(screen.Left, Math.Min(label.X, screen.Right - label.Width));
        g.FillRectangle(Brushes.Black, label);
        g.DrawString(_text, font, Brushes.White, new RectangleF(label.X + 10, label.Y + 6, size.Width, size.Height));
    }
}

/// <summary>Small control window. It never takes focus, and moves aside when it would cover the target.</summary>
sealed class PlayerPanel : Form
{
    readonly Label _text = new() { Dock = DockStyle.Fill, Padding = new Padding(8) };
    readonly Button _back, _next;

    public PlayerPanel(Action<int> move, Action stop)
    {
        Text = "ShowMeHow";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        ControlBox = false;
        StartPosition = FormStartPosition.Manual;
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(360, 150);
        ShowInTaskbar = false;
        TopMost = true;
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4) };
        Button Add(string text, Action click)
        {
            var b = new Button { Text = text, AutoSize = true };
            b.Click += (_, _) => click();
            row.Controls.Add(b);
            return b;
        }
        _back = Add("Back", () => move(-1));
        _next = Add("Skip", () => move(1));
        Add("Stop", stop);
        Controls.Add(_text);
        Controls.Add(row);
        Place(false);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80 | 0x8000000; // tool window, never takes focus
            return p;
        }
    }

    void Place(bool left)
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(left ? area.Left + 12 : area.Right - Width - 12, area.Bottom - Height - 12);
    }

    public void Show(string text, bool first, bool waitsForClick, Rectangle? target)
    {
        _text.Text = text;
        _back.Enabled = !first;
        _next.Text = waitsForClick ? "Skip" : "Next";
        if (target is not { } t) return;
        t.Inflate(80, 80); // leave room for the arrow too
        if (!t.IntersectsWith(Bounds)) return;
        Place(left: Left > Screen.PrimaryScreen!.WorkingArea.Width / 2);
    }
}

static class Player
{
    /// <summary>Guides the user through every step. Never clicks for them. Returns false if they stopped early.</summary>
    public static bool Play(Guide guide, CancellationToken cancel = default, Action<int, Rectangle, string>? onTarget = null)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        using var clicked = new AutoResetEvent(false);
        using var moved = new AutoResetEvent(false);
        int move = 0, own = System.Diagnostics.Process.GetCurrentProcess().Id;
        using var overlay = new Overlay();
        overlay.Show();
        using var panel = new PlayerPanel(by => { Interlocked.Exchange(ref move, by); moved.Set(); }, stop.Cancel);
        panel.Show();
        var gate = new object();
        var current = Rectangle.Empty;
        var kind = StepKind.Click;
        bool pressed = false, finished = false;
        int clicks = 0, lastClick = 0;
        string browser = ""; // the browser to press Enter in, during a step that asks for it

        using var mouse = new MouseWatcher((msg, p) =>
        {
            lock (gate)
            {
                if (kind == StepKind.Type) return; // clicking the box is not the same as finishing
                bool right = msg is Native.WM_RBUTTONDOWN or Native.WM_RBUTTONUP;
                if (right != (kind == StepKind.RightClick)) return;
                bool inside = current.Contains(p.X, p.Y) && Native.ProcessAt(p) != own;
                if (msg is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN) { pressed = inside; return; }
                if (!pressed || !inside) return;
                pressed = false;
                if (kind == StepKind.DoubleClick)
                {
                    int now = Environment.TickCount;
                    clicks = clicks > 0 && unchecked((uint)(now - lastClick)) <= Native.GetDoubleClickTime() + 100 ? clicks + 1 : 1;
                    lastClick = now;
                    if (clicks < 2) return;
                }
                current = Rectangle.Empty;
                clicked.Set();
            }
        });

        // A search box in a browser stays where it is after Enter, so watch for the key itself.
        using var keys = new KeyWatcher(_ => { }, () =>
        {
            lock (gate)
            {
                if (browser == "" || current.IsEmpty || Shell.ProcessOf(Native.GetForegroundWindow()) != browser) return;
                (browser, current) = ("", Rectangle.Empty);
                clicked.Set();
            }
        });

        var worker = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < guide.Steps.Count;)
                {
                    var step = guide.Steps[i];
                    string head = $"Step {i + 1} of {guide.Steps.Count}";
                    void Show(Rectangle? r, string label, string text) => overlay.BeginInvoke(new Action(() =>
                    {
                        overlay.Point(r, label);
                        panel.Show($"{head}\n{text}", i == 0, step.CanPoint && step.Kind != StepKind.Type, r);
                    }));
                    bool inBrowser = step.Kind == StepKind.Type && Web.IsBrowser(step.WindowProcess);
                    lock (gate) (current, kind, clicks, pressed, browser) = (Rectangle.Empty, step.Kind, 0, false, inBrowser ? step.WindowProcess : "");
                    clicked.Reset();
                    int signal, gone = 0;
                    bool shown = false;
                    do
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        if (!step.CanPoint)
                        {
                            var hint = step.Kind == StepKind.Note ? "" : $"\nNo arrow for this one. The PDF shows the spot in step {i + 1}.";
                            Show(null, "", $"{step.Instruction}{hint}\nPress Next when done.");
                        }
                        else
                        {
                            var found = Finder.Find(step);
                            var b = Finder.VisibleRect(found);
                            var rect = b.IsEmpty ? Rectangle.Empty : new Rectangle((int)b.X, (int)b.Y, (int)b.Width, (int)b.Height);
                            lock (gate) current = rect;
                            if (step.Kind == StepKind.Type && !inBrowser)
                            {
                                // Search and Run close themselves after Enter. Look twice, because they flicker while opening.
                                gone = rect.IsEmpty ? gone + 1 : 0;
                                shown |= !rect.IsEmpty;
                                if (shown && gone >= 2) { signal = 0; break; }
                            }
                            if (rect.IsEmpty) Show(null, "", $"{step.Instruction}\nLooking for it{(step.Site == "" ? "" : $" on {step.Site}")}: {found.Reason}.");
                            else
                            {
                                Show(rect, $"{head}: {step.Instruction}",
                                    // Windows keeps these two in front of every ordinary program, including the arrow.
                                    step.Window.Class == Shell.PanelClass ? $"{step.Instruction}\nWindows does not let the arrow appear over this menu." : step.Instruction);
                                onTarget?.Invoke(i, rect, found.Reason);
                            }
                        }
                        signal = WaitHandle.WaitAny(new WaitHandle[] { clicked, moved, stop.Token.WaitHandle }, 250);
                    } while (signal is WaitHandle.WaitTimeout or 2);
                    i = Math.Max(0, i + (signal == 0 ? 1 : Interlocked.Exchange(ref move, 0)));
                    Console.WriteLine($"  {head}: {(signal == 0 ? "done" : "moved on")}");
                }
                finished = true;
            }
            catch (OperationCanceledException) { }
            finally { overlay.BeginInvoke(new Action(Application.ExitThread)); }
        });
        Application.Run();
        worker.GetAwaiter().GetResult();
        return finished;
    }

    /// <summary>What someone sees after opening a live guide they were sent.</summary>
    public static void PlayForReceiver(Guide guide)
    {
        var title = guide.Title == "" ? "ShowMeHow guide" : guide.Title;
        while (true)
        {
            using (var start = new StartForm(title, guide.Steps.Count))
                if (start.ShowDialog() != DialogResult.OK) return;
            if (Play(guide))
            {
                using var front = new Form { TopMost = true }; // so the message is not hidden behind the app
                MessageBox.Show(front, "You have finished every step.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
    }
}

sealed class StartForm : Form
{
    public StartForm(string title, int steps)
    {
        Text = "ShowMeHow";
        Icon = TrayApp.AppIcon();
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var start = new Button { Text = "Start", AutoSize = true, DialogResult = DialogResult.OK, Padding = new Padding(12, 4, 12, 4) };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel, Padding = new Padding(12, 4, 12, 4) };
        var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
        row.Controls.AddRange(new Control[] { start, close });
        var column = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(20), Dock = DockStyle.Fill };
        var limit = new Size(460, 0);
        column.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI", 16, FontStyle.Bold), AutoSize = true, MaximumSize = limit, UseMnemonic = false });
        column.Controls.Add(new Label
        {
            Text = $"{steps} step{(steps == 1 ? "" : "s")}. An arrow will point at each button, and you do the clicking.\n\nThis guide never clicks or types for you. Only follow it if you trust the person who sent it.",
            AutoSize = true, MaximumSize = limit, Margin = new Padding(3, 10, 3, 0),
        });
        column.Controls.Add(row);
        Controls.Add(column);
        AcceptButton = start;
        CancelButton = close;
    }
}
