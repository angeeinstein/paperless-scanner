using NAPS2.Images;
using NAPS2.Images.Wpf;
using NAPS2.Scan;
using System.Windows.Media.Imaging;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal enum ScanMode { Feeder, Glass, GlassMultiple, Duplex, ManualDuplex }
internal enum ScanPaperSize { A4, A5, Letter, Legal }

internal sealed record ScannerProfile(Driver Driver, string DeviceId, string DeviceName, ScanMode Mode, bool RotateBacks,
    ScanPaperSize PaperSize = ScanPaperSize.A4, bool ReviewBeforeSending = true);

internal static class ScannerService
{
    public static async Task<IReadOnlyList<ScanDevice>> FindAsync(Driver driver)
    {
        using var context = CreateContext(driver);
        return await new ScanController(context).GetDeviceList(driver).ConfigureAwait(false);
    }

    public static async Task<IReadOnlyList<ScanPage>> ScanAsync(ScannerProfile profile, IProgress<int> progress)
    {
        using var context = CreateContext(profile.Driver);
        var controller = new ScanController(context);
        var devices = await controller.GetDeviceList(profile.Driver).ConfigureAwait(false);
        var device = devices.FirstOrDefault(item => item.ID == profile.DeviceId)
            ?? throw new InvalidOperationException(T("ScannerMissing", profile.DeviceName));
        var options = new ScanOptions
        {
            Device = device,
            PaperSource = profile.Mode switch
            {
                ScanMode.Glass or ScanMode.GlassMultiple => PaperSource.Flatbed,
                ScanMode.Duplex => PaperSource.Duplex,
                _ => PaperSource.Feeder,
            },
            PageSize = profile.PaperSize switch
            {
                ScanPaperSize.A5 => PageSize.A5,
                ScanPaperSize.Letter => PageSize.Letter,
                ScanPaperSize.Legal => PageSize.Legal,
                _ => PageSize.A4,
            },
            Dpi = 300,
            AutoDeskew = true,
            MaxQuality = true,
        };
        var renderer = (WpfImageContext)context.ImageContext;
        var pages = new List<ScanPage>();
        await foreach (var image in controller.Scan(options).ConfigureAwait(false))
        {
            using (image)
            {
                BitmapSource bitmap = renderer.RenderToBitmapSource(image);
                pages.Add(ScanPage.FromScanner("", bitmap) with { LabelKey = "ScannedPage", Number = pages.Count + 1 });
            }
            progress.Report(pages.Count);
        }
        if (pages.Count == 0)
            throw new InvalidOperationException(T("NoScannedPages"));
        return pages;
    }

    private static ScanningContext CreateContext(Driver driver)
    {
        var context = new ScanningContext(new WpfImageContext());
        if (driver == Driver.Twain && Environment.Is64BitProcess)
            context.SetUpWin32Worker();
        return context;
    }
}
