using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace PaperlessVirtualScanner;

internal static class ScanBatch
{
    private const double ScanDpi = 300;
    private const double PixelBudget = 24_000_000;
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperlessScanVirtualScanner");
    internal static string PagesPath => Path.Combine(Root, "pages");

    internal static async Task<int> LoadAsync(string[] files, int rotation, bool faded, bool lowDetail)
    {
        Directory.CreateDirectory(Root);
        using var loadLock = File.Open(Path.Combine(Root, "load.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string batchId = Guid.NewGuid().ToString("N");
        string staged = Directory.CreateDirectory(Path.Combine(Root, $"staging-{batchId}")).FullName;
        int count = 0;
        try
        {
            foreach (string file in files)
            {
                if (Path.GetExtension(file).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var document = await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(file));
                    for (uint index = 0; index < document.PageCount; index++)
                    {
                        using var page = document.GetPage(index);
                        var (image, dpi) = await RenderPdfPageAsync(page);
                        SavePage(image, dpi, dpi, NextPagePath(), rotation, faded, lowDetail);
                    }
                }
                else
                {
                    using var stream = File.OpenRead(file);
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    foreach (var frame in decoder.Frames)
                        SavePage(frame, frame.DpiX, frame.DpiY, NextPagePath(), rotation, faded, lowDetail);
                }
            }

            if (count == 0)
                throw new InvalidDataException("The selected files contain no pages.");

            File.WriteAllText(Path.Combine(staged, "info.json"), JsonSerializer.Serialize(new { index = 0, maxcount = count }));
            ReplaceBatch(staged, batchId);
            return count;
        }
        finally
        {
            RemoveBatch(staged);
        }

        string NextPagePath() => Path.Combine(staged, $"{++count:D6}-{batchId}.png");
    }

    private static async Task<(BitmapSource Image, double Dpi)> RenderPdfPageAsync(PdfPage page)
    {
        double width = page.Size.Width * ScanDpi / 96;
        double height = page.Size.Height * ScanDpi / 96;
        double scale = Math.Min(1, Math.Sqrt(PixelBudget / (width * height)));
        using var imageStream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(imageStream, new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, Math.Round(width * scale)),
            DestinationHeight = (uint)Math.Max(1, Math.Round(height * scale)),
            BackgroundColor = new Windows.UI.Color { A = 255, R = 255, G = 255, B = 255 },
        });
        imageStream.Seek(0);
        using var stream = imageStream.AsStreamForRead();
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        image.Freeze();
        return (image, ScanDpi * scale);
    }

    private static void SavePage(BitmapSource source, double dpiX, double dpiY, string path,
        int rotation, bool faded, bool lowDetail)
    {
        double scale = Math.Min(1, Math.Sqrt(PixelBudget / ((double)source.PixelWidth * source.PixelHeight)));
        if (lowDetail)
            scale = Math.Min(scale, 0.4);
        if (scale < 1)
        {
            source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            dpiX *= scale;
            dpiY *= scale;
        }
        if (rotation != 0)
        {
            source = new TransformedBitmap(source, new RotateTransform(rotation));
            if (rotation is 90 or 270)
                (dpiX, dpiY) = (dpiY, dpiX);
        }

        var rgb = new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);
        int stride = rgb.PixelWidth * 3;
        byte[] pixels = new byte[stride * rgb.PixelHeight];
        rgb.CopyPixels(pixels, stride, 0);
        if (faded)
        {
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = (byte)(120 + 135 * pixels[i] / 255);
        }
        var image = BitmapSource.Create(rgb.PixelWidth, rgb.PixelHeight, dpiX, dpiY, PixelFormats.Bgr24, null, pixels, stride);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    private static void ReplaceBatch(string staged, string batchId)
    {
        string active = PagesPath;
        string previous = Path.Combine(Root, $"previous-{batchId}");
        if (Directory.Exists(active))
            Directory.Move(active, previous);

        try
        {
            Directory.Move(staged, active);
        }
        catch
        {
            if (Directory.Exists(previous))
                Directory.Move(previous, active);
            throw;
        }
        RemoveBatch(previous);
    }

    private static void RemoveBatch(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The scanner may still have the previous batch open.
        }
    }
}
