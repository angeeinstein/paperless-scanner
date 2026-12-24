namespace PaperlessScan;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // The scan worker is a second copy of this app. An update there would interrupt the scan.
        if (args is not [App.WorkerArgument, ..])
            AppUpdates.Start();
        App.Main();
    }
}
