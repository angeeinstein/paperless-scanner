using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace PaperlessScan;

internal static class UiText
{
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperlessScan", "language");
    private static readonly Dictionary<string, string> English = Read("en");
    private static readonly Dictionary<string, string> German = Read("de");
    private static ResourceDictionary? resources;

    public static string Language { get; private set; } = "en";

    public static void Initialize()
    {
        string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        try
        {
            if (File.Exists(PreferencePath))
                language = File.ReadAllText(PreferencePath).Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Use the Windows display language when the preference cannot be read.
        }
        Apply(language);
    }

    public static void SaveLanguage(string language)
    {
        string folder = Path.GetDirectoryName(PreferencePath)!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, language);
            File.Move(temporary, PreferencePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        Apply(language);
    }

    internal static void Apply(string language)
    {
        Language = language == "de" ? "de" : "en";
        var strings = new ResourceDictionary();
        foreach (var (key, value) in Language == "de" ? German : English)
            strings[key] = value;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        if (resources is not null)
            dictionaries.Remove(resources);
        resources = strings;
        dictionaries.Add(strings);
    }

    public static string T(string key, params object?[] values)
    {
        var dictionary = Language == "de" ? German : English;
        var text = dictionary.TryGetValue(key, out string? translation) ? translation : English[key];
        return values.Length == 0 ? text : string.Format(CultureInfo.GetCultureInfo(Language), text, values);
    }

    private static Dictionary<string, string> Read(string language)
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream($"PaperlessScan.Localization.{language}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}
