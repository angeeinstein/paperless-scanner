using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using NAPS2.Scan;
using PaperlessScan.Christmas;
using static PaperlessScan.UiText;

namespace PaperlessScan;

public partial class SettingsWindow : Window
{
    private readonly ObservableCollection<UploadProfile> profiles;
    private readonly Guid? originalActiveId;
    private readonly ScannerProfile? originalScanner;

    internal SettingsWindow(PaperlessSettings settings, bool allowPaperlessChanges)
    {
        InitializeComponent();
        profiles = new(settings.Profiles);
        originalActiveId = settings.ActiveId;
        originalScanner = settings.Scanner;
        ProfilesList.ItemsSource = profiles;
        ProfilesList.SelectedItem = settings.ActiveProfile;
        PaperlessSetup.IsEnabled = allowPaperlessChanges;
        ProfileSelectionChanged(this, null);
        LanguageChoice.SelectedIndex = UiText.Language == "de" ? 1 : 0;
        ChristmasChoice.IsChecked = ChristmasTheme.Enabled;
        AutomaticUpdates.IsChecked = AppUpdates.Preference.Automatic;
        IncludePrereleases.IsChecked = AppUpdates.Preference.IncludePrereleases;
        AutomaticUpdates.IsEnabled = IncludePrereleases.IsEnabled = CheckUpdatesButton.IsEnabled = AppUpdates.IsInstalled;
        UpdateStatus.Text = !AppUpdates.IsInstalled ? T("UpdateNotInstalled")
            : AppUpdates.ReadyVersion is { } ready ? T("UpdateReady", ready) : T("CurrentVersion", AppUpdates.CurrentVersion!);
        MaxHeight = SystemParameters.WorkArea.Height;
        // The window grows downward when a section opens. Keep its buttons on the screen.
        SizeChanged += (_, _) => Top = Math.Max(SystemParameters.WorkArea.Top,
            Math.Min(Top, SystemParameters.WorkArea.Bottom - ActualHeight));
        SourceChoice.ItemsSource = ScanModeChoice.Options;
        SourceChoice.SelectedItem = ScanModeChoice.Options.First(option => option.Mode == (settings.Scanner?.Mode ?? ScanMode.Feeder));
        PaperSizeChoice.ItemsSource = Enum.GetValues<ScanPaperSize>();
        PaperSizeChoice.SelectedItem = settings.Scanner?.PaperSize ?? ScanPaperSize.A4;
        DriverChoice.SelectedIndex = settings.Scanner is { Driver: Driver.Twain } twain
            ? (twain.UseTwain64 ? 2 : 1)
            : 0;
        if (settings.Scanner is { } scanner)
        {
            DeviceChoice.ItemsSource = new[] { new DeviceOption(scanner.DeviceId, scanner.DeviceName) };
            DeviceChoice.SelectedIndex = 0;
            RotateBacks.IsChecked = scanner.RotateBacks;
        }
        ReviewBeforeSending.IsChecked = settings.Scanner?.ReviewBeforeSending ?? true;
    }

    internal PaperlessSettings? Result { get; private set; }

    internal void ShowPaperlessSetup() => PaperlessSetup.IsExpanded = true;

    private Driver SelectedDriver => DriverChoice.SelectedIndex is 1 or 2 ? Driver.Twain : Driver.Wia;
    private bool UseTwain64 => DriverChoice.SelectedIndex == 2;

    private void DriverChanged(object sender, SelectionChangedEventArgs args)
    {
        if (DeviceChoice is null)
            return;
        DeviceChoice.ItemsSource = null;
        ScannerHint.Text = T("ScannerHint");
    }

    private async void FindScanners(object sender, RoutedEventArgs args)
    {
        string? selected = (DeviceChoice.SelectedItem as DeviceOption)?.Id;
        FindButton.IsEnabled = false;
        DriverChoice.IsEnabled = false;
        SaveSettingsButton.IsEnabled = false;
        ScannerHint.Text = T("LookingForScanners");
        try
        {
            var devices = await ScannerService.FindAsync(SelectedDriver, UseTwain64);
            var choices = devices.Select(device => new DeviceOption(device.ID, device.Name)).ToArray();
            if (choices.Length == 0)
            {
                ScannerHint.Text = T("NoScannerFound");
                return;
            }
            DeviceChoice.ItemsSource = choices;
            DeviceChoice.SelectedItem = choices.FirstOrDefault(device => device.Id == selected)
                ?? (choices.Length == 1 ? choices[0] : null);
            ScannerHint.Text = T(choices.Length == 1 ? "ScannerFound" : "ChooseScanner");
        }
        catch (Exception error)
        {
            ScannerHint.Text = T("ListScannersFailed", error.Message);
        }
        finally
        {
            FindButton.IsEnabled = true;
            DriverChoice.IsEnabled = true;
            SaveSettingsButton.IsEnabled = true;
        }
    }

    private void ProfileSelectionChanged(object sender, SelectionChangedEventArgs? args)
    {
        if (EditProfileButton is null || RemoveProfileButton is null)
            return;
        EditProfileButton.IsEnabled = RemoveProfileButton.IsEnabled = ProfilesList.SelectedItem is UploadProfile;
    }

    private async void CheckForUpdates(object sender, RoutedEventArgs args)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = T("UpdateChecking");
        try
        {
            string? version = await AppUpdates.CheckNowAsync(IncludePrereleases.IsChecked == true,
                (found, percent) => Dispatcher.BeginInvoke(() =>
                {
                    if (!CheckUpdatesButton.IsEnabled)
                        UpdateStatus.Text = T("UpdateDownloading", found, percent);
                }));
            UpdateStatus.Text = version is null ? T("UpdateNone", AppUpdates.CurrentVersion!) : T("UpdateReady", version);
        }
        catch (Exception)
        {
            UpdateStatus.Text = T("UpdateFailed");
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void AddProfile(object sender, RoutedEventArgs args) => OpenProfileEditor(null);

    private void EditProfile(object sender, RoutedEventArgs args) => OpenProfileEditor(ProfilesList.SelectedItem as UploadProfile);

    private void OpenProfileEditor(UploadProfile? existing)
    {
        string? defaultAddress = profiles.FirstOrDefault()?.Connection.Server.AbsoluteUri;
        var editor = new ProfileWindow(existing, defaultAddress) { Owner = this };
        if (editor.ShowDialog() != true || editor.Profile is not { } updated)
            return;
        if (profiles.Any(profile => profile.Id != updated.Id && string.Equals(profile.Name, updated.Name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowError(T("DuplicateProfileName"));
            return;
        }
        if (existing is null)
            profiles.Add(updated);
        else
            profiles[profiles.IndexOf(existing)] = updated;
        ProfilesList.SelectedItem = updated;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void RemoveProfile(object sender, RoutedEventArgs args)
    {
        if (ProfilesList.SelectedItem is UploadProfile profile
            && UiPrompt.Show(this, T("RemoveProfilePrompt", profile.Name), T("Profiles"), MessageBoxButton.YesNo,
                MessageBoxResult.No) == MessageBoxResult.Yes)
            profiles.Remove(profile);
    }

    private void SaveSettings(object sender, RoutedEventArgs args)
    {
        try
        {
            var mode = (ScanModeChoice)SourceChoice.SelectedItem;
            var paperSize = (ScanPaperSize)PaperSizeChoice.SelectedItem;
            bool rotateBacks = RotateBacks.IsChecked == true, review = ReviewBeforeSending.IsChecked == true;
            // Without a new choice, keep the scanner that already works.
            ScannerProfile? scanner = DeviceChoice.SelectedItem is DeviceOption device
                ? new ScannerProfile(SelectedDriver, device.Id, device.Name, mode.Mode, rotateBacks, paperSize, review) { UseTwain64 = UseTwain64 }
                : originalScanner is null ? null
                : originalScanner with { Mode = mode.Mode, RotateBacks = rotateBacks, PaperSize = paperSize, ReviewBeforeSending = review };
            var settings = new PaperlessSettings(scanner, profiles.ToArray(), originalActiveId);
            settings.Save();
            SaveLanguage(LanguageChoice.SelectedIndex == 1 ? "de" : "en");
            ChristmasTheme.Save(ChristmasChoice.IsChecked == true);
            AppUpdates.Save(new(AutomaticUpdates.IsChecked == true, IncludePrereleases.IsChecked == true));
            Result = settings;
            DialogResult = true;
        }
        catch (ArgumentException error)
        {
            ShowError(error.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            ShowError(T("SaveSettingsFailed"));
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private sealed record DeviceOption(string Id, string Name);
}

internal sealed record ScanModeChoice(ScanMode Mode, string NameKey, string InstructionsKey)
{
    public string Name => T(NameKey);
    public string Instructions => T(InstructionsKey);

    public static IReadOnlyList<ScanModeChoice> Options { get; } =
    [
        new(ScanMode.Feeder, "FeederMode", "FeederHelp"),
        new(ScanMode.Glass, "GlassMode", "GlassHelp"),
        new(ScanMode.GlassMultiple, "FlatbedMode", "FlatbedHelp"),
        new(ScanMode.Duplex, "DuplexMode", "DuplexHelp"),
        new(ScanMode.ManualDuplex, "ManualDuplexMode", "ManualDuplexHelp"),
    ];
}
