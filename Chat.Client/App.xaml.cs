using System.Windows;

namespace Chat.Client;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Theme.Apply(false);
        base.OnStartup(e);
    }
}
