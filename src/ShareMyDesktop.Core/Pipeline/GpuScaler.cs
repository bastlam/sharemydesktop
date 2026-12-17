using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Protocol;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice;
using Vortice.Mathematics;

namespace ShareMyDesktop.Core.Pipeline;

// Mode de mise à l'échelle effectivement utilisé.
public enum ScalerMode
{
    VideoProcessor,
    MipmapQuad,
    Cpu,
}

// Mise à l'échelle sur le GPU : processeur vidéo Direct3D 11, BGRA → BGRA 1280×720,
// fond noir, rectangle de LetterboxCalculator (jamais de rognage). Puis copie vers une
// texture de lecture (3,7 Mo) et conversion NV12 sur le processeur, ligne par ligne selon RowPitch.
// Repli GPU si le processeur vidéo est absent ou refuse le format : triangle plein écran sur une
// chaîne de mipmaps (QuadScaler). Dernier recours : relecture pleine taille et mise à l'échelle
// processeur. La variable d'environnement SHAREMYDESKTOP_SCALER (quad ou cpu) force un repli,
// pour le diagnostic.
public sealed unsafe class GpuScaler : IDisposable
{
    public const string ScalerOverrideVariable = "SHAREMYDESKTOP_SCALER";

    private const int OutWidth = FrameRingLayout.Width;
    private const int OutHeight = FrameRingLayout.Height;

    private readonly GpuDevice _gpu;
    private readonly FileLog _log;
    private readonly ID3D11VideoDevice? _videoDevice;
    private readonly ID3D11VideoContext? _videoContext;
    private readonly ID3D11Texture2D _output;
    private readonly ID3D11Texture2D _staging;
    private ID3D11VideoProcessorEnumerator? _enumerator;
    private ID3D11VideoProcessor? _processor;
    private ID3D11VideoProcessorOutputView? _outputView;
    private int _inputWidth;
    private int _inputHeight;
    private ScalerMode _mode = ScalerMode.VideoProcessor;
    private QuadScaler? _quad;

    // Repli processeur : texture de lecture pleine taille et tampon BGRA de sortie.
    private ID3D11Texture2D? _fallbackStaging;
    private byte[]? _fallbackBgra;

    public GpuScaler(GpuDevice gpu, FileLog log)
    {
        _gpu = gpu;
        _log = log;
        ID3D11Device device = gpu.Device;
        _output = device.CreateTexture2D(new Texture2DDescription
        {
            Width = OutWidth,
            Height = OutHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
        });
        _staging = device.CreateTexture2D(new Texture2DDescription
        {
            Width = OutWidth,
            Height = OutHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            CPUAccessFlags = CpuAccessFlags.Read,
        });

        string? forced = Environment.GetEnvironmentVariable(ScalerOverrideVariable);
        if (string.Equals(forced, "cpu", StringComparison.OrdinalIgnoreCase))
        {
            _log.Warn($"{ScalerOverrideVariable}=cpu: CPU scaling forced.");
            _mode = ScalerMode.Cpu;
            return;
        }

        if (string.Equals(forced, "quad", StringComparison.OrdinalIgnoreCase))
        {
            _log.Warn($"{ScalerOverrideVariable}=quad: mipmap quad scaling forced.");
            Fallback("forced");
            return;
        }

        try
        {
            _videoDevice = device.QueryInterface<ID3D11VideoDevice>();
            _videoContext = gpu.Context.QueryInterface<ID3D11VideoContext>();
        }
        catch (SharpGen.Runtime.SharpGenException ex)
        {
            Fallback($"D3D11 video processor unavailable ({ex.ResultCode})");
        }
    }

    public ScalerMode Mode => _mode;

    public bool UsesCpuFallback => _mode == ScalerMode.Cpu;

    // Passe au repli GPU (mipmaps), ou au processeur si le GPU ne sait pas générer les mipmaps.
    private void Fallback(string reason)
    {
        ReleaseProcessor();
        if (_quad is null && QuadScaler.IsSupported(_gpu.Device))
        {
            try
            {
                _quad = new QuadScaler(_gpu.Device, _gpu.Context, _output);
                _mode = ScalerMode.MipmapQuad;
                _log.Warn($"{reason}; using the GPU mipmap quad fallback.");
                return;
            }
            catch (Exception ex) when (ex is SharpGen.Runtime.SharpGenException or System.Runtime.InteropServices.COMException or DllNotFoundException)
            {
                _log.Error("GPU mipmap quad fallback unavailable", ex);
            }
        }

        _mode = ScalerMode.Cpu;
        _log.Warn($"{reason}; using CPU scaling fallback.");
    }

    // Met à l'échelle la texture source (BGRA) et écrit l'image NV12 dans destination.
    public void ScaleToNv12(ID3D11Texture2D source, Span<byte> destination)
    {
        Texture2DDescription desc = source.Description;
        if (_mode == ScalerMode.VideoProcessor)
        {
            // En cas d'échec, EnsureProcessor choisit le repli, utilisé dès cette image.
            _ = EnsureProcessor((int)desc.Width, (int)desc.Height);
        }

        if (_mode == ScalerMode.MipmapQuad)
        {
            _quad!.Scale(source);
            ReadBackAndConvert(_output, _staging, OutWidth, OutHeight, destination);
            return;
        }

        if (_mode == ScalerMode.Cpu)
        {
            ScaleOnCpu(source, desc, destination);
            return;
        }

        using ID3D11VideoProcessorInputView inputView = _videoDevice!.CreateVideoProcessorInputView(
            source,
            _enumerator!,
            new VideoProcessorInputViewDescription
            {
                FourCC = 0,
                ViewDimension = VideoProcessorInputViewDimension.Texture2D,
                Texture2D = new Texture2DVideoProcessorInputView { MipSlice = 0, ArraySlice = 0 },
            });

        var stream = new VideoProcessorStream { Enable = true, InputSurface = inputView };
        _videoContext!.VideoProcessorBlt(_processor!, _outputView!, 0, 1, [stream]);
        ReadBackAndConvert(_output, _staging, OutWidth, OutHeight, destination);
    }

    // Crée (ou recrée si la taille de la source change) le processeur vidéo.
    private bool EnsureProcessor(int width, int height)
    {
        if (_processor is not null && width == _inputWidth && height == _inputHeight)
        {
            return true;
        }

        ReleaseProcessor();
        var content = new VideoProcessorContentDescription
        {
            InputFrameFormat = VideoFrameFormat.Progressive,
            InputFrameRate = new Rational(24, 1),
            InputWidth = (uint)width,
            InputHeight = (uint)height,
            OutputFrameRate = new Rational(24, 1),
            OutputWidth = OutWidth,
            OutputHeight = OutHeight,
            Usage = VideoUsage.OptimalQuality,
        };

        try
        {
            _enumerator = _videoDevice!.CreateVideoProcessorEnumerator(content);
            VideoProcessorFormatSupport support = _enumerator.CheckVideoProcessorFormat(Format.B8G8R8A8_UNorm);
            if ((support & VideoProcessorFormatSupport.Input) == 0 || (support & VideoProcessorFormatSupport.Output) == 0)
            {
                Fallback("Video processor refuses BGRA");
                return false;
            }

            _processor = _videoDevice.CreateVideoProcessor(_enumerator, 0);
            _outputView = _videoDevice.CreateVideoProcessorOutputView(
                _output,
                _enumerator,
                new VideoProcessorOutputViewDescription
                {
                    ViewDimension = VideoProcessorOutputViewDimension.Texture2D,
                    Texture2D = new Texture2DVideoProcessorOutputView { MipSlice = 0 },
                });

            PixelRect dest = LetterboxCalculator.Compute(width, height);
            _videoContext!.VideoProcessorSetStreamFrameFormat(_processor, 0, VideoFrameFormat.Progressive);
            _videoContext.VideoProcessorSetStreamSourceRect(_processor, 0, true, new RawRect(0, 0, width, height));
            _videoContext.VideoProcessorSetStreamDestRect(_processor, 0, true, new RawRect(dest.X, dest.Y, dest.Right, dest.Bottom));
            _videoContext.VideoProcessorSetOutputTargetRect(_processor, true, new RawRect(0, 0, OutWidth, OutHeight));
            _videoContext.VideoProcessorSetOutputBackgroundColor(_processor, false, new VideoColor { Rgba = new VideoColorRgba { R = 0, G = 0, B = 0, A = 1 } });
            _videoContext.VideoProcessorSetStreamAutoProcessingMode(_processor, 0, false);

            _inputWidth = width;
            _inputHeight = height;
            _log.Info($"GPU scaler ready: {width}x{height} -> {OutWidth}x{OutHeight}, dest {dest}.");
            return true;
        }
        catch (SharpGen.Runtime.SharpGenException ex) when (!GpuDevice.IsDeviceLost(ex))
        {
            Fallback($"Video processor creation failed ({ex.ResultCode})");
            return false;
        }
    }

    // Relit la texture BGRA 1280×720 et la convertit en NV12 selon le RowPitch renvoyé par Map.
    private void ReadBackAndConvert(ID3D11Texture2D texture, ID3D11Texture2D staging, int width, int height, Span<byte> destination)
    {
        ID3D11DeviceContext context = _gpu.Context;
        context.CopyResource(staging, texture);
        MappedSubresource mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            Nv12Converter.Convert((byte*)mapped.DataPointer, (int)mapped.RowPitch, width, height, destination);
        }
        finally
        {
            context.Unmap(staging, 0);
        }
    }

    // Repli : relecture pleine taille, mise à l'échelle et conversion sur le processeur.
    private void ScaleOnCpu(ID3D11Texture2D source, Texture2DDescription desc, Span<byte> destination)
    {
        ID3D11DeviceContext context = _gpu.Context;
        if (_fallbackStaging is null
            || _fallbackStaging.Description.Width != desc.Width
            || _fallbackStaging.Description.Height != desc.Height)
        {
            _fallbackStaging?.Dispose();
            _fallbackStaging = _gpu.Device.CreateTexture2D(new Texture2DDescription
            {
                Width = desc.Width,
                Height = desc.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Staging,
                CPUAccessFlags = CpuAccessFlags.Read,
            });
        }

        _fallbackBgra ??= new byte[CpuScaler.OutputSize];
        context.CopyResource(_fallbackStaging, source);
        MappedSubresource mapped = context.Map(_fallbackStaging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            CpuScaler.ScaleLetterbox((byte*)mapped.DataPointer, (int)desc.Width, (int)desc.Height, (int)mapped.RowPitch, _fallbackBgra);
        }
        finally
        {
            context.Unmap(_fallbackStaging, 0);
        }

        Nv12Converter.Convert(_fallbackBgra, CpuScaler.OutputPitch, OutWidth, OutHeight, destination);
    }

    private void ReleaseProcessor()
    {
        _outputView?.Dispose();
        _outputView = null;
        _processor?.Dispose();
        _processor = null;
        _enumerator?.Dispose();
        _enumerator = null;
        _inputWidth = 0;
        _inputHeight = 0;
    }

    public void Dispose()
    {
        ReleaseProcessor();
        _quad?.Dispose();
        _fallbackStaging?.Dispose();
        _videoContext?.Dispose();
        _videoDevice?.Dispose();
        _staging.Dispose();
        _output.Dispose();
    }
}
