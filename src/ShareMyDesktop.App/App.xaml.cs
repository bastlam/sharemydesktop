using System.Windows;
using ShareMyDesktop.App.Resources;
using ShareMyDesktop.App.Tray;
using ShareMyDesktop.Core;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Settings;

namespace ShareMyDesktop.App;

// Démarrage : instance unique, journal, réglages, anneau, pipeline, machine à états en Neutral.
// Aucune fenêtre principale. À la fermeture : image neutre publiée puis mémoire partagée libérée.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Libérés dans OnExit, fin de vie de l application.")]
public partial class App : Application
{
    private SingleInstance? _instance;
    private TrayIconController? _tray;

    public static AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = SingleInstance.Acquire();
        if (!_instance.IsFirstInstance)
        {
            // Second lancement : on ouvre le menu de l'instance existante et on s'arrête.
            _instance.SignalFirstInstance();
            _instance.Dispose();
            _instance = null;
            Shutdown();
            return;
        }

        var log = new FileLog(AppPaths.Logs, "app");
        FileLog.Shared = log;
        var store = new SettingsStore(AppPaths.SettingsFile, log);
        AppSettings settings = SettingsStore.ForgetMissingMonitor(store.Load(), MonitorEnumerator.GetMonitors().Select(m => m.DeviceName));
        if (Enum.TryParse(settings.LogLevel, out LogLevel level))
        {
            log.MinimumLevel = level;
        }

        log.Info($"ShareMyDesktop {typeof(App).Assembly.GetName().Version} starting on Windows build {Environment.OSVersion.Version.Build}.");
        DispatcherUnhandledException += (_, args) =>
        {
            log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
        };

        IRingMemory memory;
        try
        {
            memory = SharedRingMemory.CreateOrOpen();
        }
#pragma warning disable CA1031 // Sans mémoire partagée, l'application reste utilisable pour le diagnostic.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            log.Error("Shared memory could not be created; running on a private buffer", ex);
            MessageBox.Show(Strings.RingError, Strings.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            memory = new UnmanagedRingMemory();
        }

        var broadcaster = new Broadcaster(memory, StaticFrames.LoadEmbedded(), log);
        Services = new AppServices(log, store, settings, broadcaster);
        broadcaster.Start();

        _tray = new TrayIconController(Services);
        _tray.Initialize();
        _instance.ListenForActivation(() => Dispatcher.BeginInvoke(() => _tray?.ShowMenu()));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        if (Services is not null)
        {
            Services.Log.Info("ShareMyDesktop exiting.");
            Services.Dispose();
        }

        _instance?.Dispose();
        base.OnExit(e);
    }
}

// Services partagés par les fenêtres.
public sealed class AppServices : IDisposable
{
    public AppServices(FileLog log, SettingsStore store, AppSettings settings, Broadcaster broadcaster)
    {
        Log = log;
        Store = store;
        Settings = settings;
        Broadcaster = broadcaster;
    }

    public FileLog Log { get; }

    public SettingsStore Store { get; }

    public AppSettings Settings { get; private set; }

    public Broadcaster Broadcaster { get; }

    public void UpdateSettings(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Settings = change(Settings);
        try
        {
            Store.Save(Settings);
        }
        catch (IOException ex)
        {
            Log.Error("Settings could not be saved", ex);
        }
    }

    public void Dispose()
    {
        Broadcaster.Dispose();
        Log.Dispose();
    }
}
