using System.Windows;
using System.Windows.Controls;
using ShareMyDesktop.App.Resources;
using ShareMyDesktop.Core.Platform;

namespace ShareMyDesktop.App.Views;

// Conseil d'usage affiché quand l'écran commence à être diffusé. Fenêtre non modale qui ne
// prend pas le focus (l'utilisateur est en réunion), placée si possible sur un autre moniteur
// que celui diffusé, pour ne pas apparaître dans le flux.
public sealed class ScreenTipWindow : Window
{
    private readonly CheckBox? _dontShowAgain;

    public ScreenTipWindow(string text, bool allowDontShowAgain, MonitorInfo? broadcastMonitor, IReadOnlyList<MonitorInfo> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        Title = Strings.TipScreenTitle;
        Icon = AppIconArt.WindowIcon;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        if (allowDontShowAgain)
        {
            _dontShowAgain = new CheckBox { Content = Strings.TipDontShowAgain, Margin = new Thickness(0, 0, 0, 12) };
            panel.Children.Add(_dontShowAgain);
        }

        var ok = new Button { Content = Strings.TipOk, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 3, 14, 3), IsDefault = true, IsCancel = true };
        ok.Click += (_, _) => Close();
        panel.Children.Add(ok);
        Content = panel;

        // Moniteur d'affichage : un autre que celui diffusé s'il existe.
        MonitorInfo? target = monitors.FirstOrDefault(m => broadcastMonitor is null || !string.Equals(m.DeviceName, broadcastMonitor.DeviceName, StringComparison.OrdinalIgnoreCase))
            ?? broadcastMonitor;
        Loaded += (_, _) => PlaceOn(target);
    }

    public bool DontShowAgain => _dontShowAgain?.IsChecked == true;

    // Coin inférieur droit du moniteur choisi (coordonnées physiques converties en unités WPF).
    private void PlaceOn(MonitorInfo? monitor)
    {
        if (monitor is null)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        PresentationSource? source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
        const double margin = 24;
        Left = ((monitor.Left + monitor.Width) * scaleX) - ActualWidth - margin;
        Top = ((monitor.Top + monitor.Height) * scaleY) - ActualHeight - (margin * 3);
    }
}
