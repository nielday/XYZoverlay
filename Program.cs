using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace XYOverlay;

/// <summary>
/// XY Overlay: a see-through X/Y grid laid over a 2D knob pad of the game (Customization > Chest Position, Lighting
/// Position...), with a marker at the X/Y to reach. Nothing is read from or sent to the game.
///   XYOverlay.exe                               the overlay and its panel
///   XYOverlay.exe --snapshot &lt;dir&gt; [image]   renders grid.png (over [image] if given) and panel.png, then exits
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        if (args.Length >= 2 && args[0] == "--snapshot")
        {
            Snapshot(args[1], args.Length >= 3 ? args[2] : null);
            return 0;
        }

        if (args.Length >= 4 && args[0] == "--find")
        {
            // --find <screenshot.png> <hint x> <hint y>: where the pad finder puts the frame on a screenshot.
            var source = new FormatConvertedBitmap(new BitmapImage(new Uri(Path.GetFullPath(args[1]))), PixelFormats.Gray8, null, 0);
            int w = source.PixelWidth, h = source.PixelHeight;
            var gray = new byte[w * h];
            source.CopyPixels(gray, w, 0);
            double half = PadFinder.Half * h / 1440.0;
            var found = PadFinder.Find(gray, w, h, (int.Parse(args[2]), int.Parse(args[3])), h / 1440.0);
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "xyoverlay-find.txt"),
                $"{args[1]}: {(found is { } c ? $"crossing {c.X},{c.Y} frame {c.X - half}-{c.X + half} x {c.Y - half}-{c.Y + half}" : "none")}\n");
            return 0;
        }

        Settings settings = Settings.Load();
        var overlay = new OverlayWindow(settings);
        var panel = new PanelWindow(settings, overlay, overlay.Surface);
        app.MainWindow = panel;
        overlay.Show();
        panel.Show();
        return app.Run();
    }

    private static void Snapshot(string dir, string? image)
    {
        Directory.CreateDirectory(dir);
        var settings = new Settings { X = 20.5, Y = 26 };
        var surface = new GridSurface { Unlocked = false };
        var panel = new PanelWindow(settings, null, surface);

        var host = new Grid { Width = 360, Height = 360, Background = new SolidColorBrush(Color.FromRgb(0x10, 0x14, 0x1C)) };
        if (image != null)
        {
            host.Children.Add(new Image { Source = new BitmapImage(new Uri(Path.GetFullPath(image))), Stretch = Stretch.Fill, Margin = new Thickness(GridSurface.Pad) });
        }

        host.Children.Add(surface);
        Save(host, Path.Combine(dir, "grid.png"));

        surface.Unlocked = true;
        surface.InvalidateVisual();
        Save(host, Path.Combine(dir, "grid-unlocked.png"));

        panel.Content = null;
        var panelHost = new Border { Background = new SolidColorBrush(Color.FromRgb(0x17, 0x20, 0x2E)), Child = panel.Body };
        Save(panelHost, Path.Combine(dir, "panel.png"));
    }

    private static void Save(FrameworkElement element, string path)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        png.Save(file);
    }
}
