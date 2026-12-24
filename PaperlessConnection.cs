using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal sealed class PaperlessConnection
{
    private string[]? correspondentNames;
    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    })
    {
        Timeout = TimeSpan.FromMinutes(5),
    };

    private PaperlessConnection(Uri server, string apiToken, CloudflareAccess? access)
    {
        Server = server;
        ApiToken = apiToken;
        Access = access;
    }

    public Uri Server { get; }
    public string ApiToken { get; }
    public CloudflareAccess? Access { get; }

    public static PaperlessConnection Create(string address, string token, string? accessId = null, string? accessSecret = null)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var server)
            || (server.Scheme != Uri.UriSchemeHttps && server.Scheme != Uri.UriSchemeHttp)
            || server.Host.Length == 0 || server.UserInfo.Length != 0
            || server.Query.Length != 0 || server.Fragment.Length != 0)
            throw new ArgumentException(T("BadAddress"));

        token = token.Trim();
        if (token.Length == 0 || token.Any(ch => ch <= ' ' || ch >= 127))
            throw new ArgumentException(T("BadToken"));

        var normalized = new Uri(server.AbsoluteUri.TrimEnd('/') + "/");
        return new PaperlessConnection(normalized, token, ReadAccess(normalized, accessId, accessSecret));
    }

    private static CloudflareAccess? ReadAccess(Uri server, string? id, string? secret)
    {
        id = WithoutHeaderName(id, CloudflareAccess.IdHeader);
        secret = WithoutHeaderName(secret, CloudflareAccess.SecretHeader);
        if (id.Length == 0 && secret.Length == 0)
            return null;
        if (id.Length == 0 || secret.Length == 0 || (id + secret).Any(ch => ch <= ' ' || ch >= 127))
            throw new ArgumentException(T("BadAccessToken"));
        if (server.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException(T("AccessNeedsHttps"));
        return new CloudflareAccess(id, secret);
    }

    // Cloudflare shows each value together with its header name, so people often copy both.
    private static string WithoutHeaderName(string? value, string header)
    {
        value = value?.Trim() ?? "";
        return value.StartsWith(header + ":", StringComparison.OrdinalIgnoreCase) ? value[(header.Length + 1)..].Trim() : value;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(Server, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", ApiToken);
        if (Access is not null)
        {
            request.Headers.Add(CloudflareAccess.IdHeader, Access.ClientId);
            request.Headers.Add(CloudflareAccess.SecretHeader, Access.ClientSecret);
        }
        return request;
    }

    private static void ThrowIfBlockedByCloudflare(HttpResponseMessage response)
    {
        bool loginPage = (int)response.StatusCode is >= 300 and < 400
            && response.Headers.Location is { IsAbsoluteUri: true } target
            && target.Host.EndsWith(".cloudflareaccess.com", StringComparison.OrdinalIgnoreCase);
        // Paperless answers API requests with JSON. An HTML refusal comes from Cloudflare itself.
        bool refused = response.StatusCode == HttpStatusCode.Forbidden
            && response.Content.Headers.ContentType?.MediaType == "text/html"
            && response.Headers.Server.Any(server => server.Product?.Name.Equals("cloudflare", StringComparison.OrdinalIgnoreCase) == true);
        if (loginPage || refused)
            throw new InvalidOperationException(T("AccessBlocked"));
    }

    public async Task<UploadTag[]> GetTagsAsync(CancellationToken cancellationToken)
    {
        var items = await ReadCatalogAsync("tags", cancellationToken).ConfigureAwait(false);
        return items.Select(item => new UploadTag(item.GetProperty("id").GetInt32(), item.GetProperty("name").GetString()!)).ToArray();
    }

    public async Task<string[]> GetCorrespondentNamesAsync(CancellationToken cancellationToken)
    {
        if (correspondentNames is not null)
            return correspondentNames;

        var items = await ReadCatalogAsync("correspondents", cancellationToken).ConfigureAwait(false);
        correspondentNames = items.Select(item => ReadValue(item, "name"))
            .OfType<string>().Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        return correspondentNames;
    }

    public async Task<ClassificationField[]> GetClassificationFieldsAsync(CancellationToken cancellationToken)
    {
        var items = await ReadCatalogAsync("custom_fields", cancellationToken).ConfigureAwait(false);
        var fields = new List<ClassificationField>();
        foreach (var item in items)
        {
            var type = item.GetProperty("data_type").GetString();
            if (type is not ("boolean" or "string" or "select"))
                continue;
            ClassificationOption[] options = [];
            if (type == "select" && item.TryGetProperty("extra_data", out var extra) && extra.ValueKind == JsonValueKind.Object
                && extra.TryGetProperty("select_options", out var available) && available.ValueKind == JsonValueKind.Array)
            {
                options = available.EnumerateArray().Where(option => option.ValueKind == JsonValueKind.Object)
                    .Select(option => new ClassificationOption(option.GetProperty("label").GetString()!, option.GetProperty("id").Clone())).ToArray();
            }
            if (type != "select" || options.Length > 0)
                fields.Add(new ClassificationField(item.GetProperty("id").GetInt32(), item.GetProperty("name").GetString()!, type, options));
        }
        return fields.ToArray();
    }

    private async Task<List<JsonElement>> ReadCatalogAsync(string resource, CancellationToken cancellationToken)
    {
        var entries = new List<JsonElement>();
        for (int page = 1; ; page++)
        {
            using var request = CreateRequest(HttpMethod.Get, $"api/{resource}/?page_size=100&page={page}");
            using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            ThrowIfBlockedByCloudflare(response);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(T("CatalogHttpError", (int)response.StatusCode));

            using var data = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var root = data.RootElement;
            var results = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("results");
            entries.AddRange(results.EnumerateArray().Select(item => item.Clone()));
            if (root.ValueKind == JsonValueKind.Array || !root.TryGetProperty("next", out var next) || next.ValueKind != JsonValueKind.String)
                return entries;
        }
    }

    public async Task<Guid> UploadAsync(Stream document, string filename, string title,
        IReadOnlyList<UploadTag>? tags = null, ClassificationDefault? classification = null)
    {
        using var request = CreateRequest(HttpMethod.Post, "api/documents/post_document/");
        var fields = new MultipartFormDataContent();
        request.Content = fields;
        var file = new StreamContent(document);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        fields.Add(file, "document", filename);
        if (title.Length > 0)
            fields.Add(new StringContent(title), "title");
        foreach (var tag in tags ?? [])
            fields.Add(new StringContent(tag.Id.ToString(CultureInfo.InvariantCulture)), "tags");
        if (classification is not null)
        {
            var values = new Dictionary<int, JsonElement> { [classification.Id] = classification.Value };
            fields.Add(new StringContent(JsonSerializer.Serialize(values), Encoding.UTF8, "application/json"), "custom_fields");
        }

        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        ThrowIfBlockedByCloudflare(response);
        if (!response.IsSuccessStatusCode)
        {
            string message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    T("UploadDenied"),
                HttpStatusCode.NotFound =>
                    T("UploadMissing"),
                HttpStatusCode.BadRequest when (tags?.Count ?? 0) > 0 || classification is not null =>
                    T("UploadDefaultsInvalid"),
                HttpStatusCode.RequestEntityTooLarge =>
                    T("UploadTooLarge"),
                >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest =>
                    T("UploadRedirected"),
                _ => T("UploadRefused", (int)response.StatusCode),
            };
            if ((int)response.StatusCode >= 500)
                throw new UnconfirmedUploadException(message);
            throw new InvalidOperationException(message);
        }

        string result = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!Guid.TryParse(result.Trim().Trim('"'), out Guid taskId))
            throw new UnconfirmedUploadException(T("NoTaskId"));
        return taskId;
    }

    public async Task<ImportResult> WaitForImportAsync(Guid taskId, CancellationToken cancellationToken)
    {
        int delaySeconds = 2;
        for (;;)
        {
            if (await CheckImportAsync(taskId, cancellationToken).ConfigureAwait(false) is { } result)
                return result;
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken).ConfigureAwait(false);
            delaySeconds = Math.Min(10, delaySeconds + 1);
        }
    }

    /// <summary>Returns null while Paperless has not finished the import.</summary>
    public async Task<ImportResult?> CheckImportAsync(Guid taskId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"api/tasks/?task_id={taskId:D}");
        using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        ThrowIfBlockedByCloudflare(response);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(T("TaskHttpError", (int)response.StatusCode));

        using var data = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
        JsonElement tasks = data.RootElement;
        if (tasks.ValueKind == JsonValueKind.Object && tasks.TryGetProperty("results", out var results))
            tasks = results;
        if (tasks.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException(T("UnexpectedTask"));

        foreach (var task in tasks.EnumerateArray())
        {
            if (!Guid.TryParse(ReadValue(task, "task_id"), out var returnedId) || returnedId != taskId)
                continue;

            switch (ReadValue(task, "status")?.ToUpperInvariant())
            {
                case "SUCCESS":
                    string? detail = ReadValue(task, "related_document");
                    if (!int.TryParse(detail, out int documentId)
                        && task.TryGetProperty("result_data", out var resultData) && resultData.ValueKind == JsonValueKind.Object)
                    {
                        detail = ReadValue(resultData, "document_id");
                        int.TryParse(detail, out documentId);
                    }
                    return new ImportResult(true, detail, documentId > 0 ? documentId : null);
                case "FAILURE":
                case "REVOKED":
                    string? error = ReadValue(task, "result");
                    if (error is not null && error.Length > 240)
                        error = error[..240] + "…";
                    return new ImportResult(false, error);
            }
        }
        return null;
    }

    /// <summary>Adds the note unless the document already has it. Returns false if the document no longer exists.</summary>
    public async Task<bool> AddNoteAsync(int documentId, string note, CancellationToken cancellationToken)
    {
        string path = $"api/documents/{documentId.ToString(CultureInfo.InvariantCulture)}/notes/";

        // An earlier attempt may have saved the note although its response got lost.
        using (var request = CreateRequest(HttpMethod.Get, path))
        using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
        {
            ThrowIfBlockedByCloudflare(response);
            // A 404 that is not JSON comes from a proxy in front of Paperless and may be temporary.
            if (response.StatusCode == HttpStatusCode.NotFound && response.Content.Headers.ContentType?.MediaType == "application/json")
                return false;
            if (response.IsSuccessStatusCode && HasNote(await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false), note))
                return true;
        }

        using (var request = CreateRequest(HttpMethod.Post, path))
        {
            request.Content = new StringContent(JsonSerializer.Serialize(new { note }), Encoding.UTF8, "application/json");
            using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            ThrowIfBlockedByCloudflare(response);
            // Success returns the list of notes. Paperless can also send an error object with HTTP 200.
            if (!response.IsSuccessStatusCode
                || (await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false)).ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException(T("NoteHttpError", (int)response.StatusCode));
            return true;
        }
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var data = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return data.RootElement.Clone();
    }

    private static bool HasNote(JsonElement notes, string note) =>
        notes.ValueKind == JsonValueKind.Array && notes.EnumerateArray()
            .Any(item => ReadValue(item, "note")?.ReplaceLineEndings("\n").Trim() == note.ReplaceLineEndings("\n").Trim());

    private static string? ReadValue(JsonElement item, string property)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(property, out var value))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

}

internal sealed record CloudflareAccess(string ClientId, string ClientSecret)
{
    public const string IdHeader = "CF-Access-Client-Id";
    public const string SecretHeader = "CF-Access-Client-Secret";
}

internal sealed record ImportResult(bool Success, string? Detail, int? DocumentId = null);
internal sealed class UnconfirmedUploadException(string message) : IOException(message);
