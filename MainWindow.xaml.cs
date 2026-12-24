using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PaperlessScan.Christmas;
using static PaperlessScan.UiText;

namespace PaperlessScan;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<ScanPage> pages = [];
    private PaperlessSettings settings = PaperlessSettings.Empty;
    private string? importedPdf;
    private ScannerProfile? unfinishedDuplex;
    private Guid? pendingTask;
    private Guid? pendingProfileId;
    private ScanHints? draftHints;
    private QueuedScanHints? pendingHints;
    private CancellationTokenSource? statusWaitCancellation;
    private bool uploadUncertain;
    private bool lastImportSucceeded;
    private int rotatedPages;
    private bool busy;
    private bool zoomed;
    private ScanPage? detailPage;
    private bool updatingProfilePicker;

    public MainWindow()
    {
        InitializeComponent();
        PageList.ItemsSource = pages;
        try
        {
            settings = PaperlessSettings.Load();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or FormatException or CryptographicException)
        {
            StatusText.Text = T("RestoreSettings");
        }
        ScanModePicker.ItemsSource = ScanModeChoice.Options;
        SelectDefaultMode();
        UpdateProfilePicker();
        ShowChristmasTheme();
        Refresh();
        Loaded += async (_, _) => await DeliverQueuedHints();
    }

    private void ShowChristmasTheme()
    {
        ChristmasScene.Visibility = ChristmasLogoHat.Visibility = ChristmasHomeHat.Visibility = ChristmasGreeting.Visibility =
            ChristmasTheme.IsActive ? Visibility.Visible : Visibility.Collapsed;
    }

    // Answers stay queued if the app was closed or offline before their note could be added.
    private async Task DeliverQueuedHints()
    {
        var profiles = settings.Profiles;
        foreach (var entry in await Task.Run(QueuedScanHints.LoadAll))
        {
            var profile = profiles.FirstOrDefault(item => item.Id == entry.ProfileId && item.Connection.Server == entry.Server);
            if (profile is not null)
                await entry.TryDeliverAsync(profile.Connection);
        }
    }

    private bool HasDocument => pages.Count > 0 || importedPdf is not null;

    private ScanModeChoice SelectedMode =>
        ScanModePicker.SelectedItem as ScanModeChoice ?? ScanModeChoice.Options[0];

    private void SelectDefaultMode()
    {
        ScanModePicker.SelectedItem = ScanModeChoice.Options.First(option => option.Mode == (settings.Scanner?.Mode ?? ScanMode.Feeder));
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs args)
    {
        lastImportSucceeded = false;
        Refresh();
    }

    private async void StartScanning(object sender, RoutedEventArgs args)
    {
        if (settings.Scanner is not { } configured)
        {
            ConfigureConnection();
            return;
        }

        lastImportSucceeded = false;
        rotatedPages = 0;
        var profile = configured with { Mode = SelectedMode.Mode };
        await RunAsync(T("StartingScanner"), T("ScanFailed"), async () =>
        {
            AddPages(await Acquire(profile, T("Scanning")));
            if (profile.Mode == ScanMode.GlassMultiple)
            {
                string prompt = T("ScanAnotherPrompt");
                bool failed = false;
                while (UiPrompt.Show(this, prompt, T("ScanAnother"), MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    try
                    {
                        var added = await Acquire(profile, T("Scanning"));
                        AddPages([.. added.Select(page => page with { Number = pages.Count + page.Number })]);
                        prompt = T("ScanAnotherPrompt");
                        failed = false;
                    }
                    catch (Exception error)
                    {
                        prompt = T("ScanAnotherFailed", error.Message);
                        failed = true;
                    }
                }
                // A page may be missing, so do not send the document without a review.
                if (failed)
                    profile = profile with { ReviewBeforeSending = true };
            }
            if (profile.Mode == ScanMode.ManualDuplex)
            {
                unfinishedDuplex = profile;
                if (!await FinishManualDuplex())
                    return;
            }
            await FinishScan(profile);
        });
    }

    private Task<IReadOnlyList<ScanPage>> Acquire(ScannerProfile profile, string stage)
    {
        StatusText.Text = $"{stage}…";
        var progress = new Progress<int>(count => StatusText.Text = $"{stage}… {DescribePageCount(count)}");
        return Task.Run(() => ScannerService.ScanAsync(profile, progress));
    }

    private async Task<bool> FinishManualDuplex()
    {
        ScannerProfile profile = unfinishedDuplex!;
        ScanPage[] fronts = pages.ToArray();
        string instructions = T("FlipStack");
        string prompt = instructions;

        while (true)
        {
            StatusText.Text = T("WaitingBacks");
            if (UiPrompt.Show(this, prompt, T("LoadBacks"), MessageBoxButton.OKCancel) != MessageBoxResult.OK)
            {
                StatusText.Text = T("FrontsReady");
                return false;
            }

            var backs = await Acquire(profile, T("ScanningBacks"));
            if (backs.Count != fronts.Length)
            {
                prompt = T("DuplexCountMismatch", fronts.Length, backs.Count, instructions);
                continue;
            }

            StatusText.Text = T("ComparingSides");
            int matches = await Task.Run(() => PageChecks.CountPossibleRepeatedFronts(fronts, backs));
            if (matches > 0)
            {
                var answer = UiPrompt.Show(this, T("SimilarSides", matches, backs.Count), T("CheckSides"),
                    MessageBoxButton.YesNoCancel, MessageBoxResult.No);
                if (answer == MessageBoxResult.Cancel)
                {
                    StatusText.Text = T("FrontsReady");
                    return false;
                }
                if (answer == MessageBoxResult.No)
                {
                    prompt = instructions;
                    continue;
                }
            }

            if (profile.RotateBacks)
                backs = backs.Select(page => page.Rotate(180)).ToArray();
            var combined = PageChecks.Interleave(fronts, backs);
            pages.Clear();
            AddPages(combined);
            unfinishedDuplex = null;
            return true;
        }
    }

    private async Task CheckOrientation()
    {
        for (int i = 0; i < pages.Count; i++)
        {
            StatusText.Text = T("CheckingOrientation", i + 1, pages.Count);
            ScanPage page = pages[i];
            int angle = await Task.Run(() => PageChecks.DetectRotationAsync(page.ForOrientationCheck()));
            if (angle != 0)
            {
                pages[i] = page.Rotate(angle);
                rotatedPages++;
            }
        }
        if (pages.Count > 0)
            PageList.SelectedIndex = 0;
    }

    private async Task FinishScan(ScannerProfile profile)
    {
        await CheckOrientation();
        var scanned = pages.ToArray();
        bool looksBlank = await Task.Run(() => PageChecks.LooksBlank(scanned));
        if (looksBlank)
        {
            StatusText.Text = T("BlankScan");
            return;
        }
        if (settings.ActiveProfile is null)
        {
            StatusText.Text = T("SetupToSend");
            return;
        }
        if (profile.ReviewBeforeSending)
        {
            StatusText.Text = T("ReviewPages");
            return;
        }
        await SendDocument();
    }

    private async void ImportFiles(object sender, RoutedEventArgs args)
    {
        var picker = new OpenFileDialog
        {
            Title = T("ImportFiles"),
            Filter = $"{T("PdfAndImages")}|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp|" +
                $"{T("Images")}|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp|{T("PdfFiles")}|*.pdf",
            Multiselect = true,
        };
        try
        {
            if (picker.ShowDialog(this) == true)
                await ImportPathsAsync(picker.FileNames);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            StatusText.Text = $"{T("ImportFailed")}. {error.Message}";
        }
    }

    internal async Task ImportPathsAsync(string[] files)
    {
        lastImportSucceeded = false;
        if (files.Any(path => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            if (HasDocument || files.Length != 1)
            {
                StatusText.Text = T("SinglePdf");
                return;
            }
            await RunAsync(T("OpeningPdf"), T("ImportFailed"), async () =>
            {
                await Task.Run(() =>
                {
                    using var input = OpenPdf(files[0]);
                });
                importedPdf = files[0];
                StatusText.Text = T("PdfReady");
            });
            return;
        }

        await RunAsync(T("OpeningImages"), T("ImportFailed"), async () =>
        {
            var images = await Task.Run(() =>
            {
                var result = new List<ScanPage>();
                foreach (string path in files)
                {
                    using var input = File.OpenRead(path);
                    result.AddRange(PaperlessScan.ScanPage.Read(input, Path.GetFileName(path)));
                }
                return result;
            });
            AddPages(images);
            StatusText.Text = T(images.Count == 1 ? "ImportedOne" : "ImportedMany", images.Count);
        });
    }

    private void OpenPdfForReview(object sender, RoutedEventArgs args)
    {
        if (importedPdf is null)
            return;
        try
        {
            using var viewer = Process.Start(new ProcessStartInfo(importedPdf) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            StatusText.Text = $"{T("OpenPdfFailed")}. {error.Message}";
        }
    }

    private void AddPages(IReadOnlyList<ScanPage> added)
    {
        if (added.Count == 0)
            throw new InvalidDataException(T("NoImagePages"));
        int first = pages.Count;
        foreach (ScanPage page in added)
            pages.Add(page);
        PageList.SelectedIndex = first;
        PageList.ScrollIntoView(pages[first]);
    }

    private void MoveUp(object sender, RoutedEventArgs args) => MovePage(-1);
    private void MoveDown(object sender, RoutedEventArgs args) => MovePage(1);

    private void MovePage(int direction)
    {
        int from = PageList.SelectedIndex;
        int to = from + direction;
        if (from < 0 || to < 0 || to >= pages.Count)
            return;
        pages.Move(from, to);
        PageList.SelectedIndex = to;
        PageList.ScrollIntoView(pages[to]);
        Refresh();
        StatusText.Text = T("PageMoved", to + 1);
    }

    private void RemovePage(object sender, RoutedEventArgs args)
    {
        if (importedPdf is not null)
        {
            importedPdf = null;
            StatusText.Text = T("PdfRemoved");
        }
        else if (PageList.SelectedIndex is int index && index >= 0)
        {
            pages.RemoveAt(index);
            PageList.SelectedIndex = Math.Min(index, pages.Count - 1);
            StatusText.Text = T("PageRemoved");
        }
        Refresh();
    }

    private void RotatePage(object sender, RoutedEventArgs args)
    {
        int index = PageList.SelectedIndex;
        if (index >= 0)
        {
            try
            {
                pages[index] = pages[index].Rotate();
                PageList.SelectedIndex = index;
                Refresh();
                StatusText.Text = T("PageRotated");
            }
            catch (Exception error) when (error is InvalidOperationException or NotSupportedException or IOException)
            {
                StatusText.Text = $"{T("RotateFailed")}. {error.Message}";
            }
        }
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        Refresh();
        ZoomScroll?.ScrollToHome();
    }

    private void ToggleZoom(object sender, RoutedEventArgs args)
    {
        zoomed = !zoomed;
        Refresh();
        ZoomScroll.ScrollToHome();
    }

    private async void SavePdf(object sender, RoutedEventArgs args)
    {
        string? sourcePdf = importedPdf;
        var picker = new SaveFileDialog
        {
            Title = T("SavePdf").Replace("_", ""),
            FileName = DocumentFilename(),
            DefaultExt = ".pdf",
            Filter = $"{T("PdfFile")}|*.pdf",
        };
        if (picker.ShowDialog(this) != true)
            return;

        var snapshot = pages.ToArray();
        await RunAsync(T("SavingPdf"), T("SaveFailed"), async () =>
        {
            await Task.Run(() =>
            {
                string path = picker.FileName;
                string temporary = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
                try
                {
                    using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        if (sourcePdf is null)
                            PdfDocument.Write(output, snapshot);
                        else
                        {
                            using var source = OpenPdf(sourcePdf);
                            source.CopyTo(output);
                        }
                    }
                    File.Move(temporary, path, overwrite: true);
                }
                finally
                {
                    File.Delete(temporary);
                }
            });
            StatusText.Text = T("SavedFile", Path.GetFileName(picker.FileName));
        });
    }

    private void OpenSettings(object sender, RoutedEventArgs args) => ConfigureConnection();

    private bool ConfigureConnection(bool openPaperless = false)
    {
        var dialog = new SettingsWindow(settings, pendingTask is null && !uploadUncertain) { Owner = this };
        if (openPaperless)
            dialog.ShowPaperlessSetup();
        if (dialog.ShowDialog() != true)
            return false;
        settings = dialog.Result!;
        ShowChristmasTheme();
        UpdateProfilePicker();
        ScanModePicker.ItemsSource = null;
        ScanModePicker.ItemsSource = ScanModeChoice.Options;
        SelectDefaultMode();
        int selected = PageList.SelectedIndex;
        PageList.Items.Refresh();
        PageList.SelectedIndex = selected;
        StatusText.Text = T("SettingsSaved");
        Refresh();
        return true;
    }

    private void UpdateProfilePicker()
    {
        updatingProfilePicker = true;
        ProfilePicker.ItemsSource = settings.Profiles;
        ProfilePicker.SelectedItem = settings.ActiveProfile;
        updatingProfilePicker = false;
    }

    private void ProfileChanged(object sender, SelectionChangedEventArgs args)
    {
        if (updatingProfilePicker || ProfilePicker?.SelectedItem is not UploadProfile chosen || chosen.Id == settings.ActiveProfile?.Id)
            return;
        var next = settings with { ActiveId = chosen.Id };
        try
        {
            next.Save();
            settings = next;
            StatusText.Text = T("Destination", chosen.Name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            UpdateProfilePicker();
            StatusText.Text = T("SaveSettingsFailed");
        }
        Refresh();
    }

    private async void Upload(object sender, RoutedEventArgs args)
    {
        if (unfinishedDuplex is { } profile)
        {
            await RunAsync(T("WaitingBacks"), T("ScanFailed"), async () =>
            {
                if (await FinishManualDuplex())
                {
                    await FinishScan(profile);
                }
            });
            return;
        }

        if (settings.ActiveProfile is null && (!ConfigureConnection(openPaperless: true) || settings.ActiveProfile is null))
            return;

        if (uploadUncertain && UiPrompt.Show(this, T("UncertainPrevious"), T("CheckDuplicate"),
                MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        await RunAsync(T("PreparingPdf"), T("OperationFailed"), SendDocument);
    }

    private async Task SendDocument()
    {
        UploadProfile profile = settings.ActiveProfile!;
        PaperlessConnection target = profile.Connection;
        if (pendingTask is null)
        {
            if (profile.AskForHints)
            {
                var preview = PageList.SelectedItem as ScanPage ?? pages.FirstOrDefault();
                var hints = new ScanHintsWindow(target, preview?.Image, draftHints) { Owner = this };
                if (hints.ShowDialog() != true)
                {
                    StatusText.Text = T(importedPdf is null ? "ReviewPages" : "PdfReady");
                    return;
                }
                draftHints = hints.Answers;
            }

            StatusText.Text = T(importedPdf is null ? "CompressingPdf" : "PreparingPdf");
            string? sourcePdf = importedPdf;
            string filename = DocumentFilename();
            var snapshot = pages.ToArray();
            using Stream document = await Task.Run(() => OpenUploadDocument(sourcePdf, snapshot));
            StatusText.Text = T("UploadingPdf");
            try
            {
                string title = profile.AskForHints ? "" : TitleField.Text.Trim();
                pendingTask = await target.UploadAsync(document, filename, title, profile.Tags, profile.Classification);
                pendingProfileId = profile.Id;
                uploadUncertain = false;
                if (profile.AskForHints && draftHints is { } answers && answers.HasAnswers())
                {
                    pendingHints = new QueuedScanHints(1, target.Server, profile.Id, pendingTask.Value,
                        DateTimeOffset.UtcNow, null, answers);
                    pendingHints.TrySave();
                }
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or UnconfirmedUploadException)
            {
                uploadUncertain = true;
                throw new IOException(T("UploadUnconfirmed"), error);
            }
        }

        if (profile.Id != pendingProfileId)
            throw new InvalidOperationException(T("RestoreTaskProfile"));

        Guid taskId = pendingTask.Value;
        StatusText.Text = T("WaitingImport");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        statusWaitCancellation = timeout;
        Refresh();
        ImportResult result;
        try
        {
            result = await target.WaitForImportAsync(taskId, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            StatusText.Text = WithHintSaveWarning(T("AcceptedTask", taskId), pendingHints);
            return;
        }
        catch (Exception error) when (error is IOException or HttpRequestException or InvalidOperationException or JsonException)
        {
            StatusText.Text = WithHintSaveWarning(T("CheckImportError", error.Message), pendingHints);
            return;
        }
        finally
        {
            statusWaitCancellation = null;
        }

        pendingTask = null;
        pendingProfileId = null;
        if (!result.Success)
        {
            pendingHints?.Discard();
            pendingHints = null;
            StatusText.Text = string.IsNullOrWhiteSpace(result.Detail)
                ? T("ImportRejected")
                : T("ImportRejectedDetail", result.Detail);
            return;
        }

        int corrected = rotatedPages;
        string noteStatus = "";
        if (pendingHints is not null)
        {
            var completedHints = pendingHints with { DocumentId = result.DocumentId };
            bool saved = completedHints.TrySave();
            StatusText.Text = T("AddingNote");
            if (!await completedHints.TryDeliverAsync(target))
                noteStatus = " " + T(saved ? "NotePending" : "NoteFailed");
        }
        ClearDocument();
        lastImportSucceeded = true;
        ChristmasScene.Celebrate();
        string reference = result.Detail is { Length: > 0 } ? T("DocumentReference", result.Detail) : "";
        string rotation = corrected > 0 ? T(corrected == 1 ? "RotatedOne" : "RotatedMany", corrected) : "";
        StatusText.Text = $"{T("ImportedHeading")}{reference}{rotation}.{noteStatus}";
    }

    private static string WithHintSaveWarning(string status, QueuedScanHints? hints) =>
        hints is not null && !hints.TrySave() ? $"{status} {T("HintSaveFailed")}" : status;

    private void CheckLater(object sender, RoutedEventArgs args) => statusWaitCancellation?.Cancel();

    private static FileStream OpenUploadDocument(string? sourcePdf, IReadOnlyList<ScanPage> snapshot)
    {
        if (sourcePdf is not null)
            return OpenPdf(sourcePdf);

        string path = Path.Combine(Path.GetTempPath(), $"PaperlessScan-{Guid.NewGuid():N}.pdf");
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            bufferSize: 65536, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            PdfDocument.Write(output, snapshot);
            output.Position = 0;
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    private static FileStream OpenPdf(string path)
    {
        var stream = File.OpenRead(path);
        try
        {
            Span<byte> header = stackalloc byte[1024];
            int count = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (header[..count].IndexOf("%PDF-"u8) < 0)
                throw new InvalidDataException(T("InvalidPdf"));
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private string DocumentFilename() => importedPdf is not null
        ? Path.GetFileName(importedPdf)
        : T("ScanFilename", DateTime.Now);

    private static string DescribePageCount(int count) => T(count == 1 ? "PageCountOne" : "PageCountMany", count);

    private async Task RunAsync(string status, string errorHeading, Func<Task> action)
    {
        busy = true;
        StatusText.Text = status;
        Refresh();
        try
        {
            await action();
        }
        catch (Exception error)
        {
            StatusText.Text = $"{errorHeading}. {error.Message}";
        }
        finally
        {
            busy = false;
            Refresh();
        }
    }

    private void Refresh()
    {
        if (PageList is null)
            return;

        int selected = PageList.SelectedIndex;
        var page = PageList.SelectedItem as ScanPage;
        PagePreview.Source = page?.Image;
        bool showDetail = page is not null && zoomed;
        PagePreview.Visibility = page is not null && !showDetail ? Visibility.Visible : Visibility.Collapsed;
        ZoomScroll.Visibility = showDetail ? Visibility.Visible : Visibility.Collapsed;
        if (!showDetail)
        {
            detailPage = null;
            DetailPreview.Source = null;
        }
        else if (detailPage != page)
        {
            detailPage = page;
            BitmapSource detail = page!.FullSize();
            DetailPreview.Source = detail;
            DetailPreview.Width = Math.Clamp(detail.PixelWidth, 760, 1240);
            DetailPreview.Height = DetailPreview.Width * detail.PixelHeight / detail.PixelWidth;
        }
        ZoomButton.Visibility = page is null ? Visibility.Collapsed : Visibility.Visible;
        ZoomButton.Content = T(zoomed ? "FitPage" : "ZoomIn");
        PreviewPosition.Text = selected < 0 ? T("Preview") : T("Position", selected + 1, pages.Count);
        EmptyPreview.Visibility = page is null ? Visibility.Visible : Visibility.Collapsed;
        PreviewHeading.Text = importedPdf is null ? T("StartDocument") : Path.GetFileName(importedPdf);
        PreviewHint.Text = T(importedPdf is null ? "EmptyPreview" : "PdfReviewHint");
        OpenPdfButton.Visibility = importedPdf is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyList.Visibility = pages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyList.Text = T(importedPdf is null ? "EmptyList" : "OriginalPdf");
        PageCount.Text = importedPdf is null ? DescribePageCount(pages.Count) : "";
        UploadProfile? active = settings.ActiveProfile;
        bool multipleProfiles = settings.Profiles.Count > 1;
        ConnectionLabel.Text = multipleProfiles ? T("DestinationPrefix")
            : active is null ? T("SetupRequired") : T("Destination", active.Name);
        ConnectionLabel.ToolTip = active?.Connection.Server.AbsoluteUri;
        ProfilePicker.Visibility = multipleProfiles ? Visibility.Visible : Visibility.Collapsed;
        ProfilePicker.IsEnabled = !busy && pendingTask is null && !uploadUncertain;
        bool showHome = !HasDocument || busy;
        bool canEdit = !busy && pendingTask is null && unfinishedDuplex is null;
        HomeWorkflow.Visibility = showHome ? Visibility.Visible : Visibility.Collapsed;
        ReviewWorkflow.Visibility = showHome ? Visibility.Collapsed : Visibility.Visible;
        HomeHeading.Text = T(busy ? "Working" : lastImportSucceeded ? "ImportedHeading" : "ScanDocument");
        HomeHint.Text = busy ? T("KeepOpen") : lastImportSucceeded ? T("PutAway")
            : settings.Scanner is null ? T("GetStarted") : SelectedMode.Instructions;
        ScanButton.Content = settings.Scanner is { } scanner
            ? T(scanner.ReviewBeforeSending || active is null ? "ScanAndReview" : "ScanAndSend")
            : T("SetUpScanner");
        ScanModePicker.IsEnabled = !busy;
        WorkProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        CheckLaterButton.Visibility = statusWaitCancellation is null ? Visibility.Collapsed : Visibility.Visible;
        HomeImportButton.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        HomeImportButton.IsEnabled = !busy;
        SettingsButton.IsEnabled = !busy;
        DiscardButton.Visibility = HasDocument && !busy ? Visibility.Visible : Visibility.Collapsed;
        ScanButton.IsEnabled = !busy && !HasDocument;
        ImportButton.Visibility = importedPdf is null ? Visibility.Visible : Visibility.Collapsed;
        ImportButton.IsEnabled = canEdit;
        PageList.IsEnabled = !busy;
        TitleEditor.Visibility = active?.AskForHints == true ? Visibility.Collapsed : Visibility.Visible;
        TitleField.IsEnabled = canEdit;
        UpButton.IsEnabled = canEdit && selected > 0;
        DownButton.IsEnabled = canEdit && selected >= 0 && selected < pages.Count - 1;
        RotateButton.IsEnabled = canEdit && selected >= 0;
        RemoveButton.IsEnabled = canEdit && (selected >= 0 || importedPdf is not null);
        SaveButton.IsEnabled = !busy && HasDocument;
        UploadButton.IsEnabled = !busy && HasDocument;
        UploadButton.Content = T(unfinishedDuplex is not null ? "ScanBacks" : pendingTask is not null ? "CheckImport" : "SendPaperless");
    }

    private void DiscardDocument(object sender, RoutedEventArgs args)
    {
        if (UiPrompt.Show(this, T("ClearPrompt"), T("StartOverTitle"),
                MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        ClearDocument();
        lastImportSucceeded = false;
        StatusText.Text = T("Ready");
        Refresh();
    }

    private void ClearDocument()
    {
        pendingTask = null;
        pendingProfileId = null;
        draftHints = null;
        pendingHints = null;
        uploadUncertain = false;
        unfinishedDuplex = null;
        importedPdf = null;
        rotatedPages = 0;
        zoomed = false;
        pages.Clear();
        TitleField.Clear();
    }

    private void WindowClosing(object? sender, CancelEventArgs args)
    {
        if (busy)
        {
            args.Cancel = true;
            // A scanner driver that hangs could keep the process alive, so end it directly.
            if (UiPrompt.Show(this, T("CloseBusyPrompt"), T("CloseTitle"), MessageBoxButton.YesNo, MessageBoxResult.No)
                == MessageBoxResult.Yes)
                Environment.Exit(0);
            return;
        }

        if (HasDocument)
        {
            args.Cancel = UiPrompt.Show(this, T("ClosePrompt"), T("CloseTitle"), MessageBoxButton.YesNo, MessageBoxResult.No)
                != MessageBoxResult.Yes;
        }
    }
}
