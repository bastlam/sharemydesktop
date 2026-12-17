using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Pipeline;

// Conversion BGRA → NV12 (BT.709, plage limitée), chroma moyennée sur 2×2.
// La source est lue ligne par ligne selon son pas (RowPitch), jamais en supposant largeur × 4.
public static unsafe class Nv12Converter
{
    // Coefficients BT.709 plage limitée, en virgule fixe sur 8 bits.
    // Y  = 16  + ( 47 R + 157 G +  16 B) / 256
    // Cb = 128 + (-26 R -  86 G + 112 B) / 256
    // Cr = 128 + (112 R - 102 G -  10 B) / 256
    private const int YR = 47, YG = 157, YB = 16;
    private const int UR = -26, UG = -86, UB = 112;
    private const int VR = 112, VG = -102, VB = -10;

    // Convertit une image BGRA de width × height (dimensions paires) en NV12 dans destination.
    public static void Convert(byte* bgra, int rowPitch, int width, int height, Span<byte> destination)
    {
        if ((width & 1) != 0 || (height & 1) != 0)
        {
            throw new ArgumentException("Width and height must be even.");
        }

        if (rowPitch < width * 4)
        {
            throw new ArgumentException("Row pitch smaller than width * 4.", nameof(rowPitch));
        }

        int lumaSize = width * height;
        if (destination.Length < lumaSize * 3 / 2)
        {
            throw new ArgumentException("Destination too small.", nameof(destination));
        }

        fixed (byte* dst = destination)
        {
            byte* uvPlane = dst + lumaSize;
            for (int y = 0; y < height; y += 2)
            {
                byte* row0 = bgra + (long)y * rowPitch;
                byte* row1 = row0 + rowPitch;
                byte* y0 = dst + (long)y * width;
                byte* y1 = y0 + width;
                byte* uv = uvPlane + (long)(y / 2) * width;

                for (int x = 0; x < width; x += 2)
                {
                    byte* p00 = row0 + x * 4;
                    byte* p01 = p00 + 4;
                    byte* p10 = row1 + x * 4;
                    byte* p11 = p10 + 4;

                    y0[x] = Luma(p00);
                    y0[x + 1] = Luma(p01);
                    y1[x] = Luma(p10);
                    y1[x + 1] = Luma(p11);

                    // Moyenne des 4 pixels pour la chroma.
                    int b = (p00[0] + p01[0] + p10[0] + p11[0] + 2) >> 2;
                    int g = (p00[1] + p01[1] + p10[1] + p11[1] + 2) >> 2;
                    int r = (p00[2] + p01[2] + p10[2] + p11[2] + 2) >> 2;
                    uv[x] = ClampByte(128 + ((UR * r + UG * g + UB * b + 128) >> 8));
                    uv[x + 1] = ClampByte(128 + ((VR * r + VG * g + VB * b + 128) >> 8));
                }
            }
        }
    }

    // Variante pour un tableau BGRA managé.
    public static void Convert(ReadOnlySpan<byte> bgra, int rowPitch, int width, int height, Span<byte> destination)
    {
        if (bgra.Length < (long)rowPitch * (height - 1) + width * 4)
        {
            throw new ArgumentException("Source buffer too small.", nameof(bgra));
        }

        fixed (byte* src = bgra)
        {
            Convert(src, rowPitch, width, height, destination);
        }
    }

    // Conversion inverse NV12 1280×720 → BGRA 640×360 (aperçu à demi-résolution).
    public static void ToBgraHalf(ReadOnlySpan<byte> nv12, Span<byte> bgra)
    {
        const int w = FrameRingLayout.Width;
        const int h = FrameRingLayout.Height;
        const int ow = w / 2;
        const int oh = h / 2;
        if (nv12.Length < FrameRingLayout.FrameSize || bgra.Length < ow * oh * 4)
        {
            throw new ArgumentException("Buffer too small.");
        }

        ReadOnlySpan<byte> uvPlane = nv12[FrameRingLayout.LumaSize..];
        for (int oy = 0; oy < oh; oy++)
        {
            int yRow = oy * 2 * w;
            int uvRow = oy * w;
            int outRow = oy * ow * 4;
            for (int ox = 0; ox < ow; ox++)
            {
                int luma = nv12[yRow + ox * 2] - 16;
                int cb = uvPlane[uvRow + ox * 2] - 128;
                int cr = uvPlane[uvRow + ox * 2 + 1] - 128;

                // Inverse BT.709 plage limitée (coefficients × 256).
                int c = 298 * luma;
                int o = outRow + ox * 4;
                bgra[o] = ClampByte((c + 541 * cb + 128) >> 8);
                bgra[o + 1] = ClampByte((c - 55 * cb - 136 * cr + 128) >> 8);
                bgra[o + 2] = ClampByte((c + 459 * cr + 128) >> 8);
                bgra[o + 3] = 255;
            }
        }
    }

    // Remplit une image NV12 d'une couleur unie (utile pour les images de repli).
    public static void Fill(Span<byte> nv12, byte r, byte g, byte b)
    {
        byte luma = ClampByte(16 + ((YR * r + YG * g + YB * b + 128) >> 8));
        byte cb = ClampByte(128 + ((UR * r + UG * g + UB * b + 128) >> 8));
        byte cr = ClampByte(128 + ((VR * r + VG * g + VB * b + 128) >> 8));
        nv12[..FrameRingLayout.LumaSize].Fill(luma);
        Span<byte> uv = nv12.Slice(FrameRingLayout.LumaSize, FrameRingLayout.LumaSize / 2);
        for (int i = 0; i < uv.Length; i += 2)
        {
            uv[i] = cb;
            uv[i + 1] = cr;
        }
    }

    private static byte Luma(byte* p) => ClampByte(16 + ((YR * p[2] + YG * p[1] + YB * p[0] + 128) >> 8));

    private static byte ClampByte(int value) => (byte)Math.Clamp(value, 0, 255);
}
