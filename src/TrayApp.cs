using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ShowMeHow;

/// <summary>Sits near the clock and starts or stops recording with Ctrl+Alt+R.</summary>
sealed class TrayApp : ApplicationContext
{
    public const string Shortcut = "Ctrl+Alt+R";

    sealed class HotKey : NativeWindow, IDisposable
    {
        readonly Action _pressed;
        public bool Registered { get; }

        public HotKey(Action pressed)
        {
            _pressed = pressed;
            CreateHandle(new CreateParams());
            Registered = Native.RegisterHotKey(Handle, 1, 0x1 | 0x2 | 0x4000 /* Alt, Ctrl, no repeat */, (uint)Keys.R);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) _pressed();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Native.UnregisterHotKey(Handle, 1);
            DestroyHandle();
        }
    }

    readonly NotifyIcon _icon;
    readonly ToolStripMenuItem _toggle;
    readonly HotKey _hotKey;
    Recording? _recording;
    Badge? _badge;
    ReviewForm? _review;
    bool _busy;

    public TrayApp(bool quiet)
    {
        _toggle = new ToolStripMenuItem("", null, (_, _) => Toggle(fromTray: true));
        var menu = new ContextMenuStrip();
        menu.Items.Add(_toggle);
        menu.Items.Add("Exit", null, (_, _) => Exit());
        _icon = new NotifyIcon { Icon = AppIcon(), ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Toggle(fromTray: true); };
        _hotKey = new HotKey(() => Toggle(fromTray: false));
        ShowState();

        if (!_hotKey.Registered)
            _icon.ShowBalloonTip(8000, "ShowMeHow", $"Another program already uses {Shortcut}. Click this icon to start and stop recording instead.", ToolTipIcon.Warning);
        else if (!quiet)
            _icon.ShowBalloonTip(5000, "ShowMeHow is ready", $"Press {Shortcut} to start recording, and again to stop.", ToolTipIcon.Info);
    }

    public static Icon AppIcon() => Icon.ExtractAssociatedIcon(Package.ThisExe)!;

    void ShowState()
    {
        var how = _hotKey.Registered ? $" ({Shortcut})" : "";
        _toggle.Text = (_recording == null ? "Start recording" : "Stop recording") + how;
        _icon.Text = _recording == null ? "ShowMeHow" + how : "ShowMeHow is recording";
    }

    async void Toggle(bool fromTray)
    {
        if (_busy) return;
        if (_recording == null)
        {
            if (_review is { IsDisposed: false })
            {
                _review.WindowState = FormWindowState.Normal;
                _review.Activate();
                _icon.ShowBalloonTip(4000, "ShowMeHow", "Finish or close this guide before recording another one.", ToolTipIcon.Info);
                return;
            }
            _recording = new Recording(pictures: true);
            _badge = new Badge(() => Toggle(fromTray: false));
            _recording.Recorded += _ => _badge?.Count();
            _badge.Show();
            ShowState();
            return;
        }

        _busy = true;
        var recording = _recording;
        try
        {
            _badge!.Finishing();
            var shots = await recording.Stop();
            if (fromTray) DropTrayClicks(shots);
            if (shots.Count == 0) _icon.ShowBalloonTip(4000, "ShowMeHow", "Nothing was recorded.", ToolTipIcon.Info);
            else
            {
                _review = new ReviewForm(shots);
                _review.Show();
                _review.Activate();
            }
        }
        catch (Exception e) { MessageBox.Show($"The recording could not be opened.\n\n{e.Message}", "ShowMeHow", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally
        {
            recording.Dispose();
            _badge?.Dispose();
            _badge = null;
            _recording = null;
            _busy = false;
            ShowState();
        }
    }

    /// <summary>Stopping from the tray means clicking the taskbar, which is not part of the task.</summary>
    static void DropTrayClicks(List<Shot> shots)
    {
        for (int i = 0; i < 2 && shots.Count > 0; i++)
            if (shots[shots.Count - 1].Step.Window.Class is "Shell_TrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland")
                shots.RemoveAt(shots.Count - 1);
    }

    void Exit()
    {
        if (_recording != null && MessageBox.Show("Stop recording and lose these steps?", "ShowMeHow", MessageBoxButtons.YesNo) == DialogResult.No) return;
        if (_review is { IsDisposed: false })
        {
            _review.Close();
            if (!_review.IsDisposed) return; // the person chose to keep working
        }
        _recording?.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _hotKey.Dispose();
        ExitThread();
    }
}

/// <summary>A small always-visible sign that recording is on. It never appears in the pictures.</summary>
sealed class Badge : Form
{
    readonly Label _text = new() { AutoSize = true, ForeColor = Color.White, Location = new Point(12, 11) };
    int _count;

    public Badge(Action stop)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(190, 30, 20);
        Font = new Font("Segoe UI", 10, FontStyle.Bold);
        ShowInTaskbar = false;
        TopMost = true;
        var button = new Button { Text = "Stop", BackColor = Color.White, FlatStyle = FlatStyle.Flat, AutoSize = true };
        button.Click += (_, _) => stop();
        Controls.Add(_text);
        Controls.Add(button);
        _text.Text = "● Recording: 000 clicks";
        button.Location = new Point(_text.PreferredWidth + 20, 6);
        ClientSize = new Size(button.Right + button.PreferredSize.Width - button.Width + 8, button.PreferredSize.Height + 12);
        _text.Text = "● Recording";
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + 6);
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetWindowDisplayAffinity(Handle, 0x11); // leave out of screenshots
    }

    public void Count()
    {
        try { BeginInvoke(new Action(() => _text.Text = $"● Recording: {++_count} click{(_count == 1 ? "" : "s")}")); }
        catch (InvalidOperationException) { } // already closed
    }

    public void Finishing()
    {
        foreach (Control c in Controls) c.Enabled = c is Label;
        _text.Text = "Finishing...";
    }
}
