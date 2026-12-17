using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Sources;

// Génère assets/neutral.png, assets/neutral_nv12.bin, assets/unavailable.png et assets/unavailable_nv12.bin.
// La conversion NV12 est celle de l'application (même code), pour que le filtre et l'application
// servent exactement la même image neutre. À relancer chaque fois que le dessin change.
string assets = args.Length > 0 ? args[0] : FindAssets();
Directory.CreateDirectory(assets);

Generate(assets, "neutral", Color.FromArgb(24, 28, 36), "ShareMyDesktop", "diffusion en pause");
Generate(assets, "unavailable", Color.FromArgb(48, 24, 24), "ShareMyDesktop", "source indisponible");
Console.WriteLine($"Static frames written to {assets}");
return 0;

static void Generate(string assets, string name, Color background, string title, string subtitle)
{
    const int w = FrameRingLayout.Width;
    const int h = FrameRingLayout.Height;
    using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using (Graphics g = Graphics.FromImage(bitmap))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(background);

        // Logo : un écran stylisé.
        using var pen = new Pen(Color.FromArgb(220, 220, 230), 8);
        g.DrawRectangle(pen, (w / 2) - 90, 170, 180, 110);
        g.DrawLine(pen, w / 2, 280, w / 2, 310);
        g.DrawLine(pen, (w / 2) - 50, 314, (w / 2) + 50, 314);

        using var format = new StringFormat { Alignment = StringAlignment.Center };
        using var titleFont = new Font("Segoe UI Semibold", 54, FontStyle.Regular, GraphicsUnit.Pixel);
        using var subFont = new Font("Segoe UI", 36, FontStyle.Regular, GraphicsUnit.Pixel);
        using var titleBrush = new SolidBrush(Color.FromArgb(235, 235, 240));
        using var subBrush = new SolidBrush(Color.FromArgb(170, 175, 190));
        g.DrawString(title, titleFont, titleBrush, new RectangleF(0, 360, w, 80), format);
        g.DrawString(subtitle, subFont, subBrush, new RectangleF(0, 450, w, 60), format);
    }

    bitmap.Save(Path.Combine(assets, name + ".png"), ImageFormat.Png);

    BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    var bgra = new byte[w * h * 4];
    try
    {
        for (int y = 0; y < h; y++)
        {
            Marshal.Copy(data.Scan0 + (y * data.Stride), bgra, y * w * 4, w * 4);
        }
    }
    finally
    {
        bitmap.UnlockBits(data);
    }

    File.WriteAllBytes(Path.Combine(assets, name + "_nv12.bin"), ImageLoader.ToNv12(bgra, w, h));
}

static string FindAssets()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "assets")))
    {
        dir = dir.Parent;
    }

    return dir is null ? "assets" : Path.Combine(dir.FullName, "assets");
}
