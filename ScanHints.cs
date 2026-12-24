using System.IO;
using System.Net.Http;
using System.Text.Json;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal sealed record ScanHints(string? Sender, string? Description, string? DocumentDate)
{
    public bool HasAnswers() => Sender is not null || Description is not null || DocumentDate is not null;

    public string ToNote()
    {
        var lines = new List<string> { T("NoteHeading") };
        if (Sender is not null)
            lines.Add(T("NoteSender", Sender));
        if (Description is not null)
            lines.Add(T("NoteDescription", Description));
        if (DocumentDate is not null)
            lines.Add(T("NoteDate", DocumentDate));
        return string.Join('\n', lines);
    }
}

internal sealed record QueuedScanHints(int SchemaVersion, Uri Server, Guid ProfileId, Guid TaskId,
    DateTimeOffset CapturedAt, int? DocumentId, ScanHints Hints)
{
    private static readonly JsonSerializerOptions QueueJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly string QueueFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperlessScan", "classification-outbox");

    private string FilePath => Path.Combine(QueueFolder, $"{TaskId:D}.json");

    internal bool TrySave()
    {
        string temporary = Path.Combine(QueueFolder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(QueueFolder);
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(this, QueueJson));
                File.Move(temporary, FilePath, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal void Discard()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The next start finds the entry again and removes it once Paperless confirms that it is done.
        }
    }

    internal static IReadOnlyList<QueuedScanHints> LoadAll()
    {
        var entries = new List<QueuedScanHints>();
        try
        {
            if (!Directory.Exists(QueueFolder))
                return entries;
            foreach (string path in Directory.GetFiles(QueueFolder, "*.json"))
            {
                try
                {
                    if (JsonSerializer.Deserialize<QueuedScanHints>(File.ReadAllText(path), QueueJson) is
                        { SchemaVersion: 1, Server: not null, Hints: not null } entry)
                        entries.Add(entry);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    // Leave an unreadable entry in place and continue with the others.
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Try again the next time the app starts.
        }
        return entries;
    }

    /// <summary>Adds the answers to the imported document as a note. Returns false if they have to stay queued.</summary>
    internal async Task<bool> TryDeliverAsync(PaperlessConnection connection)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            int? documentId = DocumentId;
            if (documentId is null)
            {
                var import = await connection.CheckImportAsync(TaskId, timeout.Token).ConfigureAwait(false);
                if (import is { Success: false })
                {
                    Discard();
                    return true;
                }
                documentId = import?.DocumentId;
                if (documentId is null)
                    return false;
            }
            await connection.AddNoteAsync(documentId.Value, Hints.ToNote(), timeout.Token).ConfigureAwait(false);
            Discard();
            return true;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException
            or JsonException or OperationCanceledException)
        {
            return false;
        }
    }
}
