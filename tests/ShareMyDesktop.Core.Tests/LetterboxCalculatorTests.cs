using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Pipeline;

namespace ShareMyDesktop.Core.Tests;

public class LetterboxCalculatorTests
{
    [Theory]
    [InlineData(1920, 1080, 0, 0, 1280, 720)]     // 16:9 : plein cadre
    [InlineData(3840, 2160, 0, 0, 1280, 720)]     // 4K
    [InlineData(1920, 1200, 64, 0, 1152, 720)]    // 16:10 : bandes à gauche et à droite
    [InlineData(2560, 1080, 0, 90, 1280, 540)]    // 21:9 : bandes en haut et en bas
    [InlineData(5120, 1440, 0, 180, 1280, 360)]   // 32:9
    [InlineData(1024, 768, 160, 0, 960, 720)]     // 4:3
    [InlineData(1080, 1920, 438, 0, 404, 720)]    // portrait
    public void Keeps_aspect_ratio_without_cropping(int sw, int sh, int x, int y, int w, int h)
    {
        PixelRect r = LetterboxCalculator.Compute(sw, sh);
        Assert.Equal(new PixelRect(x, y, w, h), r);
        Assert.True(r.X >= 0 && r.Y >= 0 && r.Right <= 1280 && r.Bottom <= 720);
        Assert.True(r.Width % 2 == 0 && r.Height % 2 == 0);
    }

    [Fact]
    public void Never_crops_any_ratio()
    {
        for (int w = 640; w <= 8000; w += 377)
        {
            for (int h = 480; h <= 8000; h += 411)
            {
                PixelRect r = LetterboxCalculator.Compute(w, h);
                Assert.True(r.Right <= 1280 && r.Bottom <= 720);
                // Une des deux dimensions remplit la sortie (à l'arrondi pair près).
                Assert.True(r.Width >= 1278 || r.Height >= 718, $"{w}x{h} -> {r}");
                double sourceRatio = (double)w / h;
                double outRatio = (double)r.Width / r.Height;
                Assert.InRange(outRatio / sourceRatio, 0.97, 1.03);
            }
        }
    }

    [Fact]
    public void Rejects_empty_source() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => LetterboxCalculator.Compute(0, 10));
}

// Mise en place d'une image NV12 webcam dans la sortie 1280×720.
public sealed class Nv12LetterboxTests
{
    private const int OutW = FrameRingLayout.Width;
    private const int OutH = FrameRingLayout.Height;

    private static byte[] Solid(int w, int h, byte y, byte u, byte v)
    {
        var nv12 = new byte[w * h * 3 / 2];
        nv12.AsSpan(0, w * h).Fill(y);
        for (int i = w * h; i < nv12.Length; i += 2)
        {
            nv12[i] = u;
            nv12[i + 1] = v;
        }

        return nv12;
    }

    [Fact]
    public void Same_size_is_copied_without_bars()
    {
        byte[] src = Solid(OutW, OutH, 200, 90, 60);
        var dst = new byte[FrameRingLayout.FrameSize];
        Nv12Letterbox.Compose(src, OutW, OutH, dst);
        Assert.Equal(src, dst);
    }

    [Fact]
    public void Four_by_three_at_target_size_is_centered_with_black_bars()
    {
        // 960×720 : rectangle de destination exact d'une source 4:3 (copie directe).
        byte[] src = Solid(960, 720, 200, 90, 60);
        var dst = new byte[FrameRingLayout.FrameSize];
        Nv12Letterbox.Compose(src, 960, 720, dst);

        Assert.Equal(16, dst[(360 * OutW) + 10]);           // bande gauche
        Assert.Equal(200, dst[(360 * OutW) + 640]);         // centre
        Assert.Equal(16, dst[(360 * OutW) + 1270]);         // bande droite
        int uv = OutW * OutH;
        Assert.Equal(128, dst[uv + (180 * OutW) + 10]);
        Assert.Equal(90, dst[uv + (180 * OutW) + 640]);
        Assert.Equal(60, dst[uv + (180 * OutW) + 641]);
    }

    [Fact]
    public void Other_size_is_scaled_into_the_letterbox()
    {
        // 640×480 (non redimensionnée par Windows) : repli au plus proche voisin vers 960×720.
        byte[] src = Solid(640, 480, 120, 100, 150);
        var dst = new byte[FrameRingLayout.FrameSize];
        Nv12Letterbox.Compose(src, 640, 480, dst);

        Assert.Equal(16, dst[100 * OutW]);
        Assert.Equal(120, dst[(100 * OutW) + 160]);
        Assert.Equal(120, dst[(719 * OutW) + 1119]);
        Assert.Equal(16, dst[(719 * OutW) + 1120]);
        int uv = OutW * OutH;
        Assert.Equal(100, dst[uv + (359 * OutW) + 1118]);
        Assert.Equal(150, dst[uv + (359 * OutW) + 1119]);
    }
}
