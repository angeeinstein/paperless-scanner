using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static PaperlessScan.UiText;

namespace PaperlessScan;

public partial class ScanHintsWindow : Window
{
    private string[] correspondents = [];
    private CancellationTokenSource? catalogLoad;

    internal ScanHintsWindow(PaperlessConnection connection, ImageSource? preview, ScanHints? previous)
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        if (preview is not null)
        {
            PageImage.Source = preview;
            PreviewPanel.Visibility = Visibility.Visible;
        }

        if (previous is not null)
        {
            Sender.Text = previous.Sender ?? "";
            Description.Text = previous.Description ?? "";
            DocumentDate.Text = previous.DocumentDate ?? "";
            UnknownSender.IsChecked = previous.Sender is null;
            UnknownDescription.IsChecked = previous.Description is null;
            UnknownDate.IsChecked = previous.DocumentDate is null;
            UpdateInputs();
        }

        Loaded += async (_, _) => await LoadCorrespondentsAsync(connection);
        Loaded += (_, _) =>
        {
            if (Sender.IsEnabled)
                Sender.Focus();
            else
                UnknownSender.Focus();
        };
        Closed += (_, _) => catalogLoad?.Cancel();
    }

    internal ScanHints? Answers { get; private set; }

    private async Task LoadCorrespondentsAsync(PaperlessConnection connection)
    {
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        catalogLoad = request;
        try
        {
            correspondents = await connection.GetCorrespondentNamesAsync(request.Token);
            if (!request.IsCancellationRequested)
                UpdateSuggestions();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException
            or JsonException or KeyNotFoundException or OperationCanceledException)
        {
            // Free text stays available if the account cannot list correspondents.
        }
        finally
        {
            catalogLoad = null;
        }
    }

    private void SenderChanged(object sender, TextChangedEventArgs args) => UpdateSuggestions();

    private void UnknownChanged(object sender, RoutedEventArgs args) => UpdateInputs();

    private void UpdateInputs()
    {
        Sender.IsEnabled = UnknownSender.IsChecked != true;
        Description.IsEnabled = UnknownDescription.IsChecked != true;
        DocumentDate.IsEnabled = UnknownDate.IsChecked != true;
        UpdateSuggestions();
    }

    private void UpdateSuggestions()
    {
        if (SenderSuggestions is null)
            return;
        string query = Sender.Text.Trim();
        string[] names = [];
        if (Sender.IsEnabled && query.Length >= 2)
        {
            var compare = CultureInfo.CurrentCulture.CompareInfo;
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            if (!correspondents.Any(name => compare.Compare(name, query, options) == 0))
            {
                names = correspondents.Where(name => compare.IndexOf(name, query, options) >= 0)
                    .OrderByDescending(name => compare.IsPrefix(name, query, options))
                    .Take(3).ToArray();
            }
        }
        SenderSuggestions.ItemsSource = names;
        SenderSuggestions.Visibility = names.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChooseSender(object sender, RoutedEventArgs args)
    {
        Sender.Text = (string)((Button)sender).Content;
        Sender.Focus();
        Sender.CaretIndex = Sender.Text.Length;
    }

    private void Send(object sender, RoutedEventArgs args)
    {
        foreach (var input in new[] { Sender, Description, DocumentDate })
        {
            if (input.IsEnabled && string.IsNullOrWhiteSpace(input.Text))
            {
                Feedback.Text = T("HintNeedsAnswer");
                Feedback.Visibility = Visibility.Visible;
                input.Focus();
                return;
            }
        }

        Answers = new ScanHints(Sender.IsEnabled ? Sender.Text.Trim() : null,
            Description.IsEnabled ? Description.Text.Trim() : null,
            DocumentDate.IsEnabled ? DocumentDate.Text.Trim() : null);
        DialogResult = true;
    }
}
