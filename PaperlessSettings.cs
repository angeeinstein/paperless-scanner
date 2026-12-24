using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal sealed record PaperlessSettings(ScannerProfile? Scanner, IReadOnlyList<UploadProfile> Profiles, Guid? ActiveId)
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperlessScan", "connection.json");

    public static PaperlessSettings Empty { get; } = new(null, [], null);
    public UploadProfile? ActiveProfile => Profiles.FirstOrDefault(profile => profile.Id == ActiveId) ?? Profiles.FirstOrDefault();

    public static PaperlessSettings Load() => File.Exists(SettingsPath) ? Deserialize(File.ReadAllText(SettingsPath)) : Empty;

    internal static PaperlessSettings Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(T("SettingsEmpty"));

        if (!document.RootElement.TryGetProperty(nameof(SavedSettings.Profiles), out _))
        {
            var legacy = document.RootElement.Deserialize<LegacySettings>()
                ?? throw new InvalidDataException(T("SettingsEmpty"));
            var connection = ReadConnection(legacy.Address, legacy.EncryptedToken);
            var profile = new UploadProfile(Guid.NewGuid(), connection.Server.Authority, connection, [], null);
            return new PaperlessSettings(legacy.Scanner, [profile], profile.Id);
        }

        var saved = document.RootElement.Deserialize<SavedSettings>()
            ?? throw new InvalidDataException(T("SettingsEmpty"));
        if (saved.Profiles is null)
            throw new InvalidDataException(T("SettingsIncomplete"));
        var profiles = saved.Profiles.Select(profile => new UploadProfile(profile.Id, profile.Name,
            ReadConnection(profile.Address, profile.EncryptedToken, profile.AccessId, profile.EncryptedAccessSecret), profile.Tags ?? [], profile.Classification)
            { AskForHints = profile.AskForHints }).ToArray();
        return new PaperlessSettings(saved.Scanner, profiles, saved.ActiveId);
    }

    public void Save()
    {
        string folder = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, Serialize());
            File.Move(temporary, SettingsPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal string Serialize()
    {
        var profiles = Profiles.Select(profile => new SavedProfile(profile.Id, profile.Name,
            profile.Connection.Server.AbsoluteUri, Protect(profile.Connection.ApiToken), profile.Tags, profile.Classification,
            profile.AskForHints, profile.Connection.Access?.ClientId,
            profile.Connection.Access is { } access ? Protect(access.ClientSecret) : null)).ToArray();
        return JsonSerializer.Serialize(new SavedSettings(Scanner, profiles, ActiveId));
    }

    private static PaperlessConnection ReadConnection(string address, string encrypted, string? accessId = null,
        string? encryptedAccessSecret = null)
    {
        if (string.IsNullOrEmpty(address) || string.IsNullOrEmpty(encrypted))
            throw new InvalidDataException(T("SettingsIncomplete"));
        return PaperlessConnection.Create(address, Unprotect(encrypted), accessId,
            string.IsNullOrEmpty(encryptedAccessSecret) ? null : Unprotect(encryptedAccessSecret));
    }

    private static string Unprotect(string encrypted)
    {
        byte[] buffer = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null, DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(buffer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private static string Protect(string token)
    {
        byte[] buffer = Encoding.UTF8.GetBytes(token);
        try
        {
            return Convert.ToBase64String(ProtectedData.Protect(buffer, null, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private sealed record LegacySettings(string Address, string EncryptedToken, ScannerProfile? Scanner);
    private sealed record SavedProfile(Guid Id, string Name, string Address, string EncryptedToken,
        UploadTag[] Tags, ClassificationDefault? Classification, bool AskForHints,
        string? AccessId = null, string? EncryptedAccessSecret = null);
    private sealed record SavedSettings(ScannerProfile? Scanner, SavedProfile[] Profiles, Guid? ActiveId);
}

internal sealed record UploadProfile(Guid Id, string Name, PaperlessConnection Connection,
    UploadTag[] Tags, ClassificationDefault? Classification)
{
    public bool AskForHints { get; init; }
}
internal sealed record UploadTag(int Id, string Name);
internal sealed record ClassificationDefault(int Id, string Name, JsonElement Value, string DisplayValue);
internal sealed record ClassificationField(int Id, string Name, string Type, ClassificationOption[] Options);
internal sealed record ClassificationOption(string Name, JsonElement Value);
