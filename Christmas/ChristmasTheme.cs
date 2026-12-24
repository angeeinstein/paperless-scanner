using System.IO;

namespace PaperlessScan.Christmas;

/// <summary>Seasonal decoration. See Christmas/README.md for how to remove it.</summary>
internal static class ChristmasTheme
{
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperlessScan", "christmas");

    public static bool Enabled { get; private set; } = ReadPreference();

    public static bool IsActive => Enabled && IsSeason(DateTime.Today);

    internal static bool IsSeason(DateTime day) => day.Month == 12 || (day.Month == 1 && day.Day <= 6);

    public static void Save(bool enabled)
    {
        Enabled = enabled;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
            File.WriteAllText(PreferencePath, enabled ? "on" : "off");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The choice still applies until the app closes.
        }
    }

    private static bool ReadPreference()
    {
        try
        {
            return !File.Exists(PreferencePath) || File.ReadAllText(PreferencePath).Trim() != "off";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
