using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Velopack;
using Velopack.Sources;

namespace PaperlessScan;

internal sealed record UpdatePreference(bool Automatic = true, bool IncludePrereleases = false);

/// <summary>Downloads new versions from GitHub and installs them after the app closes.</summary>
internal static class AppUpdates
{
    private const string Repository = "https://github.com/angeeinstein/paperless-scanner";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperlessScan", "updates.json");

    private static UpdateManager? manager;
    private static bool requested;
    private static bool windowsIsClosing;

    public static UpdatePreference Preference { get; private set; } = ReadPreference();

    /// <summary>False for a copy extracted from the ZIP, which cannot replace itself.</summary>
    public static bool IsInstalled => manager?.IsInstalled == true;

    public static string? CurrentVersion => manager?.CurrentVersion?.ToString();

    /// <summary>The downloaded version that waits for the app to close.</summary>
    public static string? ReadyVersion => Ready?.Version.ToString();

    private static VelopackAsset? Ready =>
        IsInstalled && (Preference.Automatic || requested) ? manager!.UpdatePendingRestart : null;

    /// <summary>Handles the installer's own calls. This must run before any window opens.</summary>
    public static void Start()
    {
        // Normally the update is installed on exit. This catches up if Windows was shut down instead.
        VelopackApp.Build().SetAutoApplyOnStartup(Preference.Automatic && !IsRunningTwice()).Run();
        manager = CreateManager(Preference.IncludePrereleases);
    }

    public static async Task CheckRegularlyAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        while (IsInstalled)
        {
            if (Preference.Automatic)
            {
                try
                {
                    await DownloadAsync(Preference.IncludePrereleases);
                }
                catch (Exception error)
                {
                    // Being offline is normal. The next check tries again.
                    Debug.WriteLine(error);
                }
            }
            await Task.Delay(CheckInterval);
        }
    }

    /// <summary>Checks now, even if automatic updates are off. Returns the new version, or null if there is none.</summary>
    public static async Task<string?> CheckNowAsync(bool includePrereleases, Action<string, int> progress)
    {
        string? version = await DownloadAsync(includePrereleases, progress);
        requested |= version is not null;
        return version;
    }

    private static async Task<string?> DownloadAsync(bool includePrereleases, Action<string, int>? progress = null)
    {
        var source = CreateManager(includePrereleases);
        if (await source.CheckForUpdatesAsync() is not { } update)
            return null;
        string version = update.TargetFullRelease.Version.ToString();
        progress?.Invoke(version, 0);
        await source.DownloadUpdatesAsync(update, percent => progress?.Invoke(version, percent));
        return version;
    }

    public static void Save(UpdatePreference preference)
    {
        Preference = preference;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
            File.WriteAllText(PreferencePath, JsonSerializer.Serialize(preference));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The choice still applies until the app closes.
        }
    }

    public static void WindowsIsClosing() => windowsIsClosing = true;

    public static void InstallOnExit()
    {
        // Windows could stop the installation halfway while it shuts down.
        if (windowsIsClosing)
            return;
        try
        {
            if (Ready is { } update && !IsRunningTwice())
                manager!.WaitExitThenApplyUpdates(update, silent: true, restart: false);
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
        }
    }

    private static UpdateManager CreateManager(bool includePrereleases) =>
        new(new GithubSource(Repository, null, includePrereleases));

    /// <summary>An update closes every copy of the app, so wait until the others are done.</summary>
    private static bool IsRunningTwice()
    {
        using var current = Process.GetCurrentProcess();
        var copies = Process.GetProcessesByName(current.ProcessName);
        int count = copies.Count(copy => copy.SessionId == current.SessionId);
        foreach (var copy in copies)
            copy.Dispose();
        return count > 1;
    }

    private static UpdatePreference ReadPreference()
    {
        try
        {
            if (File.Exists(PreferencePath))
                return JsonSerializer.Deserialize<UpdatePreference>(File.ReadAllText(PreferencePath)) ?? new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Debug.WriteLine(error);
        }
        return new();
    }
}
