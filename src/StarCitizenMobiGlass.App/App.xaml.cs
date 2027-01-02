namespace StarCitizenMobiGlass.App;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        if (StartWithWindows.IsBackground(e.Args))
            window.StartInTray();
        else
            window.Show();
    }
}
