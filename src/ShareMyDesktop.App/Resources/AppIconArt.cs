using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ShareMyDesktop.App.Resources;

// Dessin vectoriel de l'icône ShareMyDesktop (grille de 256 unités) : tuile arrondie en dégradé,
// écran blanc dont le centre porte l'objectif d'une caméra (« l'écran devient une caméra »).
// Partagé avec tools/IconGen, qui en tire assets/icons/app.ico. Les couleurs de la tuile
// changent avec l'état dans la zone de notification.
public static class AppIconArt
{
    // Tuile par défaut : bleu → violet.
    public static readonly Color DefaultTop = Color.FromRgb(0x3B, 0x82, 0xF6);
    public static readonly Color DefaultBottom = Color.FromRgb(0x7C, 0x3A, 0xED);

    // Icône des fenêtres : app.ico embarqué (Windows choisit la taille adaptée).
    public static ImageSource WindowIcon { get; } = LoadWindowIcon();

    private static ImageSource LoadWindowIcon()
    {
        try
        {
            BitmapFrame frame = BitmapFrame.Create(new Uri("pack://application:,,,/Resources/app.ico", UriKind.Absolute));
            frame.Freeze();
            return frame;
        }
        catch (Exception ex) when (ex is System.IO.IOException or InvalidOperationException or NotSupportedException)
        {
            // Outil IconGen (sans la ressource) : image vectorielle.
            return CreateImage();
        }
    }

    public static DrawingGroup CreateDrawing(Color top, Color bottom, Color? badge = null)
    {
        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            // Cadre transparent : fixe la boîte englobante à 256×256.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 256, 256));

            var tile = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(1, 1));
            dc.DrawRoundedRectangle(tile, null, new Rect(8, 8, 240, 240), 56, 56);

            // Reflet discret en haut de la tuile.
            var gloss = new LinearGradientBrush(Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), new Point(0, 0), new Point(0, 1));
            dc.DrawRoundedRectangle(gloss, null, new Rect(8, 8, 240, 120), 56, 56);

            // Écran : dalle blanche, pied et socle.
            Brush white = Brushes.White;
            dc.DrawRoundedRectangle(white, null, new Rect(44, 56, 168, 112), 16, 16);
            dc.DrawRectangle(white, null, new Rect(116, 166, 24, 22));
            dc.DrawRoundedRectangle(white, null, new Rect(80, 184, 96, 16), 8, 8);

            // Objectif au centre de l'écran : anneau couleur de tuile, pupille, reflet.
            var lens = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(1, 1));
            dc.DrawEllipse(lens, null, new Point(128, 112), 38, 38);
            dc.DrawEllipse(white, null, new Point(128, 112), 22, 22);
            dc.DrawEllipse(lens, null, new Point(128, 112), 13, 13);
            dc.DrawEllipse(white, null, new Point(122, 106), 4.5, 4.5);

            // Pastille d'état (zone de notification) : coin haut droit, liseré blanc.
            if (badge is { } color)
            {
                dc.DrawEllipse(new SolidColorBrush(color), new Pen(white, 14), new Point(204, 52), 40, 40);
            }
        }

        group.Freeze();
        return group;
    }

    // Image vectorielle (icône des fenêtres, nette à toutes les échelles).
    public static DrawingImage CreateImage(Color? top = null, Color? bottom = null, Color? badge = null)
    {
        var image = new DrawingImage(CreateDrawing(top ?? DefaultTop, bottom ?? DefaultBottom, badge));
        image.Freeze();
        return image;
    }

    // Rendu en pixels (zone de notification, fichier .ico).
    public static BitmapSource Render(int size, Color? top = null, Color? bottom = null, Color? badge = null)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            dc.DrawDrawing(CreateDrawing(top ?? DefaultTop, bottom ?? DefaultBottom, badge));
        }

        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
