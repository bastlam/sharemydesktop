using System.Runtime.InteropServices.WindowsRuntime;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Protocol;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace ShareMyDesktop.Core.Sources;

// Source « Image » : l'image choisie est décodée une fois (BitmapDecoder), mise à l'échelle
// avec bandes noires sur le processeur, convertie en NV12 ; le résultat est gardé en cache.
// Le GPU n'est pas utilisé.
public static class ImageLoader
{
    public const int MaxSide = 8192;
    public const long MaxFileBytes = 50L * 1024 * 1024;

    public static async Task<byte[]> LoadNv12Async(string path, CancellationToken cancellationToken = default)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException("Image file not found.", path);
        }

        if (info.Length > MaxFileBytes)
        {
            throw new InvalidDataException("Image file larger than 50 MB.");
        }

        StorageFile file = await StorageFile.GetFileFromPathAsync(info.FullName);
        using IRandomAccessStream stream = await file.OpenReadAsync();
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
        if (decoder.PixelWidth > MaxSide || decoder.PixelHeight > MaxSide)
        {
            throw new InvalidDataException("Image larger than 8192 pixels on a side.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Ignore,
            new BitmapTransform(),
            ExifOrientationMode.RespectExifOrientation,
            ColorManagementMode.ColorManageToSRgb);

        int width = bitmap.PixelWidth;
        int height = bitmap.PixelHeight;
        var bgra = new byte[width * height * 4];
        bitmap.CopyToBuffer(bgra.AsBuffer());
        return ToNv12(bgra, width, height);
    }

    // Mise à l'échelle avec bandes noires puis conversion NV12 (partagée avec NeutralFrameGen).
    public static unsafe byte[] ToNv12(byte[] bgra, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(bgra);
        var scaled = new byte[CpuScaler.OutputSize];
        fixed (byte* src = bgra)
        {
            CpuScaler.ScaleLetterbox(src, width, height, width * 4, scaled);
        }

        var nv12 = new byte[FrameRingLayout.FrameSize];
        Nv12Converter.Convert(scaled, CpuScaler.OutputPitch, FrameRingLayout.Width, FrameRingLayout.Height, nv12);
        return nv12;
    }
}
