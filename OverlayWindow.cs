using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace XYOverlay;

/// <summary>
/// The transparent window that holds the grid. Unlocked: drag anywhere to move it, drag an edge or corner to resize,
/// arrows move it 1 px (Shift 10), Ctrl+arrows resize. Locked: clicks go through to the game underneath.
/// </summary>
public sealed class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    private const int WmNcHitTest = 0x84;
    private const int WmNcLButtonDblClk = 0xA3;
    private const int WmSizing = 0x214;

    private readonly Settings _settings;
    private nint _hwnd;
    private bool _locked;

    public OverlayWindow(Settings settings)
    {
        _settings = settings;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Title = "XY Overlay";
        Width = Math.Max(80, settings.Width);
        Height = Math.Max(80, settings.Height);
        bool placed = !double.IsNaN(settings.Left) && OnScreen(settings.Left, settings.Top);
        if (placed)
        {
            Left = settings.Left;
            Top = settings.Top;
        }

        Surface = new GridSurface { Unlocked = true };
        Content = Surface;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(_hwnd)!.AddHook(Hook);
            ApplyStyle();
            if (!placed)
            {
                PlaceDefault();
            }
        };
        KeyDown += OnKey;
        SizeChanged += (_, _) => Changed?.Invoke();
        LocationChanged += (_, _) => Changed?.Invoke();

        // Some games put themselves on top again: keep the grid above them without taking the focus.
        var top = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        top.Tick += (_, _) =>
        {
            if (_hwnd != 0 && IsVisible)
            {
                SetWindowPos(_hwnd, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
        };
        top.Start();
    }

    public GridSurface Surface { get; }

    /// <summary>Moved or resized.</summary>
    public event Action? Changed;

    public bool Locked
    {
        get => _locked;
        set
        {
            _locked = value;
            Surface.Unlocked = !value;
            Surface.InvalidateVisual();
            ApplyStyle();
        }
    }

    /// <summary>The frame's size in screen pixels.</summary>
    public (int W, int H) FramePixels()
    {
        DpiScale dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        Rect f = Surface.Frame;
        return ((int)Math.Round(f.Width * dpi.DpiScaleX), (int)Math.Round(f.Height * dpi.DpiScaleY));
    }

    /// <summary>Screen height / 1440: the game's UI scales with the screen's height (1080p: 0.75; 3440×1440: 1).</summary>
    public double Scale => SystemParameters.PrimaryScreenHeight * Dpi.DpiScaleY / 1440;

    private DpiScale Dpi => System.Windows.Media.VisualTreeHelper.GetDpi(this);

    /// <summary>
    /// The frame on Customization > Body Shape > Chest Position, measured on a 2560×1440 screen on 2026-10-31: axis
    /// crossing at 2250,836, the knob's centre travels ± <see cref="PadFinder.Half"/> px.
    /// </summary>
    public void PlaceDefault()
    {
        // Anchored to the right edge like the game's panel: 310 px from it on 2560×1440.
        double k = Scale, screenW = SystemParameters.PrimaryScreenWidth * Dpi.DpiScaleX;
        PlaceFrame(screenW - 310 * k, 836 * k, PadFinder.Half * k);
    }

    /// <summary>The frame centred on (cx, cy) with half its size = <paramref name="half"/>, all in screen pixels.</summary>
    public void PlaceFrame(double cx, double cy, double half)
    {
        DpiScale dpi = Dpi;
        Left = (cx - half) / dpi.DpiScaleX - GridSurface.Pad;
        Top = (cy - half) / dpi.DpiScaleY - GridSurface.Pad;
        Width = 2 * half / dpi.DpiScaleX + 2 * GridSurface.Pad;
        Height = 2 * half / dpi.DpiScaleY + 2 * GridSurface.Pad;
        Remember();
    }

    /// <summary>The frame's centre and half size in screen pixels.</summary>
    public (double X, double Y, double HalfW, double HalfH) FrameOnScreen()
    {
        DpiScale dpi = Dpi;
        double left = (Left + GridSurface.Pad) * dpi.DpiScaleX, top = (Top + GridSurface.Pad) * dpi.DpiScaleY;
        double w = (Width - 2 * GridSurface.Pad) * dpi.DpiScaleX, h = (Height - 2 * GridSurface.Pad) * dpi.DpiScaleY;
        return (left + w / 2, top + h / 2, w / 2, h / 2);
    }

    /// <summary>Moves the grid by whole screen pixels.</summary>
    public void Nudge(int dx, int dy)
    {
        DpiScale dpi = Dpi;
        Left += dx / dpi.DpiScaleX;
        Top += dy / dpi.DpiScaleY;
        Remember();
    }

    /// <summary>Grows (or shrinks) the frame by <paramref name="d"/> pixels on each side, keeping its centre.</summary>
    public void Grow(int d)
    {
        (double x, double y, double hw, double hh) = FrameOnScreen();
        if (_settings.KeepSquare)
        {
            PlaceFrame(x, y, Math.Max(20, hw + d));
            return;
        }

        DpiScale dpi = Dpi;
        Left -= d / dpi.DpiScaleX;
        Top -= d / dpi.DpiScaleY;
        Width = Math.Max(80, Width + 2 * d / dpi.DpiScaleX);
        Height = Math.Max(80, Height + 2 * d / dpi.DpiScaleY);
        Remember();
    }

    /// <summary>
    /// Looks at the screen around the grid (the grid itself made invisible for a moment) and puts the frame on the
    /// nearest knob pad. False when none is found.
    /// </summary>
    public async Task<bool> SnapToPad()
    {
        (double x, double y, _, _) = FrameOnScreen();
        double k = Scale;
        int screenW = (int)Math.Round(SystemParameters.PrimaryScreenWidth * Dpi.DpiScaleX);
        int screenH = (int)Math.Round(SystemParameters.PrimaryScreenHeight * Dpi.DpiScaleY);
        int reach = (int)(700 * k);
        int left = Math.Max(0, (int)x - reach), top = Math.Max(0, (int)y - reach);
        int right = Math.Min(screenW, (int)x + reach), bottom = Math.Min(screenH, (int)y + reach);
        if (right - left < 50 || bottom - top < 50)
        {
            return false;
        }

        double opacity = Opacity;
        Opacity = 0;
        await Task.Delay(120);
        byte[] gray;
        try
        {
            gray = PadFinder.Capture(left, top, right - left, bottom - top);
        }
        finally
        {
            Opacity = opacity;
        }

        (int X, int Y)? found = PadFinder.Find(gray, right - left, bottom - top, ((int)x - left, (int)y - top), k);
        if (found is not { } c)
        {
            return false;
        }

        PlaceFrame(left + c.X, top + c.Y, PadFinder.Half * k);
        return true;
    }

    public void Remember()
    {
        _settings.Left = Left;
        _settings.Top = Top;
        _settings.Width = Width;
        _settings.Height = Height;
    }

    private void ApplyStyle()
    {
        if (_hwnd == 0)
        {
            return;
        }

        int style = GetWindowLong(_hwnd, GwlExStyle) | WsExToolWindow;
        style = _locked ? style | WsExTransparent | WsExNoActivate : style & ~(WsExTransparent | WsExNoActivate);
        SetWindowLong(_hwnd, GwlExStyle, style);
    }

    private nint Hook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (_locked)
        {
            return 0;
        }

        if (msg == WmNcHitTest)
        {
            // Edges resize, everything else moves the window (the system does both, smoothly).
            int sx = (short)(lParam.ToInt64() & 0xFFFF), sy = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
            GetWindowRect(hwnd, out RECT r);
            int edge = (int)Math.Round(10 * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
            bool left = sx < r.Left + edge, right = sx >= r.Right - edge, top = sy < r.Top + edge, bottom = sy >= r.Bottom - edge;
            handled = true;
            return (top, bottom, left, right) switch
            {
                (true, _, true, _) => 13,
                (true, _, _, true) => 14,
                (_, true, true, _) => 16,
                (_, true, _, true) => 17,
                (true, _, _, _) => 12,
                (_, true, _, _) => 15,
                (_, _, true, _) => 10,
                (_, _, _, true) => 11,
                _ => 2,
            };
        }

        if (msg == WmNcLButtonDblClk)
        {
            handled = true; // no maximize on a double click
            return 0;
        }

        if (msg == WmSizing && _settings.KeepSquare)
        {
            var r = Marshal.PtrToStructure<RECT>(lParam);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            switch ((int)wParam)
            {
                case 1: // left
                case 2: // right
                    r.Bottom = r.Top + w;
                    break;
                case 3: // top
                case 6: // bottom
                    r.Right = r.Left + h;
                    break;
                case 4: // top left
                case 5: // top right
                    r.Top = r.Bottom - w;
                    break;
                default: // bottom corners
                    r.Bottom = r.Top + w;
                    break;
            }

            Marshal.StructureToPtr(r, lParam, false);
            handled = true;
            return 1;
        }

        return 0;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_locked)
        {
            return;
        }

        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        bool size = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        (double dx, double dy) = e.Key switch
        {
            Key.Left => (-step, 0.0),
            Key.Right => (step, 0.0),
            Key.Up => (0.0, -step),
            Key.Down => (0.0, step),
            _ => (0.0, 0.0),
        };
        if (dx == 0 && dy == 0)
        {
            return;
        }

        e.Handled = true;
        if (!size)
        {
            Left += dx;
            Top += dy;
            return;
        }

        double grow = dx != 0 ? dx : -dy;
        Width = Math.Max(80, Width + grow);
        Height = _settings.KeepSquare ? Width : Math.Max(80, Height + (dy != 0 ? -dy : 0));
    }

    private static bool OnScreen(double left, double top) =>
        left > SystemParameters.VirtualScreenLeft - 50 && top > SystemParameters.VirtualScreenTop - 50
        && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50
        && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
