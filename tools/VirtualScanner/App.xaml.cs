using System.IO;
using System.Windows;

namespace PaperlessVirtualScanner;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);
        if (args.Args is ["--install", var pages])
        {
            try
            {
                await TwainInstallation.InstallAsync(pages);
                Shutdown();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                or ArgumentException or InvalidDataException or System.Net.Http.HttpRequestException or OperationCanceledException)
            {
                MessageBox.Show(error.Message, "Virtual scanner setup", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
            return;
        }

        if (args.Args is ["--load", .. var files] && files.Length > 0)
        {
            try
            {
                await ScanBatch.LoadAsync(files.Select(Path.GetFullPath).ToArray(), 0, false, false);
                Shutdown();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                or InvalidDataException or NotSupportedException or System.Runtime.InteropServices.COMException)
            {
                Console.Error.WriteLine(error.Message);
                Shutdown(1);
            }
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
