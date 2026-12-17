using System.IO;
using System.Windows.Media.Imaging;
using ShareMyDesktop.App.Resources;

// Génère assets/icons/app.ico : une image PNG par taille (format ICO de Windows Vista et plus).
// Usage : dotnet run --project tools/IconGen [-- <dossier assets/icons>]
//         dotnet run --project tools/IconGen -- --sheet <fichier.png> : planche de contrôle
//         (petites tailles agrandies, variantes d'état de la zone de notification).
internal static class Program
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--sheet")
        {
            File.WriteAllBytes(args[1], EncodePng(RenderSheet()));
            Console.WriteLine($"Written {args[1]}.");
            return 0;
        }

        string outDir = args.Length > 0 ? args[0] : Path.Combine(FindRepoRoot(), "assets", "icons");
        Directory.CreateDirectory(outDir);

        var images = Sizes.Select(size => (size, png: EncodePng(AppIconArt.Render(size)))).ToList();
        string icoPath = Path.Combine(outDir, "app.ico");
        WriteIco(icoPath, images);
        File.WriteAllBytes(Path.Combine(outDir, "app-256.png"), images[^1].png);
        Console.WriteLine($"Written {icoPath} ({images.Count} sizes).");
        return 0;
    }

    // Ligne 1 : 16, 24, 32, 48 px agrandis ×4 (pixels visibles). Ligne 2 : états à 32 px ×4.
    private static RenderTargetBitmap RenderSheet()
    {
        var states = new (System.Windows.Media.Color Top, System.Windows.Media.Color Bottom, System.Windows.Media.Color? Badge)[]
        {
            (AppIconArt.DefaultTop, AppIconArt.DefaultBottom, null),
            (AppIconArt.DefaultTop, AppIconArt.DefaultBottom, System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44)),
            (AppIconArt.DefaultTop, AppIconArt.DefaultBottom, System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B)),
            (AppIconArt.DefaultTop, AppIconArt.DefaultBottom, System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E)),
        };
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(32, 32, 32)), null, new System.Windows.Rect(0, 0, 1000, 300));
            double x = 10;
            foreach (int size in new[] { 16, 24, 32, 48 })
            {
                dc.DrawImage(AppIconArt.Render(size), new System.Windows.Rect(x, 10, size * 4, size * 4));
                x += (size * 4) + 20;
            }

            x = 10;
            foreach (var st in states)
            {
                dc.DrawImage(AppIconArt.Render(32, st.Top, st.Bottom, st.Badge), new System.Windows.Rect(x, 215, 32, 32));
                dc.DrawImage(AppIconArt.Render(16, st.Top, st.Bottom, st.Badge), new System.Windows.Rect(x + 40, 223, 16, 16));
                x += 80;
            }
        }

        System.Windows.Media.RenderOptions.SetBitmapScalingMode(visual, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
        var bmp = new RenderTargetBitmap(1000, 300, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(visual);
        return bmp;
    }

    private static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // En-tête ICONDIR, une entrée ICONDIRENTRY par taille, puis les PNG.
    private static void WriteIco(string path, List<(int Size, byte[] Png)> images)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)images.Count);
        int offset = 6 + (16 * images.Count);
        foreach ((int size, byte[] png) in images)
        {
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(png.Length);
            writer.Write(offset);
            offset += png.Length;
        }

        foreach ((_, byte[] png) in images)
        {
            writer.Write(png);
        }
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "ShareMyDesktop.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? Directory.GetCurrentDirectory();
    }
}
