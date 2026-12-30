using System;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D = System.Drawing;

namespace ShowMeHow;

/// <summary>
/// Shows a step's picture with its box, drawn by the same code and at the same proportions as the PDF.
/// The box can be dragged and resized, or areas covered, depending on Covering. All positions it reports are in picture pixels.
/// </summary>
sealed class PictureBoard : FrameworkElement
{
    BitmapSource? _image;
    D.Rectangle _mark, _before;
    MarkStyle _style = MarkStyle.Default;
    Grip _grip;
    bool _drawing;       // dragging out a new area, either a box or a cover
    Point? _start;
    Point _end;
    bool _covering;

    /// <summary>The box, and whether it was only a small step with the keyboard.</summary>
    public event Action<D.Rectangle, bool>? Moved;
    public event Action<D.Rectangle>? Covered;

    public PictureBoard()
    {
        Focusable = true;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        FocusVisualStyle = null; // a focused box shows filled handles instead
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    /// <summary>True: dragging covers private areas. False: dragging changes the box.</summary>
    public bool Covering
    {
        get => _covering;
        set { _covering = value; Cancel(); Cursor = _covering && _image != null ? Cursors.Cross : null; }
    }

    public void Show(BitmapSource? image, D.Rectangle mark, MarkStyle style)
    {
        (_image, _mark, _style) = (image, mark, style);
        Cancel();
    }

    void Cancel()
    {
        if (_start != null && !_drawing) _mark = _before;
        _start = null;
        _drawing = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }

    D.Size Picture => new(_image!.PixelWidth, _image.PixelHeight);

    /// <summary>Where the picture is drawn. The margin leaves room to grab a box that reaches the edge.</summary>
    Rect Area
    {
        get
        {
            const double margin = 14;
            double zoom = Math.Max(0.001, Math.Min((ActualWidth - 2 * margin) / _image!.PixelWidth, (ActualHeight - 2 * margin) / _image.PixelHeight));
            double w = _image.PixelWidth * zoom, h = _image.PixelHeight * zoom;
            return new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        }
    }

    D.Point ToPicture(Point p) { var a = Area; double zoom = a.Width / _image!.PixelWidth; return new((int)Math.Round((p.X - a.X) / zoom), (int)Math.Round((p.Y - a.Y) / zoom)); }

    public Point FromPicture(D.Point p) { var a = Area; double zoom = a.Width / _image!.PixelWidth; return new(a.X + p.X * zoom, a.Y + p.Y * zoom); }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle((Brush)FindResource("Board"), null, new Rect(RenderSize));
        if (ActualWidth < 40 || ActualHeight < 40) return;
        if (_image == null)
        {
            var text = new FormattedText("This step has no picture.", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, (Brush)FindResource("Muted"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point((ActualWidth - text.Width) / 2, (ActualHeight - text.Height) / 2));
            return;
        }
        var area = Area;
        dc.DrawImage(_image, area);
        dc.DrawImage(Overlay(area), new Rect(RenderSize));
        if (_drawing && _start is { } s)
        {
            var shade = _covering ? new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) : new SolidColorBrush(Color.FromArgb(50, _style.Paint.R, _style.Paint.G, _style.Paint.B));
            dc.DrawRectangle(shade, null, Rect.Intersect(new Rect(s, _end), area));
        }
        else if (!_covering && !_mark.IsEmpty)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(40, 40, 48)), 1.2);
            var fill = IsKeyboardFocused ? (Brush)FindResource("Accent") : Brushes.White;
            double zoom = area.Width / _image.PixelWidth, l = area.X + _mark.Left * zoom, t = area.Y + _mark.Top * zoom, r = area.X + _mark.Right * zoom, b = area.Y + _mark.Bottom * zoom;
            foreach (var x in new[] { l, (l + r) / 2, r })
                foreach (var y in new[] { t, (t + b) / 2, b })
                    if ((x != (l + r) / 2 || r - l > 36) && (y != (t + b) / 2 || b - t > 36) && (x != (l + r) / 2 || y != (t + b) / 2))
                        dc.DrawRoundedRectangle(fill, pen, new Rect(x - 4, y - 4, 8, 8), 2, 2);
        }
    }

    BitmapSource Overlay(Rect area)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        float zoom = (float)(area.Width * dpi.DpiScaleX / _image!.PixelWidth), scale = PdfWriter.MarkScale * zoom / PdfWriter.Zoom(Picture);
        var inside = D.Rectangle.Round(new D.RectangleF((float)(area.X * dpi.DpiScaleX), (float)(area.Y * dpi.DpiScaleY), _image.PixelWidth * zoom, _image.PixelHeight * zoom));
        using var layer = new D.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        if (!_mark.IsEmpty)
        {
            using var g = D.Graphics.FromImage(layer);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.SetClip(D.Rectangle.Inflate(inside, (int)(10 * scale), (int)(10 * scale)));
            Mark.Draw(g, D.Rectangle.Round(new D.RectangleF(inside.X + _mark.X * zoom, inside.Y + _mark.Y * zoom, _mark.Width * zoom, _mark.Height * zoom)), inside, scale, 0, _style);
        }
        var bits = layer.LockBits(new D.Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, layer.PixelFormat);
        try { return BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, bits.Scan0, bits.Stride * h, bits.Stride); }
        finally { layer.UnlockBits(bits); }
    }

    Grip GripAt(Point p) => _mark.IsEmpty ? Grip.None : BoxEdit.Hit(_mark, ToPicture(p), (int)Math.Ceiling(8 * _image!.PixelWidth / Area.Width));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (_image == null) return;
        _start = _end = e.GetPosition(this);
        _before = _mark;
        _grip = _covering ? Grip.None : GripAt(_end);
        _drawing = _grip == Grip.None;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_image == null) return;
        var p = e.GetPosition(this);
        if (_start is not { } s)
        {
            if (!_covering) Cursor = GripAt(p) switch
            {
                Grip.None => Cursors.Cross,
                Grip.Move => Cursors.SizeAll,
                Grip.Left or Grip.Right => Cursors.SizeWE,
                Grip.Top or Grip.Bottom => Cursors.SizeNS,
                Grip.Left | Grip.Top or Grip.Right | Grip.Bottom => Cursors.SizeNWSE,
                _ => Cursors.SizeNESW,
            };
            return;
        }
        _end = p;
        if (!_drawing)
        {
            double zoom = Area.Width / _image.PixelWidth;
            _mark = BoxEdit.Drag(_before, _grip, (int)Math.Round((p.X - s.X) / zoom), (int)Math.Round((p.Y - s.Y) / zoom), Picture);
        }
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_start is not { } s || _image == null) return;
        _end = e.GetPosition(this);
        var mark = _mark;
        bool drawing = _drawing;
        _start = null;
        _drawing = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        if (!drawing) { if (mark != _before) Moved?.Invoke(mark, false); return; }
        if (!_covering)
        {
            if (BoxEdit.Between(ToPicture(s), ToPicture(_end), Picture) is { IsEmpty: false } box) Moved?.Invoke(box, false);
            return;
        }
        if (Math.Abs(s.X - _end.X) < 4 || Math.Abs(s.Y - _end.Y) < 4) return;
        // Round outwards, so no edge of what was covered is left showing.
        var a = Area;
        double z = a.Width / _image.PixelWidth;
        var d = new Rect(s, _end);
        var cover = D.Rectangle.FromLTRB((int)Math.Floor((d.Left - a.X) / z), (int)Math.Floor((d.Top - a.Y) / z), (int)Math.Ceiling((d.Right - a.X) / z), (int)Math.Ceiling((d.Bottom - a.Y) / z));
        cover.Intersect(new D.Rectangle(D.Point.Empty, Picture));
        if (!cover.IsEmpty) Covered?.Invoke(cover);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { if (_start != null) Cancel(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _start != null) { Cancel(); e.Handled = true; return; }
        if (_image == null || _covering || _mark.IsEmpty || _start != null) return;
        int by = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 10 : 1;
        var (dx, dy) = e.Key switch { Key.Left => (-by, 0), Key.Right => (by, 0), Key.Up => (0, -by), Key.Down => (0, by), _ => (0, 0) };
        if (dx == 0 && dy == 0) return;
        e.Handled = true;
        var box = BoxEdit.Drag(_mark, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Grip.Right | Grip.Bottom : Grip.Move, dx, dy, Picture);
        if (box != _mark) Moved?.Invoke(box, true);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
}
