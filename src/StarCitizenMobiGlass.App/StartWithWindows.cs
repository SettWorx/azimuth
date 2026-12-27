using Microsoft.Win32;

namespace StarCitizenMobiGlass.App;

/// <summary>
/// Per-user "Start with Windows": a value under HKCU\...\Run that starts this copy of the
/// companion straight into the tray. No admin rights, and nothing outside the user's own registry.
/// </summary>
internal sealed class StartWithWindows(string keyPath, string valueName, string executable)
{
    /// <summary>Start in the tray without opening the control window.</summary>
    public const string BackgroundArgument = "--background";

    public static StartWithWindows Default { get; } = new(
        @"Software\Microsoft\Windows\CurrentVersion\Run", "Star Citizen mobiGlas", Environment.ProcessPath ?? "");

    public static bool IsBackground(IEnumerable<string> arguments) =>
        arguments.Contains(BackgroundArgument, StringComparer.Ordinal);

    internal string Command => $"\"{executable}\" {BackgroundArgument}";

    /// <summary>True only when Windows starts this copy; an entry left by another copy reads as off here.</summary>
    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key?.GetValue(valueName) is string current &&
                string.Equals(current, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        if (enabled) key.SetValue(valueName, Command);
        else key.DeleteValue(valueName, throwOnMissingValue: false);
    }

    /// <summary>Removes the entry when it points at this copy, leaving another copy's entry alone.</summary>
    public void Remove()
    {
        try { if (IsEnabled) Set(false); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { }
    }
}
