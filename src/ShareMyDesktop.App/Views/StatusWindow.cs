using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ShareMyDesktop.App.Resources;
using ShareMyDesktop.Core;
using ShareMyDesktop.Core.Diagnostics;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Sources;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.App.Views;

// Écran « État » : source active, images par seconde réelles, nombre de lecteurs (ou « inconnu »),
// dernière erreur, version du protocole, statut de chaque filtre lecteur, enregistrement du filtre.
// Interrogé une fois par seconde. Bouton « Exporter le diagnostic ».
public sealed class StatusWindow : Window
{
    private readonly AppServices _services;
    private readonly TextBox _text = new()
    {
        IsReadOnly = true,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        BorderThickness = new Thickness(0),
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Padding = new Thickness(8),
    };

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private FilterRegistration? _filter;
    private IReadOnlyList<DirectShowCamera>? _directShowCameras;

    public StatusWindow(AppServices services)
    {
        _services = services;
        Title = "ShareMyDesktop — État";
        Icon = AppIconArt.WindowIcon;
        Width = 620;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var export = new Button { Content = "Exporter le diagnostic", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Right };
        export.Click += async (_, _) => await ExportAsync();
        var root = new DockPanel();
        DockPanel.SetDock(export, Dock.Bottom);
        root.Children.Add(export);
        root.Children.Add(_text);
        Content = root;

        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            _filter = FilterRegistrationProbe.Probe();
            _directShowCameras = ListDirectShowCamerasSafe();
            Refresh();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private void Refresh()
    {
        BroadcastStatus status = _services.Broadcaster.GetStatus();
        var sb = new StringBuilder();
        CultureInfo fr = CultureInfo.GetCultureInfo("fr-FR");
        sb.AppendLine(fr, $"Source active : {Strings.ModeLabel(status.State)}");
        sb.AppendLine(fr, $"Écran diffusé : {(status.State.IsScreenBroadcasting ? "OUI" : "non")}");
        sb.AppendLine(fr, $"Images par seconde réelles : {status.Pipeline.ActualFps:F1}");
        sb.AppendLine(fr, $"Applications qui lisent la caméra : {(status.ActiveReaders is { } n ? n.ToString(fr) : "inconnu")}");
        sb.AppendLine();

        if (status.State.Mode == BroadcastMode.Unavailable)
        {
            sb.AppendLine("Problème en cours :");
            sb.AppendLine(Strings.Reason(status.State.Reason).ToString());
        }
        else
        {
            sb.AppendLine(fr, $"Dernière erreur : {(status.LastError is { } e && Enum.TryParse(e, out UnavailableReason r) ? Strings.Reason(r).WhatHappened : "aucune")}");
        }

        sb.AppendLine();
        sb.AppendLine(fr, $"Protocole de la mémoire partagée : {status.Ring.ProtocolMajor}.{status.Ring.ProtocolMinor} (génération {status.Ring.WriterGeneration})");
        foreach (ReaderInfo reader in status.Ring.Readers.Where(x => x.IsActive))
        {
            string process = ProcessName(reader.ProcessId);
            sb.AppendLine(fr, $"  • Caméra chargée dans {process} (PID {reader.ProcessId}) — protocole {reader.ProtocolMajor}.{reader.ProtocolMinor}");
            if (reader.Status == ReaderStatus.IncompatibleVersion)
            {
                sb.AppendLine("    " + Strings.OldFilter(process).ToString().Replace("\n", "\n    ", StringComparison.Ordinal));
            }
            else if (reader.Status == ReaderStatus.InvalidHeader)
            {
                sb.AppendLine("    En-tête de la mémoire partagée refusé par le filtre : exportez le diagnostic.");
            }
        }

        if (status.Ring.ReaderOverflow)
        {
            sb.AppendLine("  • Plus de 16 lecteurs : nombre de lecteurs inconnu.");
        }

        sb.AppendLine();
        if (_filter is { } f)
        {
            sb.AppendLine(f.IsHealthy
                ? $"Caméra « ShareMyDesktop » enregistrée dans Windows (filtre {f.DllVersion})."
                : "La caméra « ShareMyDesktop » n'est pas (ou mal) enregistrée dans Windows : réinstallez ShareMyDesktop.");
        }

        if (_directShowCameras is { } cameras)
        {
            bool visible = cameras.Any(c => c.IsShareMyDesktop);
            sb.AppendLine(visible
                ? "Caméras vues par Teams et les navigateurs :"
                : "La caméra « ShareMyDesktop » n'est pas vue par Teams et les navigateurs. Caméras vues :");
            foreach (DirectShowCamera camera in cameras)
            {
                sb.AppendLine(fr, $"  • {camera.Name}{(camera.IsHardware ? " (webcam)" : camera.IsShareMyDesktop ? string.Empty : " (caméra logicielle)")}");
            }

            if (cameras.Count == 0)
            {
                sb.AppendLine("  • aucune");
            }
        }

        sb.AppendLine();
        sb.AppendLine("Si la caméra n'apparaît pas dans Teams : vérifiez Paramètres > Confidentialité > Caméra, puis redémarrez Teams.");
        sb.AppendLine("Si Teams affiche « diffusion en pause » : choisissez une source dans le menu de l'icône ShareMyDesktop.");
        _text.Text = sb.ToString();
    }

    private async Task ExportAsync()
    {
        try
        {
            BroadcastStatus status = _services.Broadcaster.GetStatus();
            IReadOnlyList<CameraDevice> webcams = await CameraEnumerator.GetCamerasAsync();
            var input = new DiagnosticInput(
                status.State.ToString(),
                status.LastError,
                status.Ring,
                FilterRegistrationProbe.Probe(),
                FilterRegistrationProbe.ListDirectShowCameras(),
                webcams.Select(w => w.Name).ToList(),
                MonitorEnumerator.GetMonitors(),
                AppPaths.SettingsFile,
                [AppPaths.Logs]);
            string path = await Task.Run(() => DiagnosticExporter.Export(input, AppPaths.Diagnostics));
            _services.Log.Info($"Diagnostic exported: {Path.GetFileName(path)}");
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
#pragma warning disable CA1031 // L'échec de l'export est montré à l'utilisateur.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _services.Log.Error("Diagnostic export failed", ex);
            MessageBox.Show(this, $"L'export du diagnostic a échoué : {ex.Message}", Strings.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Énumération DirectShow (une fois à l'ouverture) : null si l'interop COM échoue.
    private IReadOnlyList<DirectShowCamera>? ListDirectShowCamerasSafe()
    {
        try
        {
            return DirectShowDeviceLister.GetCameras();
        }
#pragma warning disable CA1031 // L'écran « État » reste utilisable sans cette liste.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _services.Log.Error("DirectShow camera enumeration failed", ex);
            return null;
        }
    }

    private static string ProcessName(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName + ".exe";
        }
        catch (ArgumentException)
        {
            return $"processus {pid}";
        }
        catch (InvalidOperationException)
        {
            return $"processus {pid}";
        }
    }
}
