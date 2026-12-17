using System.Collections.Concurrent;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Sources;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.Core;

// État affiché par l'écran « État » et l'export du diagnostic.
public sealed record BroadcastStatus(
    BroadcastState State,
    PipelineStats Pipeline,
    int? ActiveReaders,
    RingSnapshot Ring,
    string? LastError);

// Orchestrateur : relie la machine à états, les sources, la boucle de production et l'anneau.
// Les événements sont traités par un seul fil (file d'attente), sauf Stop qui la contourne.
public sealed class Broadcaster : IDisposable
{
    private readonly FileLog _log;
    private readonly IClock _clock;
    private readonly FrameRingWriter _writer;
    private readonly FrameRingInspector _inspector;
    private readonly StaticFrames _frames;
    private readonly FramePipeline _pipeline;
    private readonly ReadersLostDetector _readersDetector;
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _eventThread;
    private readonly Timer _probeTimer;
    private SessionWatcher? _sessionWatcher;
    private IFrameSource? _source;
    private (string Path, byte[] Frame)? _pendingImage;
    private bool _secureDesktop;
    private int _probeTicks;
    private long _overflowSeenQpc;
    private long _selectRequestedQpc;
    private int _startingGeneration = -1;
    private long _startingSinceQpc;
    private int _gpuRetries;

    // Débordement de la table des lecteurs : indicateur tenu 3 s après sa dernière lecture.
    private const double OverflowHoldMs = 3000;

    // Source sélectionnée qui ne livre aucune image : abandon après ce délai.
    public const double StartTimeoutMs = 5000;

    // Perte du GPU en diffusion d'écran : appareil et source recréés après ce délai,
    // au plus GpuMaxRetries fois de suite.
    private const int GpuRetryDelayMs = 2000;
    private const int GpuMaxRetries = 3;
    private bool _disposed;

    public Broadcaster(IRingMemory memory, StaticFrames frames, FileLog log, IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(memory);
        _log = log;
        _clock = clock ?? QpcClock.Instance;
        _frames = frames;
        _writer = new FrameRingWriter(memory, _clock, (uint)Environment.ProcessId);
        _inspector = new FrameRingInspector(memory, _clock);
        _readersDetector = new ReadersLostDetector(_clock);
        Controller = new BroadcastController();
        Controller.StateChanged += (_, result) => StateChanged?.Invoke(result);
        _pipeline = new FramePipeline(_writer, Controller, frames, _clock, log, Post);
        CameraProvider = async () =>
        {
            IReadOnlyList<CameraDevice> cameras = await CameraEnumerator.GetCamerasAsync().ConfigureAwait(false);
            string? preferred = PreferredCameraId;
            return cameras.FirstOrDefault(c => string.Equals(c.Id, preferred, StringComparison.OrdinalIgnoreCase))
                ?? (cameras.Count > 0 ? cameras[0] : null);
        };

        // L'application démarre toujours sur l'image neutre, publiée avant tout le reste.
        lock (_writer.SyncRoot)
        {
            _pipeline.PublishStaticNow(ContentKind.Neutral);
        }

        _log.Info($"Ring ready (existed={memory.Existed}, generation={_writer.Generation}).");
        _eventThread = new Thread(ProcessQueue) { IsBackground = true, Name = "BroadcastEvents" };
        _probeTimer = new Timer(_ => Probe(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public BroadcastController Controller { get; }

    public FrameRingInspector Inspector => _inspector;

    public string? LastError { get; private set; }

    // Webcam choisie dans le menu (identifiant Windows) ; null ou absente = la première trouvée.
    public string? PreferredCameraId
    {
        get => Volatile.Read(ref _preferredCameraId);
        set => Volatile.Write(ref _preferredCameraId, value);
    }

    private string? _preferredCameraId;

    // Fournisseur de la webcam à relayer : la webcam choisie si elle est branchée, sinon la première.
    public Func<Task<CameraDevice?>> CameraProvider { get; set; }

    // Changement d'état (appelé sur un fil de travail : l'interface doit repasser sur son fil).
    public event Action<TransitionResult>? StateChanged;

    // Message à montrer à l'utilisateur (fichier image illisible, etc.).
    public event Action<string>? UserMessage;

    public void Start(bool watchSystem = true)
    {
        _eventThread.Start();
        _pipeline.Start();
        if (watchSystem)
        {
            _sessionWatcher = new SessionWatcher();
            _sessionWatcher.EventRaised += Post;
            _sessionWatcher.DisplayChanged += () => _queue.Add(CheckMonitorStillPresent);
        }

        _probeTimer.Change(250, 250);
    }

    public void Post(BroadcastEvent evt) => _queue.Add(() => Process(evt));

    public void SelectScreen(MonitorInfo monitor)
    {
        Interlocked.Exchange(ref _selectRequestedQpc, _clock.NowQpc);
        Interlocked.Exchange(ref _gpuRetries, 0);
        Post(new BroadcastEvent.SelectScreen(monitor.DeviceName));
    }

    public void SelectCamera()
    {
        Interlocked.Exchange(ref _selectRequestedQpc, _clock.NowQpc);
        Post(new BroadcastEvent.SelectCamera());
    }

    // Choisit la webcam à relayer, puis la diffuse.
    public void SelectCamera(CameraDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        PreferredCameraId = device.Id;
        SelectCamera();
    }

    public void SelectNeutralImage() => Post(new BroadcastEvent.SelectImage(null));

    // Décode l'image (une fois), puis demande l'état Image(f) ; fichier illisible → Neutral et message.
    public async Task SelectImageAsync(string path)
    {
        try
        {
            byte[] frame = await ImageLoader.LoadNv12Async(path).ConfigureAwait(false);
            _queue.Add(() =>
            {
                _pendingImage = (path, frame);
                Process(new BroadcastEvent.SelectImage(path, Loaded: true));
            });
        }
#pragma warning disable CA1031 // Tout échec de décodage devient « fichier illisible ».
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Warn($"Image '{Path.GetFileName(path)}' unreadable: {ex.GetType().Name}: {ex.Message}");
            Post(new BroadcastEvent.SelectImage(path, Loaded: false));
        }
    }

    // Arrêt immédiat (clic « Arrêter » ou raccourci global) : contourne la file. Sous le verrou
    // de l'écrivain : état Neutral, dernière image oubliée, image neutre publiée ; puis arrêt de la source.
    public void StopNow(long pressedQpc = 0)
    {
        TransitionResult result;
        lock (_writer.SyncRoot)
        {
            result = Controller.Handle(new BroadcastEvent.Stop());
            _pipeline.PublishStaticNow(ContentKind.Neutral);
        }

        if (pressedQpc != 0)
        {
            _log.Info($"Stop: neutral frame published {_clock.MsSince(pressedQpc):F1} ms after the key press.");
        }
        else
        {
            _log.Info("Stop: neutral frame published.");
        }

        _queue.Add(() => ApplySource(result));
    }

    public BroadcastStatus GetStatus()
    {
        RingSnapshot snapshot = _inspector.Snapshot();
        int? readers = snapshot.ReaderOverflow || IsOverflowRecent() ? null : snapshot.ActiveReaderCount;
        return new BroadcastStatus(Controller.State, _pipeline.Stats, readers, snapshot, LastError);
    }

    // Débordement de la table des lecteurs vu depuis moins de 3 s (indicateur effacé
    // par la sonde, remis à 1 chaque seconde par un filtre sans case).
    private bool IsOverflowRecent()
    {
        long seen = Interlocked.Read(ref _overflowSeenQpc);
        return seen != 0 && _clock.MsSince(seen) < OverflowHoldMs;
    }

    private void ProcessQueue()
    {
        foreach (Action action in _queue.GetConsumingEnumerable())
        {
            try
            {
                action();
            }
#pragma warning disable CA1031 // Le fil des événements ne doit jamais s'arrêter.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error("Event processing failed", ex);
            }
        }
    }

    private void Process(BroadcastEvent evt)
    {
        TransitionResult result;
        lock (_writer.SyncRoot)
        {
            result = Controller.Handle(evt);
            if (result.SourceChanged)
            {
                _pipeline.ResetConverted();
            }
        }

        if (!result.Handled)
        {
            _log.Debug(result.Message ?? $"Event {evt} ignored.");
            return;
        }

        _log.Info($"{result.Previous} --{evt.GetType().Name}--> {result.Next}");
        if (result.Next.Mode == BroadcastMode.Unavailable)
        {
            LastError = result.Next.Reason.ToString();
        }

        // Mesure du CUJ 1 (objectif 1 s) : du clic à la première image de la source.
        if (result.Next.IsLive && !result.Previous.IsLive)
        {
            long requested = Interlocked.Exchange(ref _selectRequestedQpc, 0);
            if (requested != 0)
            {
                _log.Info($"First source frame {_clock.MsSince(requested):F0} ms after the selection.");
            }

            if (result.Next.Mode == BroadcastMode.Screen)
            {
                Interlocked.Exchange(ref _gpuRetries, 0);
            }
        }

        if (result.Previous.Mode == BroadcastMode.Screen && result.Next is { Mode: BroadcastMode.Unavailable, Reason: UnavailableReason.GpuDeviceLost })
        {
            ScheduleGpuRetry(result.Previous.MonitorId!, result.Next.SourceGeneration);
        }

        if (result.Message is not null)
        {
            UserMessage?.Invoke(result.Message);
        }

        ApplySource(result);
    }

    // Perte du GPU (mise à jour de pilote, changement de carte) : l'appareil et la source sont
    // recréés après un court délai, tant que l'état n'a pas changé entre-temps (Stop, autre
    // sélection, verrouillage). En attendant, l'image « source indisponible » est publiée.
    private void ScheduleGpuRetry(string monitorId, int generation)
    {
        int attempt = Interlocked.Increment(ref _gpuRetries);
        if (attempt > GpuMaxRetries)
        {
            _log.Warn($"GPU device lost {GpuMaxRetries} times in a row; waiting for the user.");
            return;
        }

        _ = Task.Delay(GpuRetryDelayMs).ContinueWith(
            _ => _queue.Add(() =>
            {
                BroadcastState state = Controller.State;
                if (state is { Mode: BroadcastMode.Unavailable, Reason: UnavailableReason.GpuDeviceLost } && state.SourceGeneration == generation)
                {
                    _log.Info($"Recreating the GPU device and the capture of {monitorId} (attempt {attempt}).");
                    Process(new BroadcastEvent.SelectScreen(monitorId));
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    // Arrête l'ancienne source et démarre celle du nouvel état (sur le fil des événements).
    private void ApplySource(TransitionResult result)
    {
        BroadcastState next = result.Next;
        if (next.Mode == BroadcastMode.Image && _pendingImage is { } image && image.Path == next.ImagePath)
        {
            _pipeline.ImageFrame = image.Frame;
        }

        if (!result.SourceChanged)
        {
            return;
        }

        IFrameSource? old = _source;
        lock (_writer.SyncRoot)
        {
            _pipeline.ActiveSource = null;
            _pipeline.CapturedMonitor = null;
        }

        _source = null;
        old?.Dispose();

        // L'état a pu changer pendant l'arrêt : on ne démarre que si la sélection est toujours d'actualité.
        BroadcastState current = Controller.State;
        if (!current.HasCaptureSource || current.SourceGeneration != next.SourceGeneration || current.Mode != next.Mode)
        {
            return;
        }

        StartSource(current);
    }

    private void StartSource(BroadcastState state)
    {
        int generation = state.SourceGeneration;
        IFrameSource source;
        MonitorInfo? monitor = null;
        if (state.Mode == BroadcastMode.Screen)
        {
            monitor = MonitorEnumerator.Find(state.MonitorId!);
            if (monitor is null)
            {
                _log.Warn($"Monitor {state.MonitorId} not found.");
                Process(new BroadcastEvent.SourceFailed(generation, UnavailableReason.MonitorLost));
                return;
            }

            source = new ScreenSource(monitor, generation, _log, _clock);
        }
        else
        {
            CameraDevice? device = CameraProvider().GetAwaiter().GetResult();
            if (device is null)
            {
                _log.Warn("No webcam available.");
                Process(new BroadcastEvent.SourceFailed(generation, UnavailableReason.CameraLost));
                return;
            }

            source = new CameraSource(device, generation, _log, _clock);
        }

        source.Started += s => Post(new BroadcastEvent.SourceStarted(s.Generation));
        source.Failed += (s, reason) => Post(new BroadcastEvent.SourceFailed(s.Generation, reason));
        _source = source;
        lock (_writer.SyncRoot)
        {
            _pipeline.ActiveSource = source;
            _pipeline.CapturedMonitor = monitor;
        }

        try
        {
            source.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
#pragma warning disable CA1031 // Tout échec de démarrage devient un événement de la machine à états.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Error("Source start failed", ex);
            Process(new BroadcastEvent.SourceFailed(generation, StartFailureReason(state.Mode, ex)));
        }
    }

    // Raison d'un échec au démarrage : webcam perdue ; perte du GPU ; sinon capture d'écran
    // impossible (CaptureStalled : « choisissez à nouveau, exportez le diagnostic »).
    private static UnavailableReason StartFailureReason(BroadcastMode mode, Exception ex) =>
        mode == BroadcastMode.Camera ? UnavailableReason.CameraLost
        : GpuDevice.IsDeviceLost(ex) ? UnavailableReason.GpuDeviceLost
        : UnavailableReason.CaptureStalled;

    // Source sélectionnée sans aucune image après StartTimeoutMs : webcam occupée
    // (mode partagé refusé en silence, par exemple), ou capture d'écran muette.
    private void CheckStartTimeout()
    {
        BroadcastState state = Controller.State;
        if (!state.HasCaptureSource || state.IsLive)
        {
            _startingGeneration = -1;
            return;
        }

        if (_startingGeneration != state.SourceGeneration)
        {
            _startingGeneration = state.SourceGeneration;
            _startingSinceQpc = _clock.NowQpc;
            return;
        }

        if (_startingSinceQpc != 0 && _clock.MsSince(_startingSinceQpc) >= StartTimeoutMs)
        {
            _startingSinceQpc = 0;   // une seule fois par sélection
            UnavailableReason reason = state.Mode == BroadcastMode.Camera ? UnavailableReason.CameraBusy : UnavailableReason.CaptureStalled;
            _log.Warn($"No frame from the source {StartTimeoutMs:F0} ms after the selection; {reason}.");
            Post(new BroadcastEvent.SourceFailed(state.SourceGeneration, reason));
        }
    }

    // WM_DISPLAYCHANGE : le moniteur capturé existe-t-il encore ?
    private void CheckMonitorStillPresent()
    {
        BroadcastState state = Controller.State;
        if (state.Mode == BroadcastMode.Screen && state.MonitorId is { } id && MonitorEnumerator.Find(id) is null)
        {
            _log.Warn($"Monitor {id} disappeared after a display change.");
            Process(new BroadcastEvent.SourceFailed(state.SourceGeneration, UnavailableReason.MonitorLost));
        }
    }

    // Toutes les 250 ms : bureau sécurisé (UAC) ; toutes les secondes : règle des lecteurs.
    private void Probe()
    {
        try
        {
            bool secure = SecureDesktopProbe.IsSecureDesktopActive();
            if (secure && !_secureDesktop && SecureDesktopProbe.IsSessionLocked())
            {
                // Écran de verrouillage, pas une invite UAC : la sonde a pu passer avant le
                // message WTS_SESSION_LOCK. La raison affichée doit être « session verrouillée ».
                Post(new BroadcastEvent.SessionLocked());
            }
            else if (secure != _secureDesktop)
            {
                _secureDesktop = secure;
                Post(secure ? new BroadcastEvent.SecureDesktopEntered() : new BroadcastEvent.SecureDesktopLeft());
            }

            if (++_probeTicks % 4 == 0)
            {
                CheckStartTimeout();

                if (_writer.TakeReaderOverflow())
                {
                    Interlocked.Exchange(ref _overflowSeenQpc, _clock.NowQpc);
                }

                int? readers = IsOverflowRecent() ? null : _inspector.ActiveReaderCount();
                if (_readersDetector.Update(Controller.State.IsScreenBroadcasting, readers))
                {
                    _log.Info("No reader for 5 s while the screen was broadcast.");
                    Post(new BroadcastEvent.ReadersLost());
                }
            }
        }
#pragma warning disable CA1031 // Une sonde ne doit jamais faire tomber l'application.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Error("Probe failed", ex);
        }
    }

    // À la fermeture : image neutre publiée, puis battement à 0 et libération de la mémoire partagée.
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _probeTimer.Dispose();
        _sessionWatcher?.Dispose();
        lock (_writer.SyncRoot)
        {
            Controller.Handle(new BroadcastEvent.Stop());
            _pipeline.PublishStaticNow(ContentKind.Neutral);
        }

        _pipeline.Dispose();
        _queue.CompleteAdding();
        _eventThread.Join(TimeSpan.FromSeconds(3));
        _source?.Dispose();
        lock (_writer.SyncRoot)
        {
            _writer.MarkStopped();
        }

        _writer.Dispose();
        _queue.Dispose();
        _log.Info("Broadcaster disposed.");
    }
}
