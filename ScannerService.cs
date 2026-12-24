using NAPS2.Images;
using NAPS2.Images.Wpf;
using NAPS2.Scan;
using System.Windows.Media.Imaging;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal enum ScanMode { Feeder, Glass, GlassMultiple, Duplex, ManualDuplex }
internal enum ScanPaperSize { A4, A5, Letter, Legal }

internal sealed record ScannerProfile(Driver Driver, string DeviceId, string DeviceName, ScanMode Mode, bool RotateBacks,
    ScanPaperSize PaperSize = ScanPaperSize.A4, bool ReviewBeforeSending = true)
{
    public bool UseTwain64 { get; init; }
}

internal static class ScannerService
{
    public static async Task<IReadOnlyList<ScanDevice>> FindAsync(Driver driver, bool useTwain64 = false)
    {
        return driver == Driver.Twain && useTwain64
            ? await Twain64Worker.FindAsync().ConfigureAwait(false)
            : await FindDirectAsync(driver, false).ConfigureAwait(false);
    }

    internal static async Task<IReadOnlyList<ScanDevice>> FindDirectAsync(Driver driver, bool useTwain64)
    {
        using var context = CreateContext(driver, useTwain64);
        return await new ScanController(context).GetDeviceList(CreateOptions(driver, useTwain64)).ConfigureAwait(false);
    }

    public static async Task<IReadOnlyList<ScanPage>> ScanAsync(ScannerProfile profile, IProgress<int> progress)
    {
        var pages = new List<ScanPage>();
        var images = profile.Driver == Driver.Twain && profile.UseTwain64
            ? Twain64Worker.ScanAsync(profile)
            : ReadPagesAsync(profile);
        await foreach (var bitmap in images.ConfigureAwait(false))
        {
            pages.Add(ScanPage.FromScanner("", bitmap) with { LabelKey = "ScannedPage", Number = pages.Count + 1 });
            progress.Report(pages.Count);
        }
        if (pages.Count == 0)
            throw new InvalidOperationException(T("NoScannedPages"));
        return pages;
    }

    internal static async IAsyncEnumerable<BitmapSource> ReadPagesAsync(ScannerProfile profile)
    {
        using var context = CreateContext(profile.Driver, profile.UseTwain64);
        var controller = new ScanController(context);
        var options = CreateOptions(profile.Driver, profile.UseTwain64);
        if (profile.Driver == Driver.Twain && profile.UseTwain64)
        {
            // The TWAIN session resolves the ID when it opens the source. Keep a single session per x64 worker.
            options.Device = new ScanDevice(Driver.Twain, profile.DeviceId, profile.DeviceName);
        }
        else
        {
            var devices = await controller.GetDeviceList(options).ConfigureAwait(false);
            options.Device = devices.FirstOrDefault(item => item.ID == profile.DeviceId)
                ?? throw new InvalidOperationException(T("ScannerMissing", profile.DeviceName));
        }
        options.PaperSource = profile.Mode switch
        {
            ScanMode.Glass or ScanMode.GlassMultiple => PaperSource.Flatbed,
            ScanMode.Duplex => PaperSource.Duplex,
            _ => PaperSource.Feeder,
        };
        options.PageSize = profile.PaperSize switch
        {
            ScanPaperSize.A5 => PageSize.A5,
            ScanPaperSize.Letter => PageSize.Letter,
            ScanPaperSize.Legal => PageSize.Legal,
            _ => PageSize.A4,
        };
        options.Dpi = 300;
        options.AutoDeskew = true;
        options.MaxQuality = true;
        var renderer = (WpfImageContext)context.ImageContext;
        await foreach (var image in controller.Scan(options).ConfigureAwait(false))
        {
            using (image)
            {
                BitmapSource bitmap = renderer.RenderToBitmapSource(image);
                bitmap.Freeze();
                yield return bitmap;
            }
        }
    }

    private static ScanOptions CreateOptions(Driver driver, bool useTwain64)
    {
        var options = new ScanOptions { Driver = driver };
        if (driver == Driver.Twain && useTwain64)
            options.TwainOptions.Dsm = TwainDsm.NewX64;
        return options;
    }

    private static ScanningContext CreateContext(Driver driver, bool useTwain64)
    {
        var context = new ScanningContext(new WpfImageContext());
        if (driver == Driver.Twain && Environment.Is64BitProcess && !useTwain64)
            context.SetUpWin32Worker();
        return context;
    }
}
