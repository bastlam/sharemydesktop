using System.ComponentModel;
using System.Diagnostics;
using ShareMyDesktop.Core.Logging;

namespace ShareMyDesktop.App.Tray;

// Ouvre la page « Barre des tâches » des Paramètres Windows (section des icônes de la zone de
// notification, où l'on épingle l'icône ShareMyDesktop).
public static class TaskbarSettings
{
    public const string Uri = "ms-settings:taskbar";

    public static void Open(FileLog log)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Uri) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            log.Warn($"Could not open the taskbar settings: {ex.Message}");
        }
    }
}
