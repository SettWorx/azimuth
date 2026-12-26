namespace StarCitizenMobiGlass.App;

/// <summary>
/// One companion per Windows session. A second launch asks the running copy to show its
/// control window, so a copy started with Windows is never doubled by a click on the shortcut.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    public const string DefaultName = "StarCitizenMobiGlass";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle show)
    {
        _mutex = mutex;
        _show = show;
    }

    /// <summary>Returns null when another copy already holds the name.</summary>
    public static SingleInstance? TryAcquire(string name = DefaultName)
    {
        var mutex = new Mutex(false, $"Local\\{name}.Instance", out var first);
        if (!first)
        {
            mutex.Dispose();
            return null;
        }
        return new SingleInstance(mutex, new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\{name}.Show"));
    }

    /// <summary>Asks the running copy to show its control window. False when it is not listening.</summary>
    public static bool ShowRunningCopy(string name = DefaultName)
    {
        if (!EventWaitHandle.TryOpenExisting($"Local\\{name}.Show", out var signal)) return false;
        using (signal) return signal.Set();
    }

    /// <summary>Calls back on a pool thread each time another launch asks for the window.</summary>
    public void Listen(Action showRequested)
    {
        _wait?.Unregister(null);
        _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => showRequested(), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _show.Dispose();
        _mutex.Dispose();
    }
}
