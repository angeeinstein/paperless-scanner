using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PaperlessScan;

internal static class PdfDocument
{
    public static void Write(Stream output, IReadOnlyList<ScanPage> pages)
    {
        var offsets = new List<long> { 0 };
        void WriteText(string value) => output.Write(Encoding.ASCII.GetBytes(value));
        void BeginObject()
        {
            int number = offsets.Count;
            offsets.Add(output.Position);
            WriteText($"{number} 0 obj\n");
        }

        WriteText("%PDF-1.4\n");
        output.Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' });
        BeginObject();
        WriteText("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        BeginObject();
        string kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{3 + i * 3} 0 R"));
        WriteText($"<< /Type /Pages /Count {pages.Count} /Kids [{kids}] >>\nendobj\n");

        foreach (ScanPage page in pages)
        {
            BitmapSource image = page.Image;
            int pixelsWide = page.Original?.Width ?? image.PixelWidth;
            int pixelsTall = page.Original?.Height ?? image.PixelHeight;
            double width = pixelsWide * 72 / ValidDpi(page.Original?.DpiX ?? image.DpiX);
            double height = pixelsTall * 72 / ValidDpi(page.Original?.DpiY ?? image.DpiY);
            int rotation = page.Original is null ? 0 : page.Rotation;
            if (rotation is 90 or 270)
                (width, height) = (height, width);
            double scale = Math.Min(1, 1440 / Math.Max(width, height));
            string w = Math.Max(1, width * scale).ToString("0.###", CultureInfo.InvariantCulture);
            string h = Math.Max(1, height * scale).ToString("0.###", CultureInfo.InvariantCulture);
            int pageNumber = offsets.Count;

            BeginObject();
            WriteText($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] " +
                $"/Resources << /XObject << /Scan {pageNumber + 2} 0 R >> >> /Contents {pageNumber + 1} 0 R >>\nendobj\n");

            string matrix = rotation switch
            {
                90 => $"0 -{h} {w} 0 0 {h}",
                180 => $"-{w} 0 0 -{h} {w} {h}",
                270 => $"0 {h} -{w} 0 {w} 0",
                _ => $"{w} 0 0 {h} 0 0",
            };
            string content = $"q\n{matrix} cm\n/Scan Do\nQ\n";
            BeginObject();
            WriteText($"<< /Length {content.Length} >>\nstream\n{content}endstream\nendobj\n");

            byte[] jpeg = page.Original?.Jpeg ?? EncodeJpeg(image);
            BeginObject();
            WriteText($"<< /Type /XObject /Subtype /Image /Width {pixelsWide} /Height {pixelsTall} " +
                $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
            output.Write(jpeg);
            WriteText("\nendstream\nendobj\n");
        }

        long xref = output.Position;
        WriteText($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Skip(1))
            WriteText($"{offset:D10} 00000 n \n");
        WriteText($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }

    private static double ValidDpi(double dpi) => dpi is >= 1 and <= 24000 ? dpi : 96;

    internal static byte[] EncodeJpeg(BitmapSource image)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(Flatten(image)));
        using var jpeg = new MemoryStream();
        encoder.Save(jpeg);
        return jpeg.ToArray();
    }

    private static BitmapSource Flatten(BitmapSource image)
    {
        if (image.Format == PixelFormats.Bgr24 || image.Format == PixelFormats.Bgr32
            || image.Format == PixelFormats.Rgb24 || image.Format == PixelFormats.Gray8)
            return new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);

        // Blend transparent pixels over white before encoding the page as a JPEG.
        var converted = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        int stride = checked(image.PixelWidth * 4);
        var pixels = new byte[checked(stride * image.PixelHeight)];
        converted.CopyPixels(pixels, stride, 0);
        for (int index = 0; index < pixels.Length; index += 4)
        {
            int white = 255 - pixels[index + 3];
            pixels[index] += (byte)white;
            pixels[index + 1] += (byte)white;
            pixels[index + 2] += (byte)white;
        }
        BitmapSource opaque = BitmapSource.Create(image.PixelWidth, image.PixelHeight, ValidDpi(image.DpiX),
            ValidDpi(image.DpiY), PixelFormats.Bgr32, null, pixels, stride);
        return new FormatConvertedBitmap(opaque, PixelFormats.Bgr24, null, 0);
    }
}
