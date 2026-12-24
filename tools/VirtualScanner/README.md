# Paperless Virtual Scanner

Load PDFs or image files in a separate Windows app and use them as a batch in a 64-bit TWAIN scanner. This exercises the Scan button, document feeder, and review in Paperless Scan.

Each GitHub release draft includes the virtual scanner kit ZIP with both Windows apps and a fictional mixed-size test batch.

1. Open **PaperlessVirtualScanner.exe** and click **Install TWAIN scanner** once. Approve Windows' administrator prompt. Setup downloads the 64-bit source and the TWAIN manager if needed.
2. Add PDFs, PNGs, JPEGs, BMPs, or TIFFs. The file list controls the order. The loader keeps all pages of a PDF or TIFF and rasterizes PDF pages with their own dimensions. Optionally select rotation, fade, or low detail. Click **Load scanner**.
3. In the updated Paperless Scan app, choose **Settings → Manufacturer driver (TWAIN 64-bit) → Find scanners** and pick **Windows Virtual Scanner**. For several pages, use **Feeder · one-sided**. For one page per scan, use a glass mode.
4. Click **Scan and review**. Reload the batch in the companion to reset the page order before repeating a test. Change paper size in Paperless Scan to test how its scanner settings interact with the source image.

The scanner is listed by 64-bit TWAIN applications. Windows Scan uses WIA. The source reads the prepared PNGs from this Windows user's `%LOCALAPPDATA%\PaperlessScanVirtualScanner\pages` folder. Load only one batch at a time and finish the active scan before changing the batch.

Build on Windows with the .NET 10 SDK:

```powershell
dotnet publish tools/VirtualScanner/VirtualScanner.csproj -c Release -r win-x64 --self-contained
```

The loader uses the Windows PDF renderer. Setup uses the [Virtual Scanner TWAIN source v1.1.0](https://github.com/yushulx/virtual-scanner/releases/tag/v1.1.0) and the [TWAIN Working Group DSM v2.5.1](https://github.com/twain/twain-dsm/releases/tag/v2.5.1).
