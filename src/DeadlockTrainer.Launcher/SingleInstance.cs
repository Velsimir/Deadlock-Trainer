namespace DeadlockTrainer.Launcher;

sealed class SingleInstance : IDisposable
{
    const string MutexName = @"Local\DeadlockTrainerLauncher";
    const string ShowName = @"Local\DeadlockTrainerLauncher.Show";

    readonly Mutex _mutex;
    readonly EventWaitHandle _show;
    RegisteredWaitHandle? _wait;

    SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
    }

    public static SingleInstance? Take(TimeSpan wait)
    {
        var mutex = new Mutex(false, MutexName);
        try
        {
            if (mutex.WaitOne(wait)) return new SingleInstance(mutex);
        }
        catch (AbandonedMutexException)
        {
            return new SingleInstance(mutex);
        }
        mutex.Dispose();
        return null;
    }

    public static void ShowOther()
    {
        Native.AllowForeground();
        if (!EventWaitHandle.TryOpenExisting(ShowName, out var show)) return;
        using (show) show.Set();
    }

    public void Attach(Form form)
    {
        _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) =>
        {
            try
            {
                form.BeginInvoke(() =>
                {
                    if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
                    form.Activate();
                });
            }
            catch (InvalidOperationException)
            {
            }
        }, null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _show.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
