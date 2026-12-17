using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.State;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace ShareMyDesktop.Core.Sources;

// Webcam vue par Windows, hors caméra ShareMyDesktop.
public sealed record CameraDevice(string Id, string Name);

// Liste des webcams (DeviceInformation.FindAllAsync(VideoCapture)), sans « ShareMyDesktop »
// (sinon le flux se filmerait lui-même).
public static class CameraEnumerator
{
    public const string VirtualCameraName = "ShareMyDesktop";

    public static async Task<IReadOnlyList<CameraDevice>> GetCamerasAsync()
    {
        DeviceInformationCollection devices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
        return devices
            .Where(d => d.IsEnabled && !d.Name.Contains(VirtualCameraName, StringComparison.OrdinalIgnoreCase))
            .Select(d => new CameraDevice(d.Id, d.Name))
            .ToList();
    }
}

// Relais de la vraie webcam : MediaCapture en mode partagé (lecture seule), ouvert seulement
// quand la source est active et fermé à la bascule (le voyant ne s'allume jamais sans raison).
// MediaFrameReader livre directement du NV12 à la taille du rectangle de destination (rapport
// d'aspect conservé) : Windows redimensionne, l'application ne fait que copier l'image au centre
// de la sortie 1280×720 (Nv12Letterbox).
public sealed class CameraSource : IFrameSource
{
    // HRESULT des webcams occupées ou retirées (Media Foundation).
    private const int MfEVideoRecordingDeviceLocked = unchecked((int)0xC00D3704);
    private const int MfEHwMftFailedStartStreaming = unchecked((int)0xC00D3EA2);
    private const int MfEVideoRecordingDeviceInvalidated = unchecked((int)0xC00D3E86);

    private readonly CameraDevice _device;
    private readonly FileLog _log;
    private readonly IClock _clock;
    private readonly object _frameLock = new();
    private MediaCapture? _capture;
    private MediaFrameReader? _reader;
    private byte[] _nv12 = [];
    private int _width;
    private int _height;
    private long _frameNumber;
    private long _lastFrameQpc;
    private int _started;
    private int _failed;
    private volatile bool _disposed;

    public CameraSource(CameraDevice device, int generation, FileLog log, IClock clock)
    {
        _device = device;
        Generation = generation;
        _log = log;
        _clock = clock;
    }

    public int Generation { get; }

    public long LastFrameQpc => Interlocked.Read(ref _lastFrameQpc);

    public event Action<IFrameSource>? Started;

    public event Action<IFrameSource, UnavailableReason>? Failed;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _capture = new MediaCapture();
            _capture.Failed += OnCaptureFailed;
            await _capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                VideoDeviceId = _device.Id,
                SharingMode = MediaCaptureSharingMode.SharedReadOnly,
                StreamingCaptureMode = StreamingCaptureMode.Video,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            });
            cancellationToken.ThrowIfCancellationRequested();

            MediaFrameSource? source = _capture.FrameSources.Values
                .FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color && s.Info.MediaStreamType == MediaStreamType.VideoRecord)
                ?? _capture.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color);
            if (source is null)
            {
                _log.Warn("No color frame source on the camera.");
                RaiseFailed(UnavailableReason.CameraLost);
                return;
            }

            // Lecteur en NV12, converti ensuite en BGRA : la conversion directe en BGRA de Media
            // Foundation produit, pour certaines caméras (Elgato Virtual Camera), une image rangée
            // de bas en haut (pas de ligne négatif) que SoftwareBitmap refuse.
            // Taille demandée : celle du rectangle de destination dans la sortie 1280×720.
            VideoMediaFrameFormat? format = source.CurrentFormat?.VideoFormat;
            PixelRect target = format is { Width: > 0, Height: > 0 }
                ? LetterboxCalculator.Compute((int)format.Width, (int)format.Height)
                : new PixelRect(0, 0, FrameRingLayout.Width, FrameRingLayout.Height);
            _reader = await _capture.CreateFrameReaderAsync(
                source,
                MediaEncodingSubtypes.Nv12,
                new Windows.Graphics.Imaging.BitmapSize { Width = (uint)target.Width, Height = (uint)target.Height });
            _log.Info($"Camera format {format?.Width}x{format?.Height} {format?.MediaFrameFormat?.Subtype}, delivered as NV12 {target.Width}x{target.Height}.");
            _reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
            _reader.FrameArrived += OnFrameArrived;
            MediaFrameReaderStartStatus status = await _reader.StartAsync();
            if (status != MediaFrameReaderStartStatus.Success)
            {
                _log.Warn($"Camera reader start status: {status}.");
                RaiseFailed(status == MediaFrameReaderStartStatus.ExclusiveControlNotAvailable
                    ? UnavailableReason.CameraBusy
                    : UnavailableReason.CameraLost);
                return;
            }

            _log.Info($"Camera started: {_device.Name}.");
        }
        catch (UnauthorizedAccessException)
        {
            _log.Warn("Camera access denied by Windows privacy settings.");
            RaiseFailed(UnavailableReason.CameraAccessDenied);
        }
        catch (COMException ex)
        {
            _log.Error($"Camera initialization failed (0x{ex.HResult:X8})", ex);
            RaiseFailed(ex.HResult is MfEVideoRecordingDeviceLocked or MfEHwMftFailedStartStreaming
                ? UnavailableReason.CameraBusy
                : UnavailableReason.CameraLost);
        }
    }

    private void OnCaptureFailed(MediaCapture sender, MediaCaptureFailedEventArgs args)
    {
        _log.Warn($"Camera failed: 0x{args.Code:X8} {args.Message}");
        RaiseFailed(unchecked((int)args.Code) == MfEVideoRecordingDeviceInvalidated
            ? UnavailableReason.CameraLost
            : unchecked((int)args.Code) == MfEVideoRecordingDeviceLocked ? UnavailableReason.CameraBusy : UnavailableReason.CameraLost);
    }

    private void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            using MediaFrameReference? frame = sender.TryAcquireLatestFrame();
            SoftwareBitmap? bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (bitmap is null)
            {
                return;
            }

            SoftwareBitmap nv12 = bitmap.BitmapPixelFormat == BitmapPixelFormat.Nv12
                ? bitmap
                : SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Nv12);
            try
            {
                lock (_frameLock)
                {
                    // Dimensions paires obligatoires en NV12 (on ignore une colonne ou ligne impaire).
                    int needed = nv12.PixelWidth * nv12.PixelHeight * 3 / 2;
                    if (_nv12.Length != needed)
                    {
                        _nv12 = new byte[needed];
                    }

                    // Copie plan par plan, quel que soit le pas de ligne (même négatif).
                    WinRtInterop.CopyNv12(nv12, _nv12);
                    _width = nv12.PixelWidth;
                    _height = nv12.PixelHeight;
                }
            }
            finally
            {
                if (!ReferenceEquals(nv12, bitmap))
                {
                    nv12.Dispose();
                }
            }

            Interlocked.Exchange(ref _lastFrameQpc, _clock.NowQpc);
            Interlocked.Increment(ref _frameNumber);
            if (Interlocked.Exchange(ref _started, 1) == 0)
            {
                Started?.Invoke(this);
            }
        }
#pragma warning disable CA1031 // Aucune exception ne doit sortir du gestionnaire de la webcam.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Error("Camera frame handling failed", ex);
            RaiseFailed(UnavailableReason.CameraLost);
        }
    }

    public bool TryProduce(ref long lastFrameNumber, Span<byte> nv12Destination)
    {
        long current = Interlocked.Read(ref _frameNumber);
        if (current == lastFrameNumber || _disposed)
        {
            return false;
        }

        lock (_frameLock)
        {
            if (_width < 2 || _height < 2)
            {
                return false;
            }

            Nv12Letterbox.Compose(_nv12, _width & ~1, _height & ~1, nv12Destination);
        }

        lastFrameNumber = current;
        return true;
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
        if (_reader is not null)
        {
            _reader.FrameArrived -= OnFrameArrived;
            try
            {
                _reader.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException ex)
            {
                _log.Warn($"Camera reader stop failed: {ex.InnerException?.Message}");
            }

            _reader.Dispose();
        }

        if (_capture is not null)
        {
            _capture.Failed -= OnCaptureFailed;
            _capture.Dispose(); // libère la webcam : son voyant s'éteint
        }

        _log.Info($"Camera stopped: {_device.Name}.");
    }
}
