using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal sealed record ScanPage(string SourceName, BitmapSource Image, ScannedImage? Original = null, int Rotation = 0)
{
    public string Name => LabelKey is null ? SourceName : T(LabelKey, Number);
    public string? LabelKey { get; init; }
    public int Number { get; init; }

    public override string ToString() => Name;

    public ScanPage Rotate(int clockwiseDegrees = 90) =>
        this with
        {
            Image = Transform(Image, new RotateTransform(clockwiseDegrees)),
            Rotation = (Rotation + clockwiseDegrees) % 360,
        };

    public static ScanPage FromScanner(string name, BitmapSource image)
    {
        byte[] jpeg = PdfDocument.EncodeJpeg(image);
        var original = new ScannedImage(jpeg, image.PixelWidth, image.PixelHeight, image.DpiX, image.DpiY);
        return new ScanPage(name, DecodeJpeg(original, 1100), original);
    }

    public BitmapSource ForOrientationCheck() => Decode(1800);

    /// <summary>The page as it was scanned, for reading small print.</summary>
    public BitmapSource FullSize() => Decode(int.MaxValue);

    private BitmapSource Decode(int limit)
    {
        if (Original is null)
            return Image;
        BitmapSource decoded = DecodeJpeg(Original, limit);
        return Rotation == 0 ? decoded : Transform(decoded, new RotateTransform(Rotation));
    }

    private static BitmapSource DecodeJpeg(ScannedImage image, int limit)
    {
        using var stream = new MemoryStream(image.Jpeg, writable: false);
        var preview = new BitmapImage();
        preview.BeginInit();
        preview.CacheOption = BitmapCacheOption.OnLoad;
        preview.StreamSource = stream;
        if (image.Width >= image.Height && image.Width > limit)
            preview.DecodePixelWidth = limit;
        else if (image.Height > limit)
            preview.DecodePixelHeight = limit;
        preview.EndInit();
        return CopyPixels(preview);
    }

    public static IReadOnlyList<ScanPage> Read(Stream stream, string name)
    {
        var frames = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
        var pages = new List<ScanPage>(frames.Count);
        for (int i = 0; i < frames.Count; i++)
        {
            BitmapFrame frame = frames[i];
            string pageName = frames.Count == 1 ? name : $"{name} · {i + 1}";
            pages.Add(new ScanPage(pageName, CopyPixels(Orient(frame))));
        }
        return pages;
    }

    private static BitmapSource Orient(BitmapFrame frame)
    {
        if (frame.Metadata is not BitmapMetadata metadata)
            return frame;

        var orientation = metadata.GetQuery("/app1/ifd/{ushort=274}")
            ?? metadata.GetQuery("/ifd/{ushort=274}");
        return orientation switch
        {
            (ushort)2 => Transform(frame, new ScaleTransform(-1, 1)),
            (ushort)3 => Transform(frame, new RotateTransform(180)),
            (ushort)4 => Transform(frame, new ScaleTransform(1, -1)),
            (ushort)5 => Transform(frame, new MatrixTransform(0, 1, 1, 0, 0, 0)),
            (ushort)6 => Transform(frame, new RotateTransform(90)),
            (ushort)7 => Transform(frame, new MatrixTransform(0, -1, -1, 0, 0, 0)),
            (ushort)8 => Transform(frame, new RotateTransform(270)),
            _ => frame,
        };
    }

    private static BitmapSource Transform(BitmapSource image, Transform transform)
    {
        var result = new TransformedBitmap(image, transform);
        result.Freeze();
        return result;
    }

    private static BitmapSource CopyPixels(BitmapSource source)
    {
        // A frozen BitmapFrame can still retain a decoder owned by the importing thread.
        int stride = checked((source.PixelWidth * source.Format.BitsPerPixel + 7) / 8);
        var pixels = new byte[checked(stride * source.PixelHeight)];
        source.CopyPixels(pixels, stride, 0);
        var bitmap = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
            source.Format, source.Palette, pixels, stride);
        bitmap.Freeze();
        return bitmap;
    }
}

internal sealed record ScannedImage(byte[] Jpeg, int Width, int Height, double DpiX, double DpiY);
