namespace ShareMyDesktop.Core.Platform;

// Instance unique par session : mutex « Local\ShareMyDesktop.App ».
// Un second lancement signale l'instance existante (événement « Local\ShareMyDesktop.Activate ») et se ferme.
public sealed class SingleInstance : IDisposable
{
    public const string MutexName = @"Local\ShareMyDesktop.App";
    public const string ActivateEventName = @"Local\ShareMyDesktop.Activate";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activate;
    private readonly bool _owned;
    private RegisteredWaitHandle? _registration;

    private SingleInstance(Mutex mutex, EventWaitHandle activate, bool owned)
    {
        _mutex = mutex;
        _activate = activate;
        _owned = owned;
    }

    public bool IsFirstInstance => _owned;

    public static SingleInstance Acquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        var activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        return new SingleInstance(mutex, activate, createdNew);
    }

    // Instance secondaire : demande à la première d'ouvrir son menu.
    public void SignalFirstInstance() => _activate.Set();

    // Instance principale : appelle callback à chaque second lancement.
    public void ListenForActivation(Action callback)
    {
        _registration = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _registration?.Unregister(null);
        if (_owned)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
        _activate.Dispose();
    }
}
