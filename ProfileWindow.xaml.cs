using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using static PaperlessScan.UiText;

namespace PaperlessScan;

public partial class ProfileWindow : Window
{
    private readonly UploadProfile? original;
    private PaperlessConnection? defaultsSource;
    private ClassificationDefault? storedField;
    private CancellationTokenSource? catalogLoad;

    internal ProfileWindow(UploadProfile? profile, string? serverAddress)
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        original = profile;
        defaultsSource = profile?.Connection;
        ProfileName.Text = profile?.Name ?? "";
        ServerAddress.Text = profile?.Connection.Server.AbsoluteUri ?? serverAddress ?? "";
        Token.Password = profile?.Connection.ApiToken ?? "";
        AccessId.Text = profile?.Connection.Access?.ClientId ?? "";
        AccessSecret.Password = profile?.Connection.Access?.ClientSecret ?? "";
        AccessSetup.IsExpanded = profile?.Connection.Access is not null;
        AskForHints.IsChecked = profile?.AskForHints ?? false;
        ServerAddress.TextChanged += (_, _) => UpdateHttpHint();
        UpdateHttpHint();
        SetTags(profile?.Tags ?? [], profile?.Tags ?? [], false);
        SetFields([], profile?.Classification);
        Loaded += LoadSavedCatalog;
        Closed += (_, _) =>
        {
            var pending = catalogLoad;
            catalogLoad = null;
            pending?.Cancel();
        };
    }

    internal UploadProfile? Profile { get; private set; }

    private async void LoadSavedCatalog(object sender, RoutedEventArgs args)
    {
        Loaded -= LoadSavedCatalog;
        ProfileName.Focus();
        if (original is not null)
            await RefreshCatalogAsync(original.Connection, automatic: true);
    }

    private async void LoadCatalog(object sender, RoutedEventArgs args)
    {
        try
        {
            await RefreshCatalogAsync(ReadConnection(), automatic: false);
        }
        catch (ArgumentException error)
        {
            Feedback.Text = error.Message;
        }
    }

    private async Task RefreshCatalogAsync(PaperlessConnection connection, bool automatic)
    {
        if (catalogLoad is not null)
            return;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(automatic ? 8 : 20));
        catalogLoad = timeout;
        LoadButton.IsEnabled = ServerAddress.IsEnabled = Token.IsEnabled = AccessSetup.IsEnabled = false;
        SaveButton.IsEnabled = automatic;
        Feedback.Text = T("LoadingCatalog");

        try
        {
            bool same = IsSameConnection(defaultsSource, connection);
            var tagsTask = Fetch(connection.GetTagsAsync(timeout.Token));
            var fieldsTask = Fetch(connection.GetClassificationFieldsAsync(timeout.Token));
            await Task.WhenAll(tagsTask, fieldsTask);
            if (catalogLoad != timeout)
                return;

            var selectedTags = same ? GetTags() : [];
            var selectedField = same ? GetField(requireValue: false) : null;
            var tags = await tagsTask;
            var fields = await fieldsTask;
            if (tags.Value is not null)
            {
                var availableTags = automatic ? tags.Value.UnionBy(selectedTags, tag => tag.Id).ToArray() : tags.Value;
                SetTags(availableTags, selectedTags, true);
            }
            else if (!same)
                SetTags([], [], false);
            if (fields.Value is not null)
                SetFields(fields.Value, selectedField, keepMissing: automatic);
            else if (!same)
                SetFields([], null);
            defaultsSource = connection;

            var feedback = new List<string>();
            if (tags.Error is not null)
                feedback.Add(T("CatalogResult", T("DefaultTags"), tags.Error));
            if (fields.Error is not null)
                feedback.Add(T("CatalogResult", T("ClassificationField").Replace("_", ""), fields.Error));
            Feedback.Text = feedback.Count == 0 ? T("CatalogLoaded") : string.Join(Environment.NewLine, feedback);
        }
        finally
        {
            if (catalogLoad == timeout)
            {
                catalogLoad = null;
                LoadButton.IsEnabled = SaveButton.IsEnabled = ServerAddress.IsEnabled = Token.IsEnabled = AccessSetup.IsEnabled = true;
            }
        }
    }

    private static async Task<(TValue? Value, string? Error)> Fetch<TValue>(Task<TValue> request) where TValue : class
    {
        try
        {
            return (await request, null);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException
            or JsonException or KeyNotFoundException or OperationCanceledException)
        {
            return (null, error is InvalidOperationException ? error.Message : T("CatalogUnavailable"));
        }
    }

    private void SetTags(UploadTag[] available, UploadTag[] selected, bool loaded)
    {
        var ids = selected.Select(tag => tag.Id).ToHashSet();
        Tags.ItemsSource = available.OrderBy(tag => tag.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(tag => new TagChoice(tag, ids.Contains(tag.Id))).ToArray();
        TagHint.Visibility = available.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        TagHint.Text = T(loaded ? "NoTags" : "LoadCatalogHint");
    }

    private UploadTag[] GetTags() => Tags.Items.OfType<TagChoice>().Where(item => item.Selected).Select(item => item.Tag).ToArray();

    private void SetFields(ClassificationField[] available, ClassificationDefault? selected, bool keepMissing = true)
    {
        storedField = selected;
        var fields = new List<ClassificationField> { new(0, T("NoClassification"), "", []) };
        fields.AddRange(available.OrderBy(field => field.Name, StringComparer.CurrentCultureIgnoreCase));
        if (keepMissing && selected is not null && !fields.Any(field => field.Id == selected.Id))
            fields.Add(new ClassificationField(selected.Id, selected.Name, "saved", []));
        Field.ItemsSource = fields;
        Field.SelectedItem = fields.FirstOrDefault(field => field.Id == selected?.Id) ?? fields[0];
    }

    private void FieldChanged(object sender, SelectionChangedEventArgs args)
    {
        if (FieldText is null || FieldOption is null)
            return;
        var field = Field.SelectedItem as ClassificationField;
        var saved = storedField?.Id == field?.Id ? storedField : null;
        FieldText.Visibility = field?.Type is "string" or "saved" ? Visibility.Visible : Visibility.Collapsed;
        FieldText.IsReadOnly = field?.Type == "saved";
        FieldText.Text = saved is null ? "" : saved.Value.ValueKind switch
        {
            JsonValueKind.True => T("Yes"),
            JsonValueKind.False => T("No"),
            _ => saved.DisplayValue,
        };
        ClassificationOption[] options = field?.Type switch
        {
            "boolean" => [new(T("No"), JsonSerializer.SerializeToElement(false)), new(T("Yes"), JsonSerializer.SerializeToElement(true))],
            "select" => field.Options,
            _ => [],
        };
        FieldOption.Visibility = options.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        FieldOption.ItemsSource = options;
        FieldOption.SelectedItem = options.FirstOrDefault(option => saved is not null && option.Value.GetRawText() == saved.Value.GetRawText());
    }

    private ClassificationDefault? GetField(bool requireValue)
    {
        if (Field.SelectedItem is not ClassificationField field || field.Id == 0)
            return null;
        if (field.Type == "saved")
            return storedField;
        if (field.Type == "string")
            return new ClassificationDefault(field.Id, field.Name, JsonSerializer.SerializeToElement(FieldText.Text), FieldText.Text);
        if (FieldOption.SelectedItem is ClassificationOption option)
            return new ClassificationDefault(field.Id, field.Name, option.Value, option.Name);
        return !requireValue ? null : throw new ArgumentException(T("ChooseClassificationValue"));
    }

    private void SaveProfile(object sender, RoutedEventArgs args)
    {
        try
        {
            var name = ProfileName.Text.Trim();
            if (name.Length == 0)
                throw new ArgumentException(T("EnterProfileName"));
            var connection = ReadConnection();
            var tags = GetTags();
            var classification = GetField(requireValue: true);
            if ((tags.Length > 0 || classification is not null) && !IsSameConnection(defaultsSource, connection))
                throw new ArgumentException(T("ReloadCatalog"));
            Profile = new UploadProfile(original?.Id ?? Guid.NewGuid(), name, connection, tags, classification)
            {
                AskForHints = AskForHints.IsChecked == true,
            };
            DialogResult = true;
        }
        catch (ArgumentException error)
        {
            Feedback.Text = error.Message;
        }
    }

    private PaperlessConnection ReadConnection() => PaperlessConnection.Create(ServerAddress.Text, Token.Password,
        AccessId.Text, AccessSecret.Password);

    private static bool IsSameConnection(PaperlessConnection? first, PaperlessConnection second) =>
        first?.Server == second.Server && first.ApiToken == second.ApiToken;

    private void UpdateHttpHint()
    {
        HttpHint.Visibility = ServerAddress.Text.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private sealed class TagChoice(UploadTag tag, bool selected)
    {
        public UploadTag Tag { get; } = tag;
        public bool Selected { get; set; } = selected;
    }
}
