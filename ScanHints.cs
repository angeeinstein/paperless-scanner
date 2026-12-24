using System.IO;
using System.Text.Json;

namespace PaperlessScan;

internal sealed record ScanHints(string? Sender, string? Description, string? DocumentDate)
{
    public bool HasAnswers() => Sender is not null || Description is not null || DocumentDate is not null;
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
            // A remaining entry has no document ID and will not be ready for classification.
        }
    }
}
