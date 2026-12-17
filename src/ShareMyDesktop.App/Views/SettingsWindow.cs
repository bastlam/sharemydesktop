using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ShareMyDesktop.App.Resources;
using ShareMyDesktop.App.Tray;
using ShareMyDesktop.Core.Logging;

namespace ShareMyDesktop.App.Views;

// Réglages : raccourci d'arrêt, image choisie, dossier des journaux. Entièrement accessible au clavier.
// Ce sont des préférences : aucun bouton ne change ce qui est diffusé (le menu s'en charge).
public sealed class SettingsWindow : Window
{
    private readonly AppServices _services;
    private readonly TrayIconController _tray;
    private readonly TextBox _hotkey = new() { Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBlock _image = new() { Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap };

    public SettingsWindow(AppServices services, TrayIconController tray)
    {
        _services = services;
        _tray = tray;
        Title = "ShareMyDesktop — Réglages";
        Icon = AppIconArt.WindowIcon;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var panel = new StackPanel { Margin = new Thickness(14) };
        var hotkeyLabel = new Label { Content = "_Raccourci « Arrêter » (exemple : Ctrl+Alt+Maj+S) :", Target = _hotkey, Padding = new Thickness(0) };
        panel.Children.Add(hotkeyLabel);
        _hotkey.Text = Strings.HotkeyDisplay(services.Settings.Hotkey);
        panel.Children.Add(_hotkey);
        var applyHotkey = new Button { Content = "_Appliquer le raccourci", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), IsDefault = true };
        applyHotkey.Click += (_, _) => ApplyHotkey();
        panel.Children.Add(applyHotkey);

        panel.Children.Add(new Separator { Margin = new Thickness(0, 12, 0, 8) });
        panel.Children.Add(new TextBlock { Text = "Image choisie :" });
        panel.Children.Add(_image);
        var imageButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var choose = new Button { Content = "_Choisir…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
        choose.Click += (_, _) =>
        {
            _tray.ChooseImage(broadcast: false, onDone: RefreshImage);
        };
        var reset = new Button { Content = "Revenir à l'image _neutre", Padding = new Thickness(10, 3, 10, 3) };
        reset.Click += (_, _) =>
        {
            _services.UpdateSettings(s => s with { ChosenImagePath = null });
            RefreshImage();
        };
        imageButtons.Children.Add(choose);
        imageButtons.Children.Add(reset);
        panel.Children.Add(imageButtons);

        panel.Children.Add(new Separator { Margin = new Thickness(0, 12, 0, 8) });
        var logs = new Button { Content = "Ouvrir le dossier des _journaux", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3) };
        logs.Click += (_, _) =>
        {
            Directory.CreateDirectory(AppPaths.Logs);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.Logs}\"") { UseShellExecute = true });
        };
        panel.Children.Add(logs);

        var taskbar = new Button { Content = Strings.TaskbarSettingsLink, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 8, 0, 0) };
        taskbar.Click += (_, _) => TaskbarSettings.Open(_services.Log);
        panel.Children.Add(taskbar);

        var close = new Button { Content = "_Fermer", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 14, 0, 0), IsCancel = true };
        close.Click += (_, _) => Close();
        panel.Children.Add(close);
        Content = panel;
        RefreshImage();
        Loaded += (_, _) => _hotkey.Focus();
    }

    private void RefreshImage() =>
        _image.Text = _services.Settings.ChosenImagePath is { } p ? Path.GetFileName(p) : "aucune (image neutre)";

    private void ApplyHotkey()
    {
        string text = _hotkey.Text.Trim();
        if (_tray.RegisterHotkey(text, showError: false))
        {
            _services.UpdateSettings(s => s with { Hotkey = text });
            MessageBox.Show(this, $"Raccourci « {Strings.HotkeyDisplay(text)} » enregistré.", Strings.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string message = Core.Platform.Hotkey.TryParse(text, out _)
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.HotkeyTaken, text)
            : Strings.HotkeyInvalid;
        MessageBox.Show(this, message, Strings.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);

        // On remet l'ancien raccourci pour ne jamais rester sans arrêt d'urgence.
        _tray.RegisterHotkey(_services.Settings.Hotkey, showError: true);
    }
}
