using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Win32;
using ShareMyDesktop.App.Resources;
using ShareMyDesktop.App.Views;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Sources;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.App.Tray;

// Icône de la zone de notification : son aspect suit l'état réel de la machine à états
// (pas le dernier clic). Un seul menu porte toutes les actions courantes.
public sealed class TrayIconController : IDisposable
{
    private readonly AppServices _services;
    private readonly TaskbarIcon _icon = new();
    private readonly ContextMenu _menu = new();
    private HotkeyService? _hotkey;
    private IReadOnlyList<CameraDevice> _cameras = [];
    private PreviewWindow? _preview;
    private StatusWindow? _status;
    private SettingsWindow? _settingsWindow;
    private ScreenTipWindow? _screenTip;
    private bool _screenTipShownThisLaunch;
    private bool _pinTipPending;

    public TrayIconController(AppServices services)
    {
        _services = services;
    }

    public void Initialize()
    {
        _services.Broadcaster.PreferredCameraId = _services.Settings.CameraDeviceId;
        _icon.ContextMenu = _menu;
        _icon.MenuActivation = PopupActivationMode.LeftOrRightClick;
        _menu.Opened += (_, _) => RebuildMenu();
        RebuildMenu();
        ApplyState(_services.Broadcaster.Controller.State);
        _icon.ForceCreate(enablesEfficiencyMode: false);

        _services.Broadcaster.StateChanged += OnStateChanged;
        _services.Broadcaster.UserMessage += message =>
            Application.Current.Dispatcher.BeginInvoke(() => Notify(Strings.AppName, message == "Image file could not be read." ? Strings.ImageUnreadable : message));

        _hotkey = new HotkeyService(pressedQpc => _services.Broadcaster.StopNow(pressedQpc));
        RegisterHotkey(_services.Settings.Hotkey, showError: true);
        _ = RefreshCamerasAsync();

        // Conseil d'épinglage : un clic sur la notification ouvre les paramètres de la barre des tâches.
        _icon.TrayBalloonTipClicked += (_, _) =>
        {
            if (_pinTipPending)
            {
                _pinTipPending = false;
                TaskbarSettings.Open(_services.Log);
            }
        };
        _icon.TrayBalloonTipClosed += (_, _) => _pinTipPending = false;
        if (!_services.Settings.TrayPinTipShown)
        {
            Notify(Strings.TipPinTitle, Strings.TipPin);
            _pinTipPending = true;
            _services.UpdateSettings(s => s with { TrayPinTipShown = true });
        }
    }

    // Enregistre le raccourci global d'arrêt ; renvoie faux si la combinaison est prise ou invalide.
    public bool RegisterHotkey(string text, bool showError)
    {
        if (!Hotkey.TryParse(text, out Hotkey hotkey))
        {
            if (showError)
            {
                Notify(Strings.AppName, Strings.HotkeyInvalid);
            }

            return false;
        }

        bool ok = _hotkey!.Register(hotkey);
        _services.Log.Info(ok ? $"Hotkey {hotkey.Text} registered." : $"Hotkey {hotkey.Text} already taken.");
        if (!ok && showError)
        {
            Notify(Strings.AppName, string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.HotkeyTaken, hotkey.Text));
        }

        return ok;
    }

    public void ShowMenu()
    {
        _menu.IsOpen = true;
    }

    private async Task RefreshCamerasAsync()
    {
        try
        {
            _cameras = await CameraEnumerator.GetCamerasAsync();
        }
#pragma warning disable CA1031 // L'énumération des webcams ne doit jamais faire tomber l'application.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _services.Log.Error("Camera enumeration failed", ex);
            _cameras = [];
        }
    }

    private void OnStateChanged(TransitionResult result) =>
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            ApplyState(result.Next);
            if (result.Next.Mode == BroadcastMode.Unavailable)
            {
                Notify(Strings.AppName, Strings.Reason(result.Next.Reason).ToString());
            }

            if (result.Next.IsScreenBroadcasting && !result.Previous.IsScreenBroadcasting)
            {
                ShowScreenTips();
            }
        });

    private void ApplyState(BroadcastState state)
    {
        // Tuile entièrement rouge pendant la diffusion de l'écran : visible même à 16 px.
        (Color top, Color bottom, Color? badge) = state.Mode switch
        {
            BroadcastMode.Screen when state.IsLive => (Color.FromRgb(0xEF, 0x44, 0x44), Color.FromRgb(0xB9, 0x1C, 0x1C), (Color?)null),
            BroadcastMode.Screen => (Color.FromRgb(0xFB, 0x92, 0x3C), Color.FromRgb(0xC2, 0x41, 0x0C), null),
            BroadcastMode.Camera => (Color.FromRgb(0x10, 0xB9, 0x81), Color.FromRgb(0x04, 0x78, 0x57), null),
            BroadcastMode.Image => (AppIconArt.DefaultTop, AppIconArt.DefaultBottom, null),
            BroadcastMode.Unavailable => (Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xB4, 0x53, 0x09), Color.FromRgb(0xDC, 0x26, 0x26)),
            _ => (Color.FromRgb(0x64, 0x74, 0x8B), Color.FromRgb(0x33, 0x41, 0x55), null),
        };
        _icon.Icon = TrayIconFactory.Get(top, bottom, badge);
        _icon.ToolTipText = Strings.Tooltip(state);
    }

    // Conseil d'usage : à la première diffusion de l'écran du lancement (sauf « Ne plus afficher »),
    // et à chaque diffusion quand l'écran diffusé est le seul moniteur (sans case à cocher).
    private void ShowScreenTips()
    {
        IReadOnlyList<MonitorInfo> monitors = MonitorEnumerator.GetMonitors();
        bool singleMonitor = monitors.Count == 1;
        bool firstOfLaunch = !_screenTipShownThisLaunch && !_services.Settings.FirstScreenTipShown;
        if (!singleMonitor && !firstOfLaunch)
        {
            return;
        }

        _screenTipShownThisLaunch = true;
        string text = singleMonitor
            ? Strings.TipSingleMonitor
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.TipFirstScreen, Strings.HotkeyDisplay(_services.Settings.Hotkey));
        MonitorInfo? broadcast = MonitorEnumerator.Find(_services.Broadcaster.Controller.State.MonitorId ?? string.Empty);
        _screenTip?.Close();
        var tip = new ScreenTipWindow(text, allowDontShowAgain: !singleMonitor, broadcast, monitors);
        tip.Closed += (_, _) =>
        {
            if (tip.DontShowAgain)
            {
                _services.UpdateSettings(s => s with { FirstScreenTipShown = true });
            }

            if (ReferenceEquals(_screenTip, tip))
            {
                _screenTip = null;
            }
        };
        _screenTip = tip;
        tip.Show();
    }

    private void RebuildMenu()
    {
        BroadcastState state = _services.Broadcaster.Controller.State;
        _menu.Items.Clear();

        _menu.Items.Add(BuildCameraMenu(state));

        var screen = new MenuItem { Header = Strings.MenuScreen };
        IReadOnlyList<MonitorInfo> monitors = MonitorEnumerator.GetMonitors();
        foreach (MonitorInfo monitor in monitors)
        {
            var item = new MenuItem
            {
                Header = monitor.Label,
                IsChecked = state.Mode == BroadcastMode.Screen && string.Equals(state.MonitorId, monitor.DeviceName, StringComparison.OrdinalIgnoreCase),
                FontWeight = string.Equals(_services.Settings.LastMonitorDeviceName, monitor.DeviceName, StringComparison.OrdinalIgnoreCase) ? FontWeights.SemiBold : FontWeights.Normal,
            };
            item.Click += (_, _) =>
            {
                _services.UpdateSettings(s => s with { LastMonitorDeviceName = monitor.DeviceName });
                _services.Broadcaster.SelectScreen(monitor);
            };
            screen.Items.Add(item);
        }

        if (monitors.Count == 0)
        {
            screen.Items.Add(new MenuItem { Header = Strings.NoMonitor, IsEnabled = false });
        }

        _menu.Items.Add(screen);

        var image = new MenuItem { Header = Strings.MenuImage };
        var neutral = new MenuItem { Header = Strings.MenuImageNeutral, IsChecked = state.Mode == BroadcastMode.Neutral };
        neutral.Click += (_, _) => _services.Broadcaster.SelectNeutralImage();
        image.Items.Add(neutral);
        if (_services.Settings.ChosenImagePath is { } chosen && File.Exists(chosen))
        {
            var last = new MenuItem { Header = Path.GetFileName(chosen), IsChecked = state.Mode == BroadcastMode.Image };
            last.Click += (_, _) => _ = _services.Broadcaster.SelectImageAsync(chosen);
            image.Items.Add(last);
        }

        var choose = new MenuItem { Header = Strings.MenuImageChoose };
        choose.Click += (_, _) => ChooseImage();
        image.Items.Add(choose);
        _menu.Items.Add(image);

        var stop = new MenuItem { Header = Strings.MenuStop, InputGestureText = Strings.HotkeyDisplay(_services.Settings.Hotkey), FontWeight = FontWeights.Bold };
        stop.Click += (_, _) => _services.Broadcaster.StopNow();
        _menu.Items.Add(stop);

        _menu.Items.Add(new Separator());
        AddWindowItem(Strings.MenuPreview, () => _preview = ShowWindow(_preview, () => new PreviewWindow(_services)));
        AddWindowItem(Strings.MenuStatus, () => _status = ShowWindow(_status, () => new StatusWindow(_services)));
        AddWindowItem(Strings.MenuSettings, () => _settingsWindow = ShowWindow(_settingsWindow, () => new SettingsWindow(_services, this)));
        _menu.Items.Add(new Separator());
        var quit = new MenuItem { Header = Strings.MenuQuit };
        quit.Click += (_, _) => Application.Current.Shutdown();
        _menu.Items.Add(quit);

        _ = RefreshCamerasAsync();
    }

    // « Ma caméra » : une seule webcam → entrée simple ; plusieurs → sous-menu pour choisir
    // laquelle relayer (choix retenu dans les réglages, en gras comme pour les moniteurs).
    private MenuItem BuildCameraMenu(BroadcastState state)
    {
        var camera = new MenuItem { Header = Strings.MenuCamera, IsEnabled = _cameras.Count > 0 };
        if (_cameras.Count == 0)
        {
            camera.ToolTip = Strings.NoCamera;
            ToolTipService.SetShowOnDisabled(camera, true);
            return camera;
        }

        if (_cameras.Count == 1)
        {
            camera.IsChecked = state.Mode == BroadcastMode.Camera;
            camera.Click += (_, _) => SelectCamera(_cameras[0]);
            return camera;
        }

        string? preferred = _services.Settings.CameraDeviceId;
        CameraDevice current = _cameras.FirstOrDefault(c => string.Equals(c.Id, preferred, StringComparison.OrdinalIgnoreCase)) ?? _cameras[0];
        foreach (CameraDevice device in _cameras)
        {
            bool isCurrent = ReferenceEquals(device, current);
            var item = new MenuItem
            {
                Header = device.Name,
                IsChecked = state.Mode == BroadcastMode.Camera && isCurrent,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
            };
            item.Click += (_, _) => SelectCamera(device);
            camera.Items.Add(item);
        }

        return camera;
    }

    private void SelectCamera(CameraDevice device)
    {
        _services.UpdateSettings(s => s with { CameraDeviceId = device.Id });
        _services.Broadcaster.SelectCamera(device);
    }

    // broadcast faux : depuis les réglages, l'image est seulement retenue, pas diffusée.
    // Depuis le menu de l'icône, la boîte de dialogue est ouverte une fois le menu fermé, avec
    // une fenêtre propriétaire invisible au premier plan : sans propriétaire, elle se refermait
    // aussitôt (l'application n'a pas de fenêtre active).
    public void ChooseImage(bool broadcast = true, Action? onDone = null) =>
        Application.Current.Dispatcher.BeginInvoke(
            () =>
            {
                ShowImageDialog(broadcast);
                onDone?.Invoke();
            },
            System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    private void ShowImageDialog(bool broadcast)
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.MenuImageChoose,
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Tous les fichiers|*.*",
        };
        Window? owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible);
        Window? helper = null;
        if (owner is null)
        {
            helper = new Window
            {
                Width = 0,
                Height = 0,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = true,
                Topmost = true,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
            };
            helper.Show();
            helper.Activate();
            owner = helper;
        }

        bool? result;
        try
        {
            result = dialog.ShowDialog(owner);
        }
        finally
        {
            helper?.Close();
        }

        if (result == true)
        {
            _services.UpdateSettings(s => s with { ChosenImagePath = dialog.FileName });
            if (broadcast)
            {
                _ = _services.Broadcaster.SelectImageAsync(dialog.FileName);
            }
        }
    }

    private void AddWindowItem(string header, Action open)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => open();
        _menu.Items.Add(item);
    }

    private static T ShowWindow<T>(T? existing, Func<T> create)
        where T : Window
    {
        if (existing is { IsLoaded: true })
        {
            existing.Activate();
            return existing;
        }

        T window = create();
        window.Show();
        window.Activate();
        return window;
    }

    private void Notify(string title, string message) =>
        _icon.ShowNotification(title, message, NotificationIcon.Info);

    public void Dispose()
    {
        _services.Broadcaster.StateChanged -= OnStateChanged;
        _hotkey?.Dispose();
        _preview?.Close();
        _status?.Close();
        _settingsWindow?.Close();
        _screenTip?.Close();
        _icon.Dispose();
    }
}
