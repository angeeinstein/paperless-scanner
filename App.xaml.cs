using System.Windows;

namespace PaperlessScan;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs args)
    {
        UiText.Initialize();
        if (args.Args is ["--twain64-worker", var directory])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            base.OnStartup(args);
            Shutdown(await Twain64Worker.RunAsync(directory));
            return;
        }
        base.OnStartup(args);
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
