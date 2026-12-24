using System.Windows;

namespace PaperlessScan;

public partial class App : Application
{
    internal const string WorkerArgument = "--twain64-worker";

    protected override async void OnStartup(StartupEventArgs args)
    {
        UiText.Initialize();
        if (args.Args is [WorkerArgument, var directory])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            base.OnStartup(args);
            Shutdown(await Twain64Worker.RunAsync(directory));
            return;
        }
        base.OnStartup(args);
        MainWindow = new MainWindow();
        MainWindow.Show();
        await AppUpdates.CheckRegularlyAsync();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs args)
    {
        AppUpdates.WindowsIsClosing();
        base.OnSessionEnding(args);
    }

    protected override void OnExit(ExitEventArgs args)
    {
        AppUpdates.InstallOnExit();
        base.OnExit(args);
    }
}
