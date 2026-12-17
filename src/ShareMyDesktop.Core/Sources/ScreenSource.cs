using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.State;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace ShareMyDesktop.Core.Sources;

// Capture d'un moniteur entier par Windows.Graphics.Capture : pool d'images libre de fil,
// 2 tampons, pointeur visible, bordure jaune de Windows laissée active. Windows ne livre
// une image que si l'écran change : un écran immobile ne coûte presque rien.
public sealed class ScreenSource : IFrameSource
{
    private readonly MonitorInfo _monitor;
    private readonly FileLog _log;
    private readonly IClock _clock;
    private readonly object _copyLock = new();
    private GpuDevice? _gpu;
    private GpuScaler? _scaler;
    private IDirect3DDevice? _winrtDevice;
    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private ID3D11Texture2D? _copy;
    private SizeInt32 _poolSize;
    private long _frameNumber;
    private long _lastFrameQpc;
    private int _started;
    private int _failed;
    private volatile bool _disposed;

    public ScreenSource(MonitorInfo monitor, int generation, FileLog log, IClock clock)
    {
        _monitor = monitor;
        Generation = generation;
        _log = log;
        _clock = clock;
    }

    public int Generation { get; }

    public MonitorInfo Monitor => _monitor;

    public long LastFrameQpc => Interlocked.Read(ref _lastFrameQpc);

    public event Action<IFrameSource>? Started;

    public event Action<IFrameSource, UnavailableReason>? Failed;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new PlatformNotSupportedException("Windows.Graphics.Capture is not supported on this system.");
        }

        _gpu = GpuDevice.CreateForMonitor(_monitor.Handle);
        _scaler = new GpuScaler(_gpu, _log);
        using (IDXGIDevice dxgi = _gpu.Device.QueryInterface<IDXGIDevice>())
        {
            _winrtDevice = WinRtInterop.CreateDirect3DDevice(dxgi.NativePointer);
        }

        _item = WinRtInterop.CreateItemForMonitor(_monitor.Handle);
        _item.Closed += OnItemClosed;
        _poolSize = _item.Size;
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _poolSize);
        _pool.FrameArrived += OnFrameArrived;
        _session = _pool.CreateCaptureSession(_item);
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            _session.IsCursorCaptureEnabled = true;
        }

        _session.StartCapture();
        _log.Info($"Screen capture started on {_monitor.DeviceName} ({_poolSize.Width}x{_poolSize.Height}) using {_gpu.AdapterName}.");
        return Task.CompletedTask;
    }

    private void OnItemClosed(GraphicsCaptureItem sender, object args)
    {
        _log.Warn($"Capture item closed for {_monitor.DeviceName}.");
        RaiseFailed(UnavailableReason.MonitorLost);
    }

    // Gestionnaire FrameArrived : copie la texture capturée dans une texture propre au pipeline,
    // puis libère tout de suite l'image Windows.Graphics.Capture.
    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            using Direct3D11CaptureFrame? frame = sender.TryGetNextFrame();
            if (frame is null)
            {
                return;
            }

            SizeInt32 size = frame.ContentSize;
            if (size.Width != _poolSize.Width || size.Height != _poolSize.Height)
            {
                // Résolution changée : on recrée le pool ; l'image suivante aura la bonne taille.
                _poolSize = size;
                sender.Recreate(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
                return;
            }

            using var texture = new ID3D11Texture2D(WinRtInterop.GetTexturePointer(frame.Surface));
            lock (_copyLock)
            {
                Texture2DDescription desc = texture.Description;
                if (_copy is null || _copy.Description.Width != desc.Width || _copy.Description.Height != desc.Height)
                {
                    _copy?.Dispose();
                    _copy = _gpu!.Device.CreateTexture2D(new Texture2DDescription
                    {
                        Width = desc.Width,
                        Height = desc.Height,
                        MipLevels = 1,
                        ArraySize = 1,
                        Format = Format.B8G8R8A8_UNorm,
                        SampleDescription = new SampleDescription(1, 0),
                        Usage = ResourceUsage.Default,
                        BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget,
                    });
                }

                _gpu!.Context.CopyResource(_copy, texture);
            }

            Interlocked.Exchange(ref _lastFrameQpc, _clock.NowQpc);
            Interlocked.Increment(ref _frameNumber);
            if (Interlocked.Exchange(ref _started, 1) == 0)
            {
                Started?.Invoke(this);
            }
        }
#pragma warning disable CA1031 // Aucune exception ne doit sortir du gestionnaire de capture.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            HandleFailure(ex, "FrameArrived");
        }
    }

    public bool TryProduce(ref long lastFrameNumber, Span<byte> nv12Destination)
    {
        long current = Interlocked.Read(ref _frameNumber);
        if (current == lastFrameNumber || _disposed || _scaler is null)
        {
            return false;
        }

        try
        {
            lock (_copyLock)
            {
                if (_copy is null)
                {
                    return false;
                }

                _scaler.ScaleToNv12(_copy, nv12Destination);
            }

            lastFrameNumber = current;
            return true;
        }
#pragma warning disable CA1031 // Échec traduit en événement de la machine à états.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            HandleFailure(ex, "TryProduce");
            return false;
        }
    }

    private void HandleFailure(Exception ex, string where)
    {
        if (GpuDevice.IsDeviceLost(ex))
        {
            _log.Error($"GPU device lost in {where}", ex);
            RaiseFailed(UnavailableReason.GpuDeviceLost);
        }
        else
        {
            // Erreur de capture qui n'est pas une perte du GPU : « la capture ne répond plus ».
            _log.Error($"Screen capture error in {where}", ex);
            RaiseFailed(UnavailableReason.CaptureStalled);
        }
    }

    private void RaiseFailed(UnavailableReason reason)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0)
        {
            Failed?.Invoke(this, reason);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_pool is not null)
        {
            _pool.FrameArrived -= OnFrameArrived;
        }

        if (_item is not null)
        {
            _item.Closed -= OnItemClosed;
        }

        // La fermeture de la session fait disparaître la bordure jaune.
        _session?.Dispose();
        _pool?.Dispose();
        lock (_copyLock)
        {
            _copy?.Dispose();
            _copy = null;
            _scaler?.Dispose();
            _scaler = null;
        }

        _winrtDevice?.Dispose();
        _gpu?.Dispose();
        _log.Info($"Screen capture stopped on {_monitor.DeviceName}.");
    }
}
