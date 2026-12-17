using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShareMyDesktop.App.Resources;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.App.Views;

// Aperçu : ce que voient les autres, lu dans l'anneau et converti en BGRA à demi-résolution
// (640×360). Vérifié à chaque image affichée par WPF (CompositionTarget.Rendering), mis à jour
// seulement quand une nouvelle image a été publiée : l'aperçu suit les 24 i/s de la caméra.
// Toujours au premier plan en option.
public sealed class PreviewWindow : Window
{
    private const int W = FrameRingLayout.Width / 2;
    private const int H = FrameRingLayout.Height / 2;

    private readonly AppServices _services;
    private readonly WriteableBitmap _bitmap = new(W, H, 96, 96, PixelFormats.Bgra32, null);
    private readonly byte[] _nv12 = new byte[FrameRingLayout.FrameSize];
    private readonly byte[] _bgra = new byte[W * H * 4];
    private readonly TextBlock _caption = new() { Margin = new Thickness(6, 2, 6, 2) };
    private ulong _lastSequence;
    private ContentKind? _lastKind;

    public PreviewWindow(AppServices services)
    {
        _services = services;
        Title = "ShareMyDesktop — Aperçu";
        Icon = AppIconArt.WindowIcon;
        Width = 660;
        Height = 440;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var topmost = new CheckBox { Content = "Toujours au premier plan", Margin = new Thickness(6, 2, 6, 2) };
        topmost.Checked += (_, _) => Topmost = true;
        topmost.Unchecked += (_, _) => Topmost = false;

        var bar = new DockPanel();
        DockPanel.SetDock(topmost, Dock.Right);
        bar.Children.Add(topmost);
        bar.Children.Add(_caption);

        var root = new DockPanel { Background = Brushes.Black };
        DockPanel.SetDock(bar, Dock.Bottom);
        bar.Background = SystemColors.ControlBrush;
        root.Children.Add(bar);
        root.Children.Add(new Image { Source = _bitmap, Stretch = Stretch.Uniform });
        Content = root;

        Loaded += (_, _) =>
        {
            Refresh();
            CompositionTarget.Rendering += OnRendering;
        };
        Closed += (_, _) => CompositionTarget.Rendering -= OnRendering;
    }

    // Fenêtre réduite : rien à dessiner.
    private void OnRendering(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        // Pas de nouvelle image publiée : rien à copier ni à convertir.
        if (_services.Broadcaster.Inspector.LatestSequence == _lastSequence)
        {
            return;
        }

        FrameReadResult result = _services.Broadcaster.Inspector.TryReadLatest(_nv12);
        if (!result.Success)
        {
            return;
        }

        _lastSequence = result.Sequence;
        Nv12Converter.ToBgraHalf(_nv12, _bgra);
        _bitmap.WritePixels(new Int32Rect(0, 0, W, H), _bgra, W * 4, 0);
        if (_lastKind != result.Kind)
        {
            _lastKind = result.Kind;
            _caption.Text = $"Les autres voient : {Strings.ContentLabel(result.Kind)}";
        }
    }
}
