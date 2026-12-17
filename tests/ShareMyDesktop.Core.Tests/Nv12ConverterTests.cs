using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Tests;

public class Nv12ConverterTests
{
    private static byte[] Solid(int width, int height, int pitch, byte r, byte g, byte b)
    {
        var bgra = new byte[pitch * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int o = (y * pitch) + (x * 4);
                bgra[o] = b;
                bgra[o + 1] = g;
                bgra[o + 2] = r;
                bgra[o + 3] = 255;
            }
        }

        return bgra;
    }

    private static (byte Y, byte U, byte V) Convert(byte r, byte g, byte b)
    {
        var nv12 = new byte[4 * 4 * 3 / 2];
        Nv12Converter.Convert(Solid(4, 4, 16, r, g, b), 16, 4, 4, nv12);
        return (nv12[0], nv12[16], nv12[17]);
    }

    [Fact]
    public void Black_is_Y16_UV128() => Assert.Equal(((byte)16, (byte)128, (byte)128), Convert(0, 0, 0));

    [Fact]
    public void White_is_Y235_UV128() => Assert.Equal(((byte)235, (byte)128, (byte)128), Convert(255, 255, 255));

    [Theory]
    // Valeurs BT.709 plage limitée (tolérance d'un niveau pour l'arrondi).
    [InlineData(255, 0, 0, 63, 102, 240)]
    [InlineData(0, 255, 0, 173, 42, 26)]
    [InlineData(0, 0, 255, 32, 240, 118)]
    public void Primaries_follow_BT709(byte r, byte g, byte b, int y, int u, int v)
    {
        (byte Y, byte U, byte V) result = Convert(r, g, b);
        Assert.InRange(result.Y, y - 1, y + 1);
        Assert.InRange(result.U, u - 1, u + 1);
        Assert.InRange(result.V, v - 1, v + 1);
    }

    [Fact]
    public void Row_pitch_larger_than_width_is_respected()
    {
        // Lignes de 1280 pixels avec 256 octets de remplissage, rempli de rouge pour piéger une lecture fausse.
        const int w = FrameRingLayout.Width;
        const int h = FrameRingLayout.Height;
        const int pitch = (w * 4) + 256;
        byte[] bgra = Solid(w, h, pitch, 255, 255, 255);
        for (int y = 0; y < h; y++)
        {
            for (int x = w * 4; x < pitch; x++)
            {
                bgra[(y * pitch) + x] = (byte)(x % 4 == 2 ? 255 : 0);
            }
        }

        var nv12 = new byte[FrameRingLayout.FrameSize];
        Nv12Converter.Convert(bgra, pitch, w, h, nv12);
        Assert.All(nv12.AsSpan(0, FrameRingLayout.LumaSize).ToArray(), v => Assert.Equal(235, v));
        Assert.All(nv12.AsSpan(FrameRingLayout.LumaSize).ToArray(), v => Assert.Equal(128, v));
    }

    [Fact]
    public void Chroma_is_averaged_over_2x2()
    {
        // Bloc 2×2 : moitié noir, moitié blanc → chroma neutre, luma séparée.
        var bgra = new byte[2 * 2 * 4];
        bgra.AsSpan(0, 8).Fill(255);
        var nv12 = new byte[6];
        Nv12Converter.Convert(bgra, 8, 2, 2, nv12);
        Assert.Equal(235, nv12[0]);
        Assert.Equal(16, nv12[2]);
        Assert.Equal(128, nv12[4]);
        Assert.Equal(128, nv12[5]);
    }

    [Fact]
    public void Round_trip_preview_is_close()
    {
        const int w = FrameRingLayout.Width;
        const int h = FrameRingLayout.Height;
        var nv12 = new byte[FrameRingLayout.FrameSize];
        Nv12Converter.Convert(Solid(w, h, w * 4, 200, 100, 50), w * 4, w, h, nv12);
        var preview = new byte[(w / 2) * (h / 2) * 4];
        Nv12Converter.ToBgraHalf(nv12, preview);
        Assert.InRange(preview[2], 196, 204);
        Assert.InRange(preview[1], 96, 104);
        Assert.InRange(preview[0], 46, 54);
    }

    [Fact]
    public void Odd_dimensions_are_rejected() =>
        Assert.Throws<ArgumentException>(() => Nv12Converter.Convert(new byte[12], 4, 3, 1, new byte[10]));
}
