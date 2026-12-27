using Velopack;

namespace StarCitizenMobiGlass.App;

internal static class Program
{
    internal static SingleInstance? Instance { get; private set; }

    [STAThread]
    public static void Main(string[] arguments)
    {
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => StartWithWindows.Default.Remove())
            .Run();
        Instance = SingleInstance.TryAcquire();
        if (Instance is null)
        {
            // Started by Windows at sign-in while already running: nothing to do.
            // Started by hand: bring up the copy that is already running.
            if (!StartWithWindows.IsBackground(arguments) && !SingleInstance.ShowRunningCopy())
                System.Windows.MessageBox.Show("mobiGlas is already running. Open it from its tray icon.", "Star Citizen mobiGlas");
            return;
        }
        using (Instance)
        {
            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
    }
}
