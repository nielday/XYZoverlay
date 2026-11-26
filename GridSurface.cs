using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace XYOverlay;

/// <summary>
/// The grid: a dashed yellow frame = where the knob's centre can travel, X 0..100 left to right, Y 0..100 bottom to
/// top (as the game and aion2.dbmod.net count), a line every 10 (every 5 optional), the 50 lines stronger, and the
/// target marker. Every line has a dark edge so it reads on light and dark backgrounds alike.
/// </summary>
public sealed class GridSurface : FrameworkElement
{
    /// <summary>Room around the frame, for the numbers and for grabbing the edges.</summary>
    public const double Pad = 30;

    private static readonly Color Light = Color.FromRgb(0xE8, 0xF4, 0xFF);
    private static readonly Color Gold = Color.FromRgb(0xFF, 0xD2, 0x4A);
    private static readonly Color Edit = Color.FromRgb(0x4A, 0xD8, 0xFF);

    public double ValueX { get; set; } = 50;
    public double ValueY { get; set; } = 50;
    public bool Unlocked { get; set; }
    public bool Guides { get; set; } = true;
    public bool Minor { get; set; }
    public bool Labels { get; set; } = true;
    public double Fill { get; set; }
    public double LineOpacity { get; set; } = 0.9;

    /// <summary>The frame inside the element.</summary>
    public Rect Frame => new(Pad, Pad, Math.Max(10, ActualWidth - 2 * Pad), Math.Max(10, ActualHeight - 2 * Pad));

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        Rect f = Frame;

        // A window pixel with alpha 0 lets clicks through: unlocked, the whole window keeps a light tint to be grabbed.
        if (Unlocked)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x38, 0x10, 0x18, 0x24)), null, all);
            var editPen = new Pen(new SolidColorBrush(Edit), 1.5) { DashStyle = new DashStyle([4, 3], 0) };
            dc.DrawRectangle(null, editPen, new Rect(0.75, 0.75, Math.Max(0, all.Width - 1.5), Math.Max(0, all.Height - 1.5)));
        }

        if (Fill > 0)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(Fill * 255), 0x0A, 0x10, 0x1A)), null, f);
        }

        double step = Minor ? 5 : 10;
        for (double v = 0; v <= 100.001; v += step)
        {
            bool major = Math.Abs(v % 10) < 0.001;
            bool centre = Math.Abs(v - 50) < 0.001;
            if (v < 0.001 || v > 99.999)
            {
                continue; // the frame draws these
            }

            double t = centre ? 2.6 : major ? 1.6 : 0.9;
            double a = LineOpacity * (major ? 1 : 0.6);
            double x = f.Left + v / 100 * f.Width;
            double y = f.Bottom - v / 100 * f.Height;
            Line(dc, new Point(x, f.Top), new Point(x, f.Bottom), Light, a, t);
            Line(dc, new Point(f.Left, y), new Point(f.Right, y), Light, a, t);
        }

        var dash = new DashStyle([5, 3], 0);
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), 4) { DashStyle = dash }, f);
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Gold), 2) { DashStyle = dash }, f);

        if (Labels)
        {
            for (int v = 0; v <= 100; v += 10)
            {
                double x = f.Left + v / 100.0 * f.Width;
                double y = f.Bottom - v / 100.0 * f.Height;
                Text(dc, v.ToString(CultureInfo.InvariantCulture), new Point(x, f.Top - 4), 11, Light, 0.5, 1);
                Text(dc, v.ToString(CultureInfo.InvariantCulture), new Point(f.Left - 5, y), 11, Light, 1, 0.5);
            }

            Text(dc, "X →", new Point(f.Right, f.Bottom + 4), 11, Gold, 1, 0);
            Text(dc, "Y", new Point(f.Left - 5, f.Top - 16), 11, Gold, 1, 0.5);
        }

        double px = f.Left + Math.Clamp(ValueX, 0, 100) / 100 * f.Width;
        double py = f.Bottom - Math.Clamp(ValueY, 0, 100) / 100 * f.Height;
        if (Guides)
        {
            Line(dc, new Point(px, f.Top), new Point(px, f.Bottom), Gold, 0.85, 1.2, dash);
            Line(dc, new Point(f.Left, py), new Point(f.Right, py), Gold, 0.85, 1.2, dash);
        }

        // The marker: a ring and a cross, like the target on aion2.dbmod.net.
        var c = new Point(px, py);
        var shadow = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)), 4.5);
        var gold = new Pen(new SolidColorBrush(Gold), 2.2);
        foreach (Pen pen in new[] { shadow, gold })
        {
            dc.DrawEllipse(null, pen, c, 7, 7);
            dc.DrawLine(pen, new Point(px - 15, py), new Point(px - 7, py));
            dc.DrawLine(pen, new Point(px + 7, py), new Point(px + 15, py));
            dc.DrawLine(pen, new Point(px, py - 15), new Point(px, py - 7));
            dc.DrawLine(pen, new Point(px, py + 7), new Point(px, py + 15));
        }

        dc.DrawEllipse(new SolidColorBrush(Gold), null, c, 1.6, 1.6);

        string tag = $"X {Fmt(ValueX)}  Y {Fmt(ValueY)}";
        bool right = px < f.Left + f.Width * 0.6;
        bool below = py < f.Top + 26;
        Text(dc, tag, new Point(px + (right ? 14 : -14), py + (below ? 14 : -14)), 12, Gold, right ? 0 : 1, below ? 0 : 1);
    }

    public static string Fmt(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static void Line(DrawingContext dc, Point a, Point b, Color color, double alpha, double thickness, DashStyle? dash = null)
    {
        var under = new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.6 * 255), 0, 0, 0)), thickness + 2) { DashStyle = dash ?? DashStyles.Solid };
        var over = new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), color.R, color.G, color.B)), thickness) { DashStyle = dash ?? DashStyles.Solid };
        dc.DrawLine(under, a, b);
        dc.DrawLine(over, a, b);
    }

    /// <summary>Text with a dark outline. (ax, ay): which point of the text sits at <paramref name="at"/> (0..1).</summary>
    private void Text(DrawingContext dc, string text, Point at, double size, Color color, double ax, double ay)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var origin = new Point(at.X - ft.Width * ax, at.Y - ft.Height * ay);
        Geometry g = ft.BuildGeometry(origin);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), 3) { LineJoin = PenLineJoin.Round }, g);
        dc.DrawGeometry(new SolidColorBrush(color), null, g);
    }
}
