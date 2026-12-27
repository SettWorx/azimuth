using Microsoft.Win32;
using StarCitizenMobiGlass.App;

namespace StarCitizenMobiGlass.TelemetryHarness;

// Start with Windows writes one per-user Run value for this copy; a second launch finds the first.
internal static class StartupCheck
{
    public static void Run()
    {
        // A scratch key, so the check never touches the real Run list.
        const string root = @"Software\StarCitizenMobiGlassHarness";
        const string key = root + @"\Run";
        var here = new StartWithWindows(key, "Companion", @"C:\Apps\mobiGlas\StarCitizenMobiGlass.exe");
        var elsewhere = new StartWithWindows(key, "Companion", @"D:\Other\StarCitizenMobiGlass.exe");
        Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        try
        {
            Require(!here.IsEnabled, "Start with Windows is off until it is chosen.");
            here.Set(true);
            using (var run = Registry.CurrentUser.OpenSubKey(key))
                Require(run?.GetValue("Companion") as string == "\"C:\\Apps\\mobiGlas\\StarCitizenMobiGlass.exe\" --background",
                    "Start with Windows must launch this copy quoted, with --background.");
            Require(here.IsEnabled, "Start with Windows reads back as on.");
            Require(!elsewhere.IsEnabled, "An entry for another copy reads as off.");
            elsewhere.Remove();
            Require(here.IsEnabled, "Removing must leave another copy's entry alone.");
            here.Remove();
            Require(!here.IsEnabled, "Removing this copy's entry turns it off.");
            here.Set(false);
            Require(!here.IsEnabled, "Turning it off twice is harmless.");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false); }

        Require(StartWithWindows.IsBackground(["--background"]), "--background starts in the tray.");
        Require(!StartWithWindows.IsBackground([]) && !StartWithWindows.IsBackground(["--Background", "background"]),
            "Only the exact --background argument starts in the tray.");

        var name = $"StarCitizenMobiGlassHarness.{Guid.NewGuid():N}";
        Require(!SingleInstance.ShowRunningCopy(name), "There is no running copy to show before one starts.");
        using (var first = SingleInstance.TryAcquire(name))
        {
            Require(first is not null, "The first copy takes the instance name.");
            Require(SingleInstance.TryAcquire(name) is null, "A second copy must find the first.");
            using var shown = new ManualResetEventSlim();
            first!.Listen(shown.Set);
            Require(SingleInstance.ShowRunningCopy(name) && shown.Wait(TimeSpan.FromSeconds(5)),
                "A second launch must ask the running copy for its window.");
        }
        using (var next = SingleInstance.TryAcquire(name))
            Require(next is not null, "The name is free again once the first copy has gone.");

        Console.WriteLine("PASS: Start with Windows writes one entry for this copy, and a second launch finds the first.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
