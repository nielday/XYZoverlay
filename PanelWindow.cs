using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace XYOverlay;

/// <summary>The small control window: the X/Y to aim at, lock (click through), look of the grid, and the help.</summary>
public sealed class PanelWindow : Window
{
    private const int HotLock = 1, HotHide = 2, HotSnap = 3;
    private const int ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000;

    private static readonly Brush Back = new SolidColorBrush(Color.FromRgb(0x17, 0x20, 0x2E));
    private static readonly Brush Fore = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xF5));
    private static readonly Brush Dim = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xBA));
    private static readonly Brush Gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x4A));

    private readonly Settings _settings;
    private readonly OverlayWindow? _overlay;
    private readonly GridSurface _surface;
    private readonly TextBox _x, _y;
    private readonly TextBlock _info = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _size = new() { Foreground = Dim, FontSize = 11 };
    private readonly TextBlock _status = new() { Foreground = Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private readonly Button _lock = new() { Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _hide = new() { Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 6, 0, 0) };

    public PanelWindow(Settings settings, OverlayWindow? overlay, GridSurface surface)
    {
        _settings = settings;
        _overlay = overlay;
        _surface = surface;
        Title = "Lưới X/Y";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.CanMinimize;
        Topmost = true;
        Background = Back;
        Foreground = Fore;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        _x = Number(settings.X);
        _y = Number(settings.Y);
        Content = Body = Build();
        Apply();

        if (overlay != null)
        {
            overlay.Changed += ShowSize;
            SourceInitialized += (_, _) =>
            {
                nint hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd)!.AddHook(Hook);
                RegisterHotKey(hwnd, HotLock, ModControl | ModAlt | ModNoRepeat, 0x4C); // L
                RegisterHotKey(hwnd, HotHide, ModControl | ModAlt | ModNoRepeat, 0x48); // H
                RegisterHotKey(hwnd, HotSnap, ModControl | ModAlt | ModNoRepeat, 0x53); // S
            };
            Closed += (_, _) =>
            {
                overlay.Remember();
                _settings.Save();
                overlay.Close();
            };
        }
    }

    /// <summary>The panel's content (also rendered alone for the snapshot).</summary>
    public FrameworkElement Body { get; }

    private FrameworkElement Build()
    {
        var root = new StackPanel { Margin = new Thickness(14), Width = 300 };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Label("X"));
        row.Children.Add(_x);
        row.Children.Add(Label("Y", 18));
        row.Children.Add(_y);
        root.Children.Add(row);
        root.Children.Add(new TextBlock
        {
            Text = "Nhập số như trang chỉnh hình (0-100, có thể có lẻ: 20.5). Mũi tên lên/xuống: ±1, Shift: ±0.1.",
            Foreground = Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
        });
        root.Children.Add(_info);

        _lock.Click += (_, _) => ToggleLock();
        _hide.Click += (_, _) => ToggleHide();
        root.Children.Add(_lock);
        root.Children.Add(_hide);
        var snap = new Button { Content = "Bắt vào ô gần nhất  (Ctrl+Alt+S)", Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 6, 0, 0), FontWeight = FontWeights.Bold };
        snap.Click += async (_, _) => await Snap();
        root.Children.Add(snap);
        root.Children.Add(_status);

        // Pixel by pixel: arrows move the grid, - and + shrink or grow the frame around its centre. Shift: 10 px.
        var nudge = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        for (int i = 0; i < 7; i++)
        {
            nudge.ColumnDefinitions.Add(new ColumnDefinition());
        }

        AddNudge(nudge, 0, "←", () => Step(-1, 0));
        AddNudge(nudge, 1, "↑", () => Step(0, -1));
        AddNudge(nudge, 2, "↓", () => Step(0, 1));
        AddNudge(nudge, 3, "→", () => Step(1, 0));
        AddNudge(nudge, 5, "−", () => StepSize(-1));
        AddNudge(nudge, 6, "+", () => StepSize(1));
        root.Children.Add(nudge);
        root.Children.Add(new TextBlock { Text = "Dịch lưới / thu nhỏ - phóng to từng 1 px (giữ Shift khi bấm: 10 px).", Foreground = Dim, FontSize = 11, Margin = new Thickness(0, 3, 0, 0) });

        var home = new Button { Content = "Về chỗ mặc định (ô Chest Position)", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 6, 0, 0) };
        home.Click += (_, _) =>
        {
            _overlay?.PlaceDefault();
            _settings.Save();
            ShowSize();
        };
        root.Children.Add(home);

        root.Children.Add(Check("Giữ khung vuông", _settings.KeepSquare, v => _settings.KeepSquare = v));
        root.Children.Add(Check("Đường dóng qua điểm", _settings.Guides, v => _settings.Guides = v));
        root.Children.Add(Check("Thêm vạch mỗi 5", _settings.Minor, v => _settings.Minor = v));
        root.Children.Add(Check("Hiện số trên lưới", _settings.Labels, v => _settings.Labels = v));
        root.Children.Add(Slider("Nền tối trong khung", 0, 0.6, _settings.Fill, v => _settings.Fill = v));
        root.Children.Add(Slider("Độ đậm của lưới", 0.3, 1, _settings.LineOpacity, v => _settings.LineOpacity = v));
        root.Children.Add(_size);

        root.Children.Add(new TextBlock
        {
            Text = "Cách căn: kéo lưới tới gần ô chỉnh của game rồi bấm \"Bắt vào ô gần nhất\" (Ctrl+Alt+S), hoặc chỉnh tay "
                + "bằng các nút từng pixel. Khung vàng là nơi TÂM núm đi tới được (núm sát góc thì tâm nằm đúng góc khung). "
                + "Khóa lại rồi kéo núm của game tới dấu ngắm vàng. Ctrl+Alt+L: khóa/mở, Ctrl+Alt+H: ẩn/hiện.",
            Foreground = Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
        });
        return root;
    }

    private static void AddNudge(Grid grid, int column, string text, Action act)
    {
        var button = new Button { Content = text, FontSize = 16, FontWeight = FontWeights.Bold, Padding = new Thickness(0, 2, 0, 2), Margin = new Thickness(1, 0, 1, 0) };
        button.Click += (_, _) => act();
        Grid.SetColumn(button, column);
        grid.Children.Add(button);
    }

    private static int Big => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;

    private void Step(int dx, int dy)
    {
        _overlay?.Nudge(dx * Big, dy * Big);
        _settings.Save();
        ShowSize();
    }

    private void StepSize(int d)
    {
        _overlay?.Grow(d * Big);
        _settings.Save();
        ShowSize();
    }

    private async Task Snap()
    {
        if (_overlay == null)
        {
            return;
        }

        if (!_overlay.IsVisible)
        {
            _overlay.Show();
        }

        bool found = await _overlay.SnapToPad();
        _settings.Save();
        _status.Text = found
            ? "Đã khớp khung vào ô gần nhất."
            : "Không thấy ô nào gần lưới: kéo lưới lại gần ô rồi bấm lại.";
        _status.Foreground = found ? Dim : Gold;
        ShowSize();
    }

    private TextBox Number(double value)
    {
        var box = new TextBox
        {
            Text = GridSurface.Fmt(value), Width = 80, FontSize = 22, FontWeight = FontWeights.Bold,
            Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x16, 0x21)), Foreground = Fore, CaretBrush = Fore,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x4A, 0x60)), Padding = new Thickness(6, 2, 6, 2),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        box.TextChanged += (_, _) => Apply();
        box.PreviewKeyDown += (_, e) =>
        {
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1;
            double d = e.Key == Key.Up ? step : e.Key == Key.Down ? -step : 0;
            if (d != 0)
            {
                box.Text = GridSurface.Fmt(Math.Clamp(Math.Round(Parse(box.Text) + d, 1), 0, 100));
                box.CaretIndex = box.Text.Length;
                e.Handled = true;
            }
        };
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        return box;
    }

    private static TextBlock Label(string text, double left = 0) => new()
    {
        Text = text, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Gold,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left, 0, 8, 0),
    };

    private CheckBox Check(string text, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Foreground = Fore, Margin = new Thickness(0, 8, 0, 0) };
        box.Click += (_, _) =>
        {
            set(box.IsChecked == true);
            Apply();
        };
        return box;
    }

    private FrameworkElement Slider(string text, double min, double max, double value, Action<double> set)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(new TextBlock { Text = text, Foreground = Fore });
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, SmallChange = 0.05, LargeChange = 0.1 };
        slider.ValueChanged += (_, e) =>
        {
            set(e.NewValue);
            Apply();
        };
        panel.Children.Add(slider);
        return panel;
    }

    private static double Parse(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? Math.Clamp(v, 0, 100) : 0;

    private void Apply()
    {
        if (_x == null || _y == null)
        {
            return;
        }

        double x = Parse(_x.Text), y = Parse(_y.Text);
        _settings.X = x;
        _settings.Y = y;
        _info.Inlines.Clear();
        _info.Inlines.Add(new System.Windows.Documents.Run($"Từ trái {GridSurface.Fmt(x)}%  ·  Từ trên {GridSurface.Fmt(100 - y)}%") { Foreground = Fore });
        _info.Inlines.Add(new System.Windows.Documents.LineBreak());
        _info.Inlines.Add(new System.Windows.Documents.Run($"Raw {GridSurface.Fmt((x - 50) * 2)} / {GridSurface.Fmt((y - 50) * 2)}") { Foreground = Dim, FontSize = 11 });

        _surface.ValueX = x;
        _surface.ValueY = y;
        _surface.Guides = _settings.Guides;
        _surface.Minor = _settings.Minor;
        _surface.Labels = _settings.Labels;
        _surface.Fill = _settings.Fill;
        _surface.LineOpacity = _settings.LineOpacity;
        _surface.InvalidateVisual();

        bool locked = _overlay?.Locked == true;
        _lock.Content = locked ? "Đang KHÓA: bấm xuyên qua lưới  (mở: Ctrl+Alt+L)" : "Đang CHỈNH lưới: kéo / đổi cỡ  (khóa: Ctrl+Alt+L)";
        _lock.Background = new SolidColorBrush(locked ? Color.FromRgb(0x2E, 0x6B, 0x3A) : Color.FromRgb(0x1F, 0x5A, 0x7A));
        _lock.Foreground = Brushes.White;
        _hide.Content = _overlay is { IsVisible: false } ? "Hiện lưới  (Ctrl+Alt+H)" : "Ẩn lưới  (Ctrl+Alt+H)";
        ShowSize();
    }

    private void ShowSize()
    {
        if (_overlay == null)
        {
            _size.Text = "Khung 300 × 300 px";
            return;
        }

        (int w, int h) = _overlay.FramePixels();
        _size.Text = $"Khung {w} × {h} px";
    }

    private void ToggleLock()
    {
        if (_overlay == null)
        {
            return;
        }

        _overlay.Locked = !_overlay.Locked;
        _overlay.Remember();
        _settings.Save();
        Apply();
    }

    private void ToggleHide()
    {
        if (_overlay == null)
        {
            return;
        }

        if (_overlay.IsVisible)
        {
            _overlay.Hide();
        }
        else
        {
            _overlay.Show();
        }

        Apply();
    }

    private nint Hook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x0312) // WM_HOTKEY
        {
            if (wParam == HotLock)
            {
                ToggleLock();
            }
            else if (wParam == HotHide)
            {
                ToggleHide();
            }
            else if (wParam == HotSnap)
            {
                _ = Snap();
            }

            handled = true;
        }

        return 0;
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint hwnd, int id, int modifiers, int virtualKey);
}
