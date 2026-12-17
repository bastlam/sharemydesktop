using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Pipeline;

// Place une image NV12 (lignes contiguës) dans la sortie NV12 1280×720 : rapport d'aspect
// conservé, image centrée, bandes noires. Cas courant : l'image a déjà la taille du rectangle
// de destination (Windows l'a redimensionnée), simple copie ligne par ligne. Sinon, mise à
// l'échelle au plus proche voisin (repli, rare).
public static class Nv12Letterbox
{
    private const byte BlackY = 16;
    private const byte BlackUv = 128;

    public static void Compose(ReadOnlySpan<byte> source, int width, int height, Span<byte> destination)
    {
        const int outW = FrameRingLayout.Width;
        const int outH = FrameRingLayout.Height;
        if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "NV12 size must be even and at least 2×2.");
        }

        if (source.Length < width * height * 3 / 2 || destination.Length < FrameRingLayout.FrameSize)
        {
            throw new ArgumentException("Buffer too small.");
        }

        PixelRect rect = LetterboxCalculator.Compute(width, height);
        Span<byte> dstY = destination[..(outW * outH)];
        Span<byte> dstUv = destination.Slice(outW * outH, outW * outH / 2);
        ReadOnlySpan<byte> srcY = source[..(width * height)];
        ReadOnlySpan<byte> srcUv = source.Slice(width * height, width * height / 2);

        // Bandes noires seulement là où l'image ne couvre pas la sortie.
        if (rect.Width != outW || rect.Height != outH)
        {
            dstY.Fill(BlackY);
            dstUv.Fill(BlackUv);
        }

        if (rect.Width == width && rect.Height == height)
        {
            for (int y = 0; y < height; y++)
            {
                srcY.Slice(y * width, width).CopyTo(dstY.Slice(((rect.Y + y) * outW) + rect.X, width));
            }

            for (int y = 0; y < height / 2; y++)
            {
                srcUv.Slice(y * width, width).CopyTo(dstUv.Slice((((rect.Y / 2) + y) * outW) + rect.X, width));
            }

            return;
        }

        // Plus proche voisin : luminance par pixel, chrominance par paire (U,V).
        for (int y = 0; y < rect.Height; y++)
        {
            int sy = (int)((long)y * height / rect.Height);
            ReadOnlySpan<byte> srcRow = srcY.Slice(sy * width, width);
            Span<byte> dstRow = dstY.Slice(((rect.Y + y) * outW) + rect.X, rect.Width);
            for (int x = 0; x < rect.Width; x++)
            {
                dstRow[x] = srcRow[(int)((long)x * width / rect.Width)];
            }
        }

        int chromaW = rect.Width / 2;
        int srcChromaW = width / 2;
        for (int y = 0; y < rect.Height / 2; y++)
        {
            int sy = (int)((long)y * (height / 2) / (rect.Height / 2));
            ReadOnlySpan<byte> srcRow = srcUv.Slice(sy * width, width);
            Span<byte> dstRow = dstUv.Slice((((rect.Y / 2) + y) * outW) + rect.X, rect.Width);
            for (int x = 0; x < chromaW; x++)
            {
                int sx = (int)((long)x * srcChromaW / chromaW) * 2;
                dstRow[2 * x] = srcRow[sx];
                dstRow[(2 * x) + 1] = srcRow[sx + 1];
            }
        }
    }
}
