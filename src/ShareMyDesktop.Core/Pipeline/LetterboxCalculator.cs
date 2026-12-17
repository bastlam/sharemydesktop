using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Pipeline;

public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;
}

// Calcule le rectangle de destination dans la sortie 1280×720 : rapport d'aspect conservé,
// image centrée, bandes noires si besoin, jamais de rognage.
public static class LetterboxCalculator
{
    public static PixelRect Compute(int sourceWidth, int sourceHeight) =>
        Compute(sourceWidth, sourceHeight, FrameRingLayout.Width, FrameRingLayout.Height);

    public static PixelRect Compute(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceWidth), "Source size must be positive.");
        }

        // Comparaison en entiers pour éviter les arrondis : la dimension limitante remplit la sortie.
        long widthLimited = (long)sourceWidth * targetHeight;
        long heightLimited = (long)sourceHeight * targetWidth;
        int width;
        int height;
        if (widthLimited >= heightLimited)
        {
            width = targetWidth;
            height = (int)Math.Min(targetHeight, (long)Math.Round((double)sourceHeight * targetWidth / sourceWidth));
        }
        else
        {
            height = targetHeight;
            width = (int)Math.Min(targetWidth, (long)Math.Round((double)sourceWidth * targetHeight / sourceHeight));
        }

        // Dimensions paires (chroma 2×2) et au moins 2 pixels.
        width = Math.Max(2, width & ~1);
        height = Math.Max(2, height & ~1);
        int x = ((targetWidth - width) / 2) & ~1;
        int y = ((targetHeight - height) / 2) & ~1;
        return new PixelRect(x, y, width, height);
    }
}
