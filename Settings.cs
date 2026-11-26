using System.IO;
using System.Text.Json;

namespace XYOverlay;

/// <summary>What the tool remembers between runs (%AppData%\XYOverlay\settings.json).</summary>
public sealed class Settings
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 300;
    public double X { get; set; } = 50;
    public double Y { get; set; } = 50;
    public bool KeepSquare { get; set; } = true;
    public bool Guides { get; set; } = true;
    public bool Minor { get; set; }
    public bool Labels { get; set; } = true;
    public double Fill { get; set; }
    public double LineOpacity { get; set; } = 0.9;

    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XYOverlay", "settings.json");

    public static Settings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // A settings file that cannot be written only loses the next run's position.
        }
    }
}
