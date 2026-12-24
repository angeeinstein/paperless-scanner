using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;

namespace PaperlessVirtualScanner;

internal static class TwainInstallation
{
    private const string SourceUrl =
        "https://github.com/yushulx/virtual-scanner/releases/download/v1.1.0/VirtualScanner-1.1.0-win64-portable.zip";
    private const string SourceHash = "9F66BEF8AE769905018D46AEC98AE46F0CE8AEDC8496E2EA754FD0299184731E";
    private const string ManagerUrl =
        "https://github.com/twain/twain-dsm/releases/download/v2.5.1/dsm_020501.zip";
    private const string ManagerHash = "6D5B520E0D4D524A195AA6ED749EDB09D7118EED96C7DEFB4952BFCDB1590CEE";
    private const string DriverFile = "TWAINDS_Sample64.ds";
    private static readonly string TwainDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "twain_64");
    private static readonly string Target = Path.Combine(TwainDirectory, "PaperlessVirtualScanner");
    private static readonly string Manager = Path.Combine(Environment.SystemDirectory, "TWAINDSM.dll");

    internal static bool IsInstalled => File.Exists(Path.Combine(Target, DriverFile)) && File.Exists(Manager);

    internal static async Task InstallAsync(string pagesDirectory)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new UnauthorizedAccessException("Approve the Windows administrator prompt to register the TWAIN scanner.");
        if (!Path.IsPathFullyQualified(pagesDirectory))
            throw new ArgumentException("The scanner needs an absolute path to the page folder.");
        if (IsInstalled)
            return;
        if (Directory.Exists(Target))
            throw new IOException($"Setup found an existing folder at {Target}. It did not replace it.");

        string temporary = Directory.CreateTempSubdirectory("PaperlessVirtualScanner-").FullName;
        string staging = Path.Combine(TwainDirectory, $"PaperlessVirtualScanner-{Guid.NewGuid():N}");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            string source = await DownloadVerifiedAsync(http, SourceUrl, SourceHash, Path.Combine(temporary, "source.zip"));
            string? manager = File.Exists(Manager) ? null
                : await DownloadVerifiedAsync(http, ManagerUrl, ManagerHash, Path.Combine(temporary, "manager.zip"));

            Directory.CreateDirectory(TwainDirectory);
            ZipFile.ExtractToDirectory(source, staging);
            if (!File.Exists(Path.Combine(staging, DriverFile)))
                throw new InvalidDataException("The download did not contain the 64-bit TWAIN source.");
            File.WriteAllText(Path.Combine(staging, "source.json"), JsonSerializer.Serialize(new { folder = pagesDirectory }));

            if (manager is not null)
            {
                using var archive = ZipFile.OpenRead(manager);
                var library = archive.GetEntry("dsm_020501/windows/64/TWAINDSM.dll")
                    ?? throw new InvalidDataException("The download did not contain the 64-bit TWAIN manager.");
                if (!File.Exists(Manager))
                    library.ExtractToFile(Manager);
            }
            Directory.Move(staging, Target);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
            Directory.Delete(temporary, recursive: true);
        }
    }

    private static async Task<string> DownloadVerifiedAsync(HttpClient client, string url, string hash, string path)
    {
        using (var download = await client.GetStreamAsync(url))
        using (var output = File.Create(path))
            await download.CopyToAsync(output);

        using var file = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(file)).Equals(hash, StringComparison.Ordinal))
            throw new InvalidDataException("The TWAIN download failed its checksum verification.");
        return path;
    }
}
