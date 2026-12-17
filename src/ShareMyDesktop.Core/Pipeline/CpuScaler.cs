using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Pipeline;

// Mise à l'échelle BGRA sur le processeur, avec bandes noires, vers 1280×720.
// Utilisée pour l'image fixe (une seule fois) et pour la webcam (petites images).
// L'écran passe par GpuScaler.
public static unsafe class CpuScaler
{
    public const int OutputPitch = FrameRingLayout.Width * 4;
    public const int OutputSize = OutputPitch * FrameRingLayout.Height;

    // Réduit ou agrandit la source dans le rectangle de LetterboxCalculator ; le reste est noir.
    // Filtre bilinéaire, avec moyenne de boîte quand la réduction dépasse 2×.
    public static void ScaleLetterbox(byte* source, int sourceWidth, int sourceHeight, int sourcePitch, Span<byte> destination)
    {
        if (destination.Length < OutputSize)
        {
            throw new ArgumentException("Destination too small.", nameof(destination));
        }

        PixelRect rect = LetterboxCalculator.Compute(sourceWidth, sourceHeight);
        destination[..OutputSize].Clear();
        double scaleX = (double)sourceWidth / rect.Width;
        double scaleY = (double)sourceHeight / rect.Height;
        int boxX = Math.Max(1, (int)scaleX);
        int boxY = Math.Max(1, (int)scaleY);

        fixed (byte* dst = destination)
        {
            for (int dy = 0; dy < rect.Height; dy++)
            {
                byte* outRow = dst + (long)(rect.Y + dy) * OutputPitch + rect.X * 4;
                double sy = ((dy + 0.5) * scaleY) - 0.5;
                for (int dx = 0; dx < rect.Width; dx++)
                {
                    double sx = ((dx + 0.5) * scaleX) - 0.5;
                    byte* o = outRow + dx * 4;
                    if (boxX > 2 || boxY > 2)
                    {
                        Box(source, sourceWidth, sourceHeight, sourcePitch, (int)sx - (boxX / 2), (int)sy - (boxY / 2), boxX, boxY, o);
                    }
                    else
                    {
                        Bilinear(source, sourceWidth, sourceHeight, sourcePitch, sx, sy, o);
                    }
                }
            }
        }
    }

    private static void Bilinear(byte* src, int w, int h, int pitch, double sx, double sy, byte* o)
    {
        int x0 = Math.Clamp((int)Math.Floor(sx), 0, w - 1);
        int y0 = Math.Clamp((int)Math.Floor(sy), 0, h - 1);
        int x1 = Math.Min(x0 + 1, w - 1);
        int y1 = Math.Min(y0 + 1, h - 1);
        double fx = Math.Clamp(sx - x0, 0, 1);
        double fy = Math.Clamp(sy - y0, 0, 1);
        byte* p00 = src + (long)y0 * pitch + x0 * 4;
        byte* p01 = src + (long)y0 * pitch + x1 * 4;
        byte* p10 = src + (long)y1 * pitch + x0 * 4;
        byte* p11 = src + (long)y1 * pitch + x1 * 4;
        for (int c = 0; c < 3; c++)
        {
            double top = p00[c] + ((p01[c] - p00[c]) * fx);
            double bottom = p10[c] + ((p11[c] - p10[c]) * fx);
            o[c] = (byte)Math.Clamp((int)(top + ((bottom - top) * fy) + 0.5), 0, 255);
        }

        o[3] = 255;
    }

    private static void Box(byte* src, int w, int h, int pitch, int x, int y, int bw, int bh, byte* o)
    {
        int b = 0, g = 0, r = 0, n = 0;
        for (int j = 0; j < bh; j++)
        {
            int yy = Math.Clamp(y + j, 0, h - 1);
            byte* row = src + (long)yy * pitch;
            for (int i = 0; i < bw; i++)
            {
                byte* p = row + (Math.Clamp(x + i, 0, w - 1) * 4);
                b += p[0];
                g += p[1];
                r += p[2];
                n++;
            }
        }

        o[0] = (byte)(b / n);
        o[1] = (byte)(g / n);
        o[2] = (byte)(r / n);
        o[3] = 255;
    }
}
