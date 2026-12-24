using System.Windows;

namespace PaperlessScan;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs args)
    {
        UiText.Initialize();
        base.OnStartup(args);
    }
}
