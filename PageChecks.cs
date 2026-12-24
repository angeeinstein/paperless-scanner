using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static PaperlessScan.UiText;

namespace PaperlessScan;

internal static class PageChecks
{
    private const int GridSize = 32;
    private const double MinimumInk = 16000;

    public static bool LooksBlank(IReadOnlyList<ScanPage> pages) =>
        pages.All(page => InkGrid(page.Image).Sum() < MinimumInk);

    public static async Task<int> DetectRotationAsync(BitmapSource image)
    {
        string architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "_winarm",
            Architecture.X86 => "_win32",
            _ => "_win64",
        };
        string executable = Path.Combine(AppContext.BaseDirectory, architecture, "tesseract.exe");
        string model = Path.Combine(AppContext.BaseDirectory, "assets", "tessdata");
        if (!File.Exists(executable) || !File.Exists(Path.Combine(model, "osd.traineddata")))
            return 0;

        double scale = Math.Min(1, 1800.0 / Math.Max(image.PixelWidth, image.PixelHeight));
        var bitmap = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        byte[] pixels = GrayPixels(bitmap);
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        foreach (string argument in new[] { "stdin", "stdout", "--tessdata-dir", model, "--dpi", "200", "--psm", "0", "-l", "osd" })
            process.StartInfo.ArgumentList.Add(argument);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            process.Start();
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            byte[] header = Encoding.ASCII.GetBytes($"P5\n{bitmap.PixelWidth} {bitmap.PixelHeight}\n255\n");
            await process.StandardInput.BaseStream.WriteAsync(header, timeout.Token).ConfigureAwait(false);
            await process.StandardInput.BaseStream.WriteAsync(pixels, timeout.Token).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            return process.ExitCode == 0 ? ParseRotation(await output.ConfigureAwait(false)) : 0;
        }
        catch (Exception error) when (error is IOException or Win32Exception or OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill();
            }
            catch (Exception stopped) when (stopped is InvalidOperationException or Win32Exception)
            {
                // The engine failed to start or exited before it could be stopped.
            }
            return 0;
        }
    }

    internal static int ParseRotation(string output)
    {
        int angle = 0;
        double confidence = 0;
        foreach (string line in output.Split('\n'))
        {
            if (line.StartsWith("Rotate:", StringComparison.Ordinal))
                int.TryParse(line.AsSpan("Rotate:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out angle);
            else if (line.StartsWith("Orientation confidence:", StringComparison.Ordinal))
                double.TryParse(line.AsSpan("Orientation confidence:".Length), NumberStyles.Float, CultureInfo.InvariantCulture, out confidence);
        }
        return confidence >= 12 && angle is 90 or 180 or 270 ? angle : 0;
    }

    public static int CountPossibleRepeatedFronts(IReadOnlyList<ScanPage> fronts, IReadOnlyList<ScanPage> backs)
    {
        var frontInk = fronts.Select(page => InkGrid(page.Image)).ToArray();
        int count = 0;
        for (int i = 0; i < backs.Count; i++)
        {
            var back = InkGrid(backs[i].Image);
            // Check the expected sheet and the same feed position in case the stack was reloaded unchanged.
            if (Similar(frontInk[fronts.Count - 1 - i], back) || Similar(frontInk[i], back))
                count++;
        }
        return count;
    }

    public static IReadOnlyList<ScanPage> Interleave(IReadOnlyList<ScanPage> fronts, IReadOnlyList<ScanPage> backs)
    {
        if (fronts.Count != backs.Count)
            throw new ArgumentException(T("SheetCountsDiffer"));
        var result = new List<ScanPage>(fronts.Count * 2);
        for (int i = 0; i < fronts.Count; i++)
        {
            result.Add(fronts[i] with { LabelKey = "ScannedFront", Number = result.Count + 1 });
            result.Add(backs[backs.Count - 1 - i] with { LabelKey = "ScannedBack", Number = result.Count + 1 });
        }
        return result;
    }

    private static double[] InkGrid(BitmapSource image)
    {
        const int thumbSize = GridSize * 5;
        var thumb = new TransformedBitmap(image, new ScaleTransform(
            (double)thumbSize / image.PixelWidth, (double)thumbSize / image.PixelHeight));
        var pixels = GrayPixels(thumb);
        var grid = new double[GridSize * GridSize];
        for (int y = 0; y < thumb.PixelHeight; y++)
        {
            int row = y * GridSize / thumb.PixelHeight * GridSize;
            for (int x = 0; x < thumb.PixelWidth; x++)
            {
                int darkness = Math.Max(0, 215 - pixels[y * thumb.PixelWidth + x]);
                grid[row + x * GridSize / thumb.PixelWidth] += darkness;
            }
        }
        return grid;
    }

    private static bool Similar(double[] reference, double[] candidate)
    {
        double referenceInk = reference.Sum();
        double candidateInk = candidate.Sum();
        if (Math.Min(referenceInk, candidateInk) < MinimumInk)
            return false; // Blank or almost blank pages provide too little evidence.

        double total = referenceInk + candidateInk;
        var rotated = candidate;
        for (int rotation = 0; rotation < 4; rotation++)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                double overlap = 0;
                for (int y = Math.Max(0, -dy); y < Math.Min(GridSize, GridSize - dy); y++)
                for (int x = Math.Max(0, -dx); x < Math.Min(GridSize, GridSize - dx); x++)
                    overlap += Math.Min(reference[y * GridSize + x], rotated[(y + dy) * GridSize + x + dx]);
                if (2 * overlap / total >= 0.81)
                    return true;
            }
            var next = new double[rotated.Length];
            for (int y = 0; y < GridSize; y++)
            for (int x = 0; x < GridSize; x++)
                next[x * GridSize + GridSize - 1 - y] = rotated[y * GridSize + x];
            rotated = next;
        }
        return false;
    }

    private static byte[] GrayPixels(BitmapSource image)
    {
        var gray = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
        var pixels = new byte[checked(gray.PixelWidth * gray.PixelHeight)];
        gray.CopyPixels(pixels, gray.PixelWidth, 0);
        return pixels;
    }
}
