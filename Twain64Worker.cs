using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using NAPS2.Scan;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal static class Twain64Worker
{
    private const string Request = "scanner.json";
    private const string DeviceList = "devices.json";
    private const string ErrorFile = "error.txt";

    internal static async Task<IReadOnlyList<ScanDevice>> FindAsync()
    {
        using var session = new Session();
        await session.ExecuteAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        var devices = JsonSerializer.Deserialize<DeviceEntry[]>(File.ReadAllText(session.PathFor(DeviceList))) ?? [];
        return devices.Select(device => new ScanDevice(Driver.Twain, device.Id, device.Name)).ToArray();
    }

    internal static async IAsyncEnumerable<BitmapSource> ScanAsync(ScannerProfile profile)
    {
        using var session = new Session();
        File.WriteAllText(session.PathFor(Request), JsonSerializer.Serialize(profile));
        await session.ExecuteAsync(TimeSpan.FromMinutes(10)).ConfigureAwait(false);
        foreach (string file in Directory.EnumerateFiles(session.Folder, "page-*.png").Order(StringComparer.Ordinal))
        {
            using var input = File.OpenRead(file);
            var bitmap = BitmapFrame.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            bitmap.Freeze();
            yield return bitmap;
        }
    }

    internal static async Task<int> RunAsync(string directory)
    {
        try
        {
            string request = Path.Combine(directory, Request);
            if (!File.Exists(request))
            {
                var devices = await ScannerService.FindDirectAsync(Driver.Twain, true);
                var entries = devices.Select(device => new DeviceEntry(device.ID, device.Name)).ToArray();
                File.WriteAllText(Path.Combine(directory, DeviceList), JsonSerializer.Serialize(entries));
                return 0;
            }

            var profile = JsonSerializer.Deserialize<ScannerProfile>(File.ReadAllText(request))
                ?? throw new InvalidDataException(T("Twain64WorkerFailed"));
            int page = 0;
            await foreach (var bitmap in ScannerService.ReadPagesAsync(profile))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(directory, $"page-{++page:D6}.png"));
                encoder.Save(output);
            }
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, ErrorFile), error.Message);
            return 1;
        }
    }

    private sealed record DeviceEntry(string Id, string Name);

    private sealed class Session : IDisposable
    {
        internal string Folder { get; } = Directory.CreateTempSubdirectory("PaperlessTwain-").FullName;

        internal string PathFor(string filename) => Path.Combine(Folder, filename);

        internal async Task ExecuteAsync(TimeSpan timeout)
        {
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "PaperlessScan.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("--twain64-worker");
            start.ArgumentList.Add(Folder);
            using var worker = Process.Start(start) ?? throw new InvalidOperationException(T("Twain64WorkerFailed"));
            using var cancellation = new CancellationTokenSource(timeout);
            try
            {
                await worker.WaitForExitAsync(cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                if (!worker.HasExited)
                    worker.Kill();
                await worker.WaitForExitAsync().ConfigureAwait(false);
                throw new TimeoutException(T("Twain64WorkerTimeout"));
            }
            if (worker.ExitCode != 0)
            {
                string error = PathFor(ErrorFile);
                throw new InvalidOperationException(File.Exists(error) ? File.ReadAllText(error) : T("Twain64WorkerFailed"));
            }
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Folder, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A locked temporary file should not hide a successful scan.
            }
        }
    }
}
