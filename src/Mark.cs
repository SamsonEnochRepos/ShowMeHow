using System.Drawing;
using System.Drawing.Drawing2D;

namespace ShowMeHow;

/// <summary>The orange box and arrow, drawn the same way on the screen, in the review window and in the PDF.</summary>
static class Mark
{
    /// <summary>Returns true when the arrow is below the target. Callers put their label at its tail.</summary>
    public static bool Draw(Graphics g, Rectangle target, Rectangle within, float scale = 1, int labelHeight = 0)
    {
        int S(int n) => (int)(n * scale);
        target.Inflate(S(5), S(5));
        using var ring = new Pen(Color.OrangeRed, 5 * scale);
        g.DrawRectangle(ring, target);
        bool below = target.Bottom + S(70) + labelHeight < within.Bottom;
        int x = target.Left + target.Width / 2, tip = below ? target.Bottom + S(6) : target.Top - S(6);
        using var cap = new AdjustableArrowCap(3, 3);
        using var arrow = new Pen(Color.OrangeRed, 9 * scale) { CustomEndCap = cap };
        g.DrawLine(arrow, x, below ? tip + S(50) : tip - S(50), x, tip);
        return below;
    }
}
