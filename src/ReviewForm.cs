using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ShowMeHow;

/// <summary>Check and fix a recording, then save it as a live guide and a PDF.</summary>
sealed class ReviewForm : Form
{
    readonly List<Shot> _shots;
    readonly TextBox _title = new() { Dock = DockStyle.Fill, Text = "My guide" };
    readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly TextBox _text = new() { Dock = DockStyle.Fill };
    readonly Picture _picture = new() { Dock = DockStyle.Fill };
    readonly TextBox _link = new() { Dock = DockStyle.Fill };
    readonly Label _status = new() { AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
    readonly Button _undo;
    readonly Stack<(Shot Shot, byte[] Png)> _hidden = new();
    bool _loading, _unsaved = true;
    string _zipped = ""; // the steps inside the last live guide, to notice later edits

    public ReviewForm(List<Shot> shots)
    {
        _shots = shots;
        Text = "ShowMeHow: check your guide";
        Icon = TrayApp.AppIcon();
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1100, 720);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;

        _undo = Button("Undo cover", UndoHide);
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, Padding = new Padding(10) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        for (int i = 0; i < 6; i++) grid.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

        grid.Controls.Add(Line(("Title:", _title)), 0, 0);
        grid.SetColumnSpan(grid.GetControlFromPosition(0, 0)!, 2);
        grid.Controls.Add(new Label { Text = "Steps", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(Line(("What to do:", _text)), 1, 1);
        grid.Controls.Add(_list, 0, 2);
        grid.Controls.Add(_picture, 1, 2);
        grid.Controls.Add(Row(Button("Up", () => Move(-1)), Button("Down", () => Move(1)), Button("Add note", AddNote), Button("Delete", Delete)), 0, 3);
        grid.Controls.Add(Row(_undo, new Label { Text = "Drag on the picture to cover anything private.", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }), 1, 3);

        var share = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
        share.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        share.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        share.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        share.Controls.Add(Button("1. Create live guide", CreateZip), 0, 0);
        share.Controls.Add(new Label { Text = "Optional. Makes a zip to upload, for example to Google Drive. Share it with \"Anyone with the link\".", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, 1, 0);
        share.Controls.Add(new Label { Text = "2. Paste its link here:", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, 0, 1);
        share.Controls.Add(_link, 1, 1);
        share.Controls.Add(Button("3. Create PDF", CreatePdf), 2, 1);
        grid.Controls.Add(share, 0, 4);
        grid.SetColumnSpan(share, 2);
        _status.Text = "Before sharing, check every step and picture for names or other private details.";
        grid.Controls.Add(_status, 0, 5);
        grid.SetColumnSpan(_status, 2);
        Controls.Add(grid);

        _list.SelectedIndexChanged += (_, _) => { if (!_loading) ShowStep(); };
        _text.TextChanged += (_, _) => EditText();
        _title.TextChanged += (_, _) => _unsaved = true;
        _picture.Covered += Hide;
        FormClosing += (_, e) =>
        {
            if (_unsaved && e.CloseReason != CloseReason.WindowsShutDown && MessageBox.Show(this,
                "Close without saving a PDF of the latest changes?\n\nThis recording cannot be opened again.", "ShowMeHow", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.No)
                e.Cancel = true;
        };
        FillList(0);
    }

    static Button Button(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(4, 2, 4, 2) };
        b.Click += (_, _) => click();
        return b;
    }

    static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        row.Controls.AddRange(controls);
        return row;
    }

    static TableLayoutPanel Line((string Label, Control Box) item)
    {
        var line = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.Controls.Add(new Label { Text = item.Label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        line.Controls.Add(item.Box, 1, 0);
        return line;
    }

    Shot? Current => _list.SelectedIndex >= 0 && _list.SelectedIndex < _shots.Count ? _shots[_list.SelectedIndex] : null;

    void FillList(int select)
    {
        _loading = true;
        _list.Items.Clear();
        for (int i = 0; i < _shots.Count; i++) _list.Items.Add($"{i + 1}. {_shots[i].Step.Instruction}");
        _list.SelectedIndex = Math.Min(select, _shots.Count - 1);
        _loading = false;
        ShowStep();
    }

    void ShowStep()
    {
        _loading = true;
        _text.Text = Current?.Step.Instruction ?? "";
        _text.Enabled = Current != null;
        _picture.Show(Current);
        _undo.Enabled = _hidden.Count > 0;
        _loading = false;
    }

    void EditText()
    {
        if (_loading || Current is not { } shot) return;
        shot.Step = shot.Step with { Text = _text.Text.Trim() };
        _unsaved = _loading = true;
        _list.Items[_list.SelectedIndex] = $"{_list.SelectedIndex + 1}. {shot.Step.Instruction}";
        _loading = false;
    }

    new void Move(int by)
    {
        int from = _list.SelectedIndex, to = from + by;
        if (from < 0 || to < 0 || to >= _shots.Count) return;
        (_shots[from], _shots[to]) = (_shots[to], _shots[from]);
        _unsaved = true;
        FillList(to);
    }

    void AddNote()
    {
        int at = _list.SelectedIndex + 1;
        _shots.Insert(at, new Shot { Step = Step.Unnamed(StepKind.Note, "Type your name") });
        _unsaved = true;
        FillList(at);
        _text.Focus();
        _text.SelectAll();
    }

    void Delete()
    {
        if (Current is not { } shot) return;
        int at = _list.SelectedIndex;
        _shots.Remove(shot);
        _unsaved = true;
        FillList(at);
    }

    void Hide(Rectangle area)
    {
        if (Current is not { Png: { } png } shot) return;
        _hidden.Push((shot, png));
        shot.Png = Cover(png, area);
        _unsaved = true;
        ShowStep();
    }

    void UndoHide()
    {
        if (_hidden.Count == 0) return;
        var (shot, png) = _hidden.Pop();
        shot.Png = png;
        _unsaved = true;
        if (_shots.Contains(shot)) _list.SelectedIndex = _shots.IndexOf(shot);
        ShowStep();
    }

    /// <summary>Paints a solid block into the picture itself. A blur could sometimes be reversed.</summary>
    public static byte[] Cover(byte[] png, Rectangle area)
    {
        using var image = Decode(png);
        using (var g = Graphics.FromImage(image)) g.FillRectangle(Brushes.Black, area);
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public static Bitmap Decode(byte[] png)
    {
        using var stream = new MemoryStream(png);
        using var image = Image.FromStream(stream);
        return new Bitmap(image); // a copy, so the stream can be closed
    }

    Guide ToGuide() => new(2, _shots.Select(s => s.Step).ToList()) { Title = Heading };

    string Heading => _title.Text.Trim() is { Length: > 0 } t ? t : "My guide";

    string OutputPath(string extension)
    {
        var name = Package.SafeName(Heading);
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ShowMeHow", name);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name + extension);
    }

    /// <summary>Saves a file and shows it in its folder. Asks before replacing an existing one.</summary>
    bool Save(string extension, Action<string> write)
    {
        if (_shots.Count == 0) { Warn("Add at least one step first."); return false; }
        try
        {
            var path = OutputPath(extension);
            if (File.Exists(path) && MessageBox.Show(this, $"Replace the existing file?\n\n{path}", "ShowMeHow", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No) return false;
            Cursor = Cursors.WaitCursor;
            write(path);
            _status.Text = $"Saved {path}";
            Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn($"The file could not be saved. If it is open in another program, close it and try again.\n\n{e.Message}");
            return false;
        }
        finally { Cursor = Cursors.Default; }
    }

    void Warn(string text) => MessageBox.Show(this, text, "ShowMeHow", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    void CreateZip()
    {
        var guide = ToGuide();
        if (Save(".zip", path => Package.Create(path, guide))) _zipped = guide.ToJson();
    }

    /// <summary>Null means the link cannot be used. Only https, so the button cannot open files or programs.</summary>
    public static Uri? ParseLink(string text) => Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    void CreatePdf()
    {
        Uri? link = null;
        if (_link.Text.Trim() != "")
        {
            link = ParseLink(_link.Text);
            if (link == null) { Warn("The link must start with https://"); return; }
            if (_zipped != ToGuide().ToJson() && MessageBox.Show(this,
                "The steps are different from the last live guide you created here, so the PDF and the live guide may not match.\n\nCreate the PDF anyway?", "ShowMeHow", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.No) return;
        }
        else if (_zipped != "" && MessageBox.Show(this, "No link was pasted, so the PDF will only have pictures.\n\nContinue?", "ShowMeHow", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No) return;

        if (Save(".pdf", path => PdfWriter.Write(path, Heading, _shots, link))) _unsaved = false;
    }

    /// <summary>Shows a step's picture with its arrow, and reports areas dragged over it in picture pixels.</summary>
    sealed class Picture : Control
    {
        Bitmap? _image;
        Rectangle _mark;
        Point? _start;
        Point _end;
        public event Action<Rectangle>? Covered;

        public Picture()
        {
            DoubleBuffered = ResizeRedraw = true;
            BackColor = Color.FromArgb(230, 230, 230);
        }

        public void Show(Shot? shot)
        {
            _image?.Dispose();
            _image = shot?.Png is { } png ? Decode(png) : null;
            _mark = shot?.Mark ?? Rectangle.Empty;
            _start = null;
            Cursor = _image == null ? Cursors.Default : Cursors.Cross;
            Invalidate();
        }

        float Zoom => Math.Min((float)Width / _image!.Width, (float)Height / _image.Height);
        PointF Corner => new((Width - _image!.Width * Zoom) / 2, (Height - _image.Height * Zoom) / 2);

        Rectangle Dragged => _start is { } s ? Rectangle.FromLTRB(Math.Min(s.X, _end.X), Math.Min(s.Y, _end.Y), Math.Max(s.X, _end.X), Math.Max(s.Y, _end.Y)) : Rectangle.Empty;

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_image == null)
            {
                TextRenderer.DrawText(e.Graphics, "This step has no picture.", Font, ClientRectangle, Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            float zoom = Zoom;
            var c = Corner;
            var area = Rectangle.Round(new RectangleF(c.X, c.Y, _image.Width * zoom, _image.Height * zoom));
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(_image, area);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Mark.Draw(e.Graphics, Rectangle.Round(new RectangleF(c.X + _mark.X * zoom, c.Y + _mark.Y * zoom, _mark.Width * zoom, _mark.Height * zoom)), area, 0.6f);
            if (_start != null) using (var shade = new SolidBrush(Color.FromArgb(150, Color.Black))) e.Graphics.FillRectangle(shade, Dragged);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_image != null && e.Button == MouseButtons.Left) _start = _end = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_start == null) return;
            _end = e.Location;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_start == null || _image == null) return;
            _end = e.Location;
            var d = Dragged;
            _start = null;
            Invalidate();
            if (d.Width < 4 || d.Height < 4) return;
            // Round outwards, so no edge of what was covered is left showing.
            var area = Rectangle.FromLTRB((int)Math.Floor((d.Left - Corner.X) / Zoom), (int)Math.Floor((d.Top - Corner.Y) / Zoom),
                (int)Math.Ceiling((d.Right - Corner.X) / Zoom), (int)Math.Ceiling((d.Bottom - Corner.Y) / Zoom));
            area.Intersect(new Rectangle(Point.Empty, _image.Size));
            if (!area.IsEmpty) Covered?.Invoke(area);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _image?.Dispose();
            base.Dispose(disposing);
        }
    }
}
