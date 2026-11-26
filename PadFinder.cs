using System.Runtime.InteropServices;

namespace XYOverlay;

/// <summary>
/// Finds a 2D knob pad of the game's Customization on the screen: two long, light axis lines crossing (with arrow
/// tips), about 260 px long on a 2560×1440 screen. The knob's centre travels 134 px each way from the crossing there
/// (measured 2026-10-31: corner knob at 2384,575 for an axis crossing at 2250,442), so the frame is crossing ± 134.
/// Works on a grayscale copy of the screen; nothing is read from the game itself.
/// </summary>
public static class PadFinder
{
    /// <summary>Half the knob's travel, in pixels of a 1440-high screen.</summary>
    public const double Half = 134;

    /// <summary>Half the length of the axis lines that are checked, in pixels of a 1440-high screen.</summary>
    private const double Arm = 115;

    private const byte Light = 58;

    /// <summary>
    /// The crossing nearest to <paramref name="hint"/> in a gray image (row-major, width × height), or null.
    /// <paramref name="k"/> = screen height / 1440.
    /// </summary>
    public static (int X, int Y)? Find(byte[] gray, int width, int height, (int X, int Y) hint, double k)
    {
        int arm = (int)Math.Round(Arm * k);
        if (width < 2 * arm + 3 || height < 2 * arm + 3)
        {
            return null;
        }

        // Prefix sums of light pixels down each column and along each row.
        var down = new int[(height + 1) * width];
        var along = new int[height * (width + 1)];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int lit = gray[y * width + x] >= Light ? 1 : 0;
                down[(y + 1) * width + x] = down[y * width + x] + lit;
                along[y * (width + 1) + x + 1] = along[y * (width + 1) + x] + lit;
            }
        }

        int full = 2 * arm + 1;
        int need = (int)(full * 0.8);
        (int X, int Y)? best = null;
        double bestDistance = double.MaxValue;
        int bestScore = 0;
        for (int cy = arm; cy < height - arm; cy++)
        {
            for (int cx = arm; cx < width - arm; cx++)
            {
                int vertical = down[(cy + arm + 1) * width + cx] - down[(cy - arm) * width + cx];
                if (vertical < need)
                {
                    continue;
                }

                int horizontal = along[cy * (width + 1) + cx + arm + 1] - along[cy * (width + 1) + cx - arm];
                if (horizontal < need)
                {
                    continue;
                }

                // Nearest pad to the hint; on the same pad (within a few pixels) the stronger crossing.
                double distance = Math.Sqrt(((cx - hint.X) * (double)(cx - hint.X)) + ((cy - hint.Y) * (double)(cy - hint.Y)));
                int score = vertical + horizontal;
                bool samePad = best is { } b && Math.Abs(b.X - cx) <= 6 && Math.Abs(b.Y - cy) <= 6;
                if (samePad ? score > bestScore : distance < bestDistance - 6)
                {
                    best = (cx, cy);
                    bestDistance = distance;
                    bestScore = score;
                }
            }
        }

        if (best is not { } found)
        {
            return null;
        }

        // The axis lines are about 2 px wide: take the brightest column and row of them.
        int bx = found.X, by = found.Y;
        long BrightColumn(int x)
        {
            long sum = 0;
            for (int y = found.Y - arm; y <= found.Y + arm; y++)
            {
                sum += gray[y * width + x];
            }

            return sum;
        }

        long BrightRow(int y)
        {
            long sum = 0;
            for (int x = found.X - arm; x <= found.X + arm; x++)
            {
                sum += gray[y * width + x];
            }

            return sum;
        }

        for (int d = -2; d <= 2; d++)
        {
            if (BrightColumn(found.X + d) > BrightColumn(bx))
            {
                bx = found.X + d;
            }

            if (BrightRow(found.Y + d) > BrightRow(by))
            {
                by = found.Y + d;
            }
        }

        return (bx, by);
    }

    /// <summary>A gray copy of a screen rectangle (pixels).</summary>
    public static byte[] Capture(int left, int top, int width, int height)
    {
        nint screen = GetDC(0);
        nint dc = CreateCompatibleDC(screen);
        nint bitmap = CreateCompatibleBitmap(screen, width, height);
        nint old = SelectObject(dc, bitmap);
        try
        {
            BitBlt(dc, 0, 0, width, height, screen, left, top, 0x00CC0020 | 0x40000000); // SRCCOPY | CAPTUREBLT
            var info = new BITMAPINFOHEADER
            {
                Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = width, Height = -height, Planes = 1, BitCount = 32,
            };
            var bgra = new byte[width * height * 4];
            SelectObject(dc, old);
            GetDIBits(dc, bitmap, 0, (uint)height, bgra, ref info, 0);
            var gray = new byte[width * height];
            for (int i = 0; i < gray.Length; i++)
            {
                gray[i] = (byte)((bgra[i * 4] * 29 + bgra[i * 4 + 1] * 150 + bgra[i * 4 + 2] * 77) >> 8);
            }

            return gray;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(dc);
            ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hwnd, nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint obj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(nint dest, int x, int y, int width, int height, nint src, int sx, int sy, int rop);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);
}
