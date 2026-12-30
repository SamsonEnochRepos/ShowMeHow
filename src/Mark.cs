using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ShowMeHow;

enum LineSize { Thin, Medium, Thick }
enum MarkShape { Rectangle, Rounded, Ellipse }

/// <summary>Where the arrow comes from. Automatic uses the side with room.</summary>
enum ArrowSide { Automatic, Above, Below, Left, Right, Off }

/// <summary>How a step's box looks in its picture. The colour is text such as "#FF4500", so it saves and compares simply.</summary>
record MarkStyle
{
    public string Color { get; init; } = "#FF4500";
    public LineSize Line { get; init; } = LineSize.Medium;
    public MarkShape Shape { get; init; }
    public ArrowSide Arrow { get; init; }

    public static readonly MarkStyle Default = new();

    public Color Paint => IsColor(Color) ? ColorTranslator.FromHtml(Color) : System.Drawing.Color.OrangeRed;

    public static bool IsColor(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$");
}

/// <summary>The box and arrow, drawn the same way on the screen, in the guide window and in the PDF.</summary>
static class Mark
{
    /// <summary>Returns true when the arrow is below the target. Callers put their label at its tail.</summary>
    public static bool Draw(Graphics g, Rectangle target, Rectangle within, float scale = 1, int labelHeight = 0, MarkStyle? style = null)
    {
        int S(int n) => (int)(n * scale);
        style ??= MarkStyle.Default;
        target.Inflate(S(5), S(5));
        var (line, shaft) = style.Line switch { LineSize.Thin => (3, 6), LineSize.Thick => (9, 13), _ => (5, 9) };
        using (var ring = new Pen(style.Paint, line * scale))
        {
            if (style.Shape == MarkShape.Ellipse) g.DrawEllipse(ring, target);
            else if (style.Shape == MarkShape.Rounded) using (var path = Rounded(target, S(14))) g.DrawPath(ring, path);
            else g.DrawRectangle(ring, target);
        }

        var side = style.Arrow;
        if (side == ArrowSide.Automatic) side = target.Bottom + S(70) + labelHeight < within.Bottom ? ArrowSide.Below : ArrowSide.Above;
        if (side == ArrowSide.Off) return false;

        int x = target.Left + target.Width / 2, y = target.Top + target.Height / 2, gap = S(6), length = S(50);
        var (tip, tail) = side switch
        {
            ArrowSide.Below => (new Point(x, target.Bottom + gap), new Point(x, target.Bottom + gap + length)),
            ArrowSide.Left => (new Point(target.Left - gap, y), new Point(target.Left - gap - length, y)),
            ArrowSide.Right => (new Point(target.Right + gap, y), new Point(target.Right + gap + length, y)),
            _ => (new Point(x, target.Top - gap), new Point(x, target.Top - gap - length)),
        };
        if (labelHeight == 0) // in a picture: slide the arrow in, over the box if needed, rather than lose it off the edge
        {
            int dx = Math.Max(0, within.Left - tail.X) - Math.Max(0, tail.X - within.Right), dy = Math.Max(0, within.Top - tail.Y) - Math.Max(0, tail.Y - within.Bottom);
            tip.Offset(dx, dy);
            tail.Offset(dx, dy);
        }
        using var cap = new AdjustableArrowCap(3, 3);
        using var arrow = new Pen(style.Paint, shaft * scale) { CustomEndCap = cap };
        g.DrawLine(arrow, tail, tip);
        return side == ArrowSide.Below;
    }

    static GraphicsPath Rounded(Rectangle r, int radius)
    {
        int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>What part of a box is being dragged. Corners are two edges at once.</summary>
[Flags]
enum Grip { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16 }

/// <summary>Moving and resizing a box, in picture pixels. The result always stays inside the picture.</summary>
static class BoxEdit
{
    public const int Smallest = 12;

    /// <param name="reach">How far from an edge still counts as on it.</param>
    public static Grip Hit(Rectangle box, Point p, int reach)
    {
        if (!Rectangle.Inflate(box, reach, reach).Contains(p)) return Grip.None;
        // Small boxes keep a middle that can be dragged.
        int inX = Math.Min(reach, box.Width / 4), inY = Math.Min(reach, box.Height / 4);
        var grip = Grip.None;
        if (p.X <= box.Left + inX) grip |= Grip.Left; else if (p.X >= box.Right - inX) grip |= Grip.Right;
        if (p.Y <= box.Top + inY) grip |= Grip.Top; else if (p.Y >= box.Bottom - inY) grip |= Grip.Bottom;
        return grip == Grip.None ? Grip.Move : grip;
    }

    public static Rectangle Drag(Rectangle box, Grip grip, int dx, int dy, Size picture)
    {
        static int Limit(int n, int low, int high) => Math.Max(low, Math.Min(n, Math.Max(low, high)));
        if (grip == Grip.Move)
        {
            int w = Math.Min(box.Width, picture.Width), h = Math.Min(box.Height, picture.Height);
            return new Rectangle(Limit(box.X + dx, 0, picture.Width - w), Limit(box.Y + dy, 0, picture.Height - h), w, h);
        }
        int l = box.Left, t = box.Top, r = box.Right, b = box.Bottom;
        if (grip.HasFlag(Grip.Left)) l = Limit(l + dx, 0, r - Smallest);
        if (grip.HasFlag(Grip.Right)) r = Limit(r + dx, l + Smallest, picture.Width);
        if (grip.HasFlag(Grip.Top)) t = Limit(t + dy, 0, b - Smallest);
        if (grip.HasFlag(Grip.Bottom)) b = Limit(b + dy, t + Smallest, picture.Height);
        return Rectangle.FromLTRB(l, t, r, b);
    }

    /// <summary>A box between two corners in any order, or empty if it is too small to be meant.</summary>
    public static Rectangle Between(Point a, Point b, Size picture)
    {
        var box = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        box.Intersect(new Rectangle(Point.Empty, picture));
        return box.Width < Smallest || box.Height < Smallest ? Rectangle.Empty : box;
    }
}
