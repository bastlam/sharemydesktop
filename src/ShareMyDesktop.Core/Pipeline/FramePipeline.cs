using System.Diagnostics;
using System.Runtime.InteropServices;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Sources;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.Core.Pipeline;

// Mesures exposées à l'écran « État » et au journal.
public readonly record struct PipelineStats(double ActualFps, double AverageProduceMs, long PublishedFrames);

// Boucle de production à 24 i/s sur un fil dédié. À chaque tour : battement, contrôle de vivacité
// de la capture (pointeur), puis, sous le verrou de l'écrivain et après lecture de l'état :
// nouvelle image de la source → conversion et publication ; sinon republication de la dernière
// image convertie ; sans source → image statique de l'état. Jamais l'ancienne image d'un écran
// après un changement d'état.
public sealed partial class FramePipeline : IDisposable
{
    private const long FramePeriod100Ns = 416_667;

    private readonly FrameRingWriter _writer;
    private readonly BroadcastController _controller;
    private readonly StaticFrames _frames;
    private readonly IClock _clock;
    private readonly FileLog _log;
    private readonly Action<BroadcastEvent> _post;
    private readonly byte[] _converted = new byte[FrameRingLayout.FrameSize];
    private Thread? _thread;
    private volatile bool _running;

    // Image convertie de la source courante (republiée tant que la source ne livre rien de nouveau).
    private bool _hasConverted;
    private int _convertedGeneration = -1;
    private long _lastFrameNumber;

    // Vivacité : dernier mouvement du pointeur sur le moniteur capturé.
    private (int X, int Y)? _lastCursor;
    private long _lastCursorMoveQpc;
    private int _stallReportedGeneration = -1;

    // Statistiques.
    private long _publishedFrames;
    private long _windowStartQpc;
    private long _windowFrames;
    private double _produceMsTotal;
    private long _produceCount;
    private PipelineStats _stats;
    private long _lastStatsLogQpc;

    public FramePipeline(
        FrameRingWriter writer,
        BroadcastController controller,
        StaticFrames frames,
        IClock clock,
        FileLog log,
        Action<BroadcastEvent> post)
    {
        _writer = writer;
        _controller = controller;
        _frames = frames;
        _clock = clock;
        _log = log;
        _post = post;
    }

    // Source de capture active (modifiée sous le verrou de l'écrivain).
    public IFrameSource? ActiveSource { get; set; }

    // Image NV12 de l'état Image(f), en cache.
    public byte[]? ImageFrame { get; set; }

    // Moniteur capturé (règle de vivacité) ; null hors capture d'écran.
    public MonitorInfo? CapturedMonitor { get; set; }

    // Position du pointeur, remplaçable dans les tests.
    public Func<(int X, int Y)?> CursorProvider { get; set; } = MonitorEnumerator.CursorPosition;

    public PipelineStats Stats => _stats;

    // Oublie la dernière image convertie (Stop, changement de source).
    public void ResetConverted()
    {
        _hasConverted = false;
        _lastFrameNumber = 0;
        _convertedGeneration = -1;
    }

    public void Start()
    {
        if (_running)
        {
            return;
        }

        _running = true;
        _windowStartQpc = _clock.NowQpc;
        _lastStatsLogQpc = _windowStartQpc;
        _thread = new Thread(Run) { IsBackground = true, Name = "FramePipeline", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private void Run()
    {
        using var timer = new HighResolutionTimer();
        long start = Stopwatch.GetTimestamp();
        long n = 0;
        while (_running)
        {
            try
            {
                Tick();
            }
#pragma warning disable CA1031 // La boucle ne doit jamais s'arrêter sur une erreur.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error("Pipeline tick failed", ex);
            }

            // Échéance suivante : n × 1/24 s depuis le départ ; une échéance manquée n'est pas rattrapée.
            n++;
            long deadline = start + (long)(n * (double)FramePeriod100Ns * Stopwatch.Frequency / 10_000_000);
            long now = Stopwatch.GetTimestamp();
            if (deadline <= now)
            {
                n = (long)((now - start) * 10_000_000.0 / Stopwatch.Frequency / FramePeriod100Ns) + 1;
                continue;
            }

            timer.Wait((deadline - now) * 10_000_000 / Stopwatch.Frequency);
        }
    }

    // Un tour de boucle (appelé directement par les tests).
    public void Tick()
    {
        _writer.Heartbeat();
        CheckLiveness();

        lock (_writer.SyncRoot)
        {
            BroadcastState state = _controller.State;
            ContentKind content = state.PublishedContent;
            IFrameSource? source = ActiveSource;

            if (state.SourceGeneration != _convertedGeneration)
            {
                _hasConverted = false;
                _lastFrameNumber = 0;
                _convertedGeneration = state.SourceGeneration;
            }

            if ((content is ContentKind.Screen or ContentKind.Camera) && source is not null && source.Generation == state.SourceGeneration)
            {
                long before = _clock.NowQpc;
                if (source.TryProduce(ref _lastFrameNumber, _converted))
                {
                    _hasConverted = true;
                    _produceMsTotal += _clock.MsSince(before);
                    _produceCount++;
                }

                Publish(_hasConverted ? _converted : _frames.Neutral, _hasConverted ? content : ContentKind.Neutral);
            }
            else if (content == ContentKind.Image && ImageFrame is { } image)
            {
                Publish(image, ContentKind.Image);
            }
            else
            {
                // Image statique de l'état (neutre ou « source indisponible »), jamais l'image d'écran.
                ContentKind staticKind = content == ContentKind.Unavailable ? ContentKind.Unavailable : ContentKind.Neutral;
                Publish(_frames.For(staticKind), staticKind);
            }
        }

        UpdateStats();
    }

    // Publie une image statique tout de suite (Stop, fermeture) ; l'appelant tient le verrou de l'écrivain.
    public void PublishStaticNow(ContentKind kind)
    {
        ResetConverted();
        Publish(_frames.For(kind), kind);
    }

    private void Publish(byte[] frame, ContentKind kind)
    {
        _writer.Publish(frame, kind);
        _publishedFrames++;
        _windowFrames++;
    }

    // Capture bloquée : le pointeur a bougé sur le moniteur capturé et aucune image n'est arrivée
    // dans la seconde qui suit ce mouvement. Un écran immobile sans mouvement ne déclenche rien.
    private void CheckLiveness()
    {
        BroadcastState state = _controller.State;
        IFrameSource? source = ActiveSource;
        MonitorInfo? monitor = CapturedMonitor;
        if (!state.IsScreenBroadcasting || source is null || monitor is null || source.Generation != state.SourceGeneration)
        {
            _lastCursor = null;
            _lastCursorMoveQpc = 0;
            return;
        }

        long now = _clock.NowQpc;
        (int X, int Y)? cursor = CursorProvider();
        if (cursor is { } c && _lastCursor is { } previous && c != previous && monitor.Contains(c.X, c.Y))
        {
            _lastCursorMoveQpc = now;
        }

        _lastCursor = cursor;
        long lastFrame = source.LastFrameQpc;
        if (_lastCursorMoveQpc != 0
            && _lastCursorMoveQpc > lastFrame
            && _clock.ElapsedMs(_lastCursorMoveQpc, now) >= 1000
            && _stallReportedGeneration != source.Generation)
        {
            _stallReportedGeneration = source.Generation;
            _log.Warn("Capture stalled: cursor moved on the captured monitor without a new frame for 1 s.");
            _post(new BroadcastEvent.SourceStalled(source.Generation));
        }
    }

    private void UpdateStats()
    {
        long now = _clock.NowQpc;
        double windowMs = _clock.ElapsedMs(_windowStartQpc, now);
        if (windowMs >= 1000)
        {
            _stats = new PipelineStats(
                _windowFrames * 1000.0 / windowMs,
                _produceCount == 0 ? 0 : _produceMsTotal / _produceCount,
                _publishedFrames);
            _windowStartQpc = now;
            _windowFrames = 0;
            _produceMsTotal = 0;
            _produceCount = 0;
        }

        if (_clock.ElapsedMs(_lastStatsLogQpc, now) >= 60_000)
        {
            _lastStatsLogQpc = now;
            _log.Info($"Pipeline stats: {_stats.ActualFps:F1} fps, produce {_stats.AverageProduceMs:F2} ms, published {_stats.PublishedFrames}.");
        }
    }

    public void Dispose()
    {
        _running = false;
        _thread?.Join(TimeSpan.FromSeconds(2));
    }

    // Minuterie d'attente haute résolution (CREATE_WAITABLE_TIMER_HIGH_RESOLUTION), repli sur Sleep.
    private sealed partial class HighResolutionTimer : IDisposable
    {
        private const uint CreateWaitableTimerHighResolution = 0x00000002;
        private const uint TimerAllAccess = 0x1F0003;
        private readonly nint _handle;

        public HighResolutionTimer()
        {
            _handle = CreateWaitableTimerExW(0, 0, CreateWaitableTimerHighResolution, TimerAllAccess);
        }

        public void Wait(long duration100Ns)
        {
            if (duration100Ns <= 0)
            {
                return;
            }

            long due = -duration100Ns; // négatif = relatif
            if (_handle != 0 && SetWaitableTimer(_handle, ref due, 0, 0, 0, false))
            {
                _ = WaitForSingleObject(_handle, 1000);
                return;
            }

            Thread.Sleep(TimeSpan.FromTicks(duration100Ns));
        }

        public void Dispose()
        {
            if (_handle != 0)
            {
                CloseHandle(_handle);
            }
        }

        [LibraryImport("kernel32.dll")]
        private static partial nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetWaitableTimer(nint timer, ref long dueTime, int period, nint completion, nint arg, [MarshalAs(UnmanagedType.Bool)] bool resume);

        [LibraryImport("kernel32.dll")]
        private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CloseHandle(nint handle);
    }
}
