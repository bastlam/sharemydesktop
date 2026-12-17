using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShareMyDesktop.App.Resources;

namespace ShareMyDesktop.App.Tray;

// Icônes de la zone de notification : rendu vectoriel (AppIconArt) en 16, 24 et 32 pixels,
// empaqueté en icône Windows en mémoire (H.NotifyIcon n'accepte pas une image rendue en WPF).
// Windows choisit la taille selon l'échelle d'affichage. Les octets de l'icône sont gardés en
// cache par état, mais chaque appel rend une icône neuve : TaskbarIcon libère l'icône précédente
// quand on la remplace, une icône réutilisée serait déjà libérée.
public static class TrayIconFactory
{
    private static readonly int[] Sizes = [16, 24, 32];
    private static readonly Dictionary<(Color, Color, Color?), byte[]> Cache = [];

    // Icône neuve, à confier à TaskbarIcon (qui la libérera).
    public static System.Drawing.Icon Get(Color top, Color bottom, Color? badge)
    {
        if (!Cache.TryGetValue((top, bottom, badge), out byte[]? ico))
        {
            ico = CreateIco(top, bottom, badge);
            Cache[(top, bottom, badge)] = ico;
        }

        using var stream = new MemoryStream(ico, writable: false);
        return new System.Drawing.Icon(stream);
    }

    private static byte[] CreateIco(Color top, Color bottom, Color? badge)
    {
        var pngs = Sizes.Select(size => (size, png: EncodePng(AppIconArt.Render(size, top, bottom, badge)))).ToList();
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            // ICONDIR, puis une entrée par taille, puis les PNG.
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)pngs.Count);
            int offset = 6 + (16 * pngs.Count);
            foreach ((int size, byte[] png) in pngs)
            {
                writer.Write((byte)size);
                writer.Write((byte)size);
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(png.Length);
                writer.Write(offset);
                offset += png.Length;
            }

            foreach ((_, byte[] png) in pngs)
            {
                writer.Write(png);
            }
        }

        return stream.ToArray();
    }

    private static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
