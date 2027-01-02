using Microsoft.Win32;

namespace StarCitizenMobiGlass.App;

internal static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SettWorx.Azimuth";
    public const string BackgroundArgument = "--background";

    public static bool IsBackground(IEnumerable<string> arguments) =>
        arguments.Contains(BackgroundArgument, StringComparer.Ordinal);

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
            key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" {BackgroundArgument}");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
