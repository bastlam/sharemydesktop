using System.Runtime.InteropServices;
using ShareMyDesktop.Core.State;
using static ShareMyDesktop.Core.Platform.NativeMethods;

namespace ShareMyDesktop.Core.Platform;

// Traduit les signaux du système (tableau « Détection des ruptures ») en événements
// de la machine à états. Une fenêtre cachée sur un fil dédié sert de récepteur.
public sealed class SessionWatcher : IDisposable
{
    private readonly MessageWindow _window;

    public SessionWatcher()
    {
        _window = new MessageWindow(
            "SessionWatcher",
            HandleMessage,
            onCreated: hwnd => WTSRegisterSessionNotification(hwnd, NOTIFY_FOR_THIS_SESSION),
            onDestroying: hwnd => WTSUnRegisterSessionNotification(hwnd));
    }

    // Événement de session, de bureau sécurisé ou de veille.
    public event Action<BroadcastEvent>? EventRaised;

    // Configuration des écrans changée : il faut vérifier que le moniteur capturé existe encore.
    public event Action? DisplayChanged;

    // Traduction pure d'un message Windows (testée par SessionWatcherTests).
    public static BroadcastEvent? Translate(uint message, nint wParam)
    {
        int code = (int)wParam;
        return message switch
        {
            WM_WTSSESSION_CHANGE => code switch
            {
                WTS_SESSION_LOCK => new BroadcastEvent.SessionLocked(),
                WTS_SESSION_UNLOCK => new BroadcastEvent.SessionUnlocked(),
                WTS_CONSOLE_DISCONNECT or WTS_REMOTE_CONNECT => new BroadcastEvent.SessionLocked(),
                _ => null,
            },
            WM_POWERBROADCAST => code switch
            {
                PBT_APMSUSPEND => new BroadcastEvent.Suspended(),
                PBT_APMRESUMEAUTOMATIC or PBT_APMRESUMESUSPEND => new BroadcastEvent.Resumed(),
                _ => null,
            },
            _ => null,
        };
    }

    private bool HandleMessage(uint message, nint wParam, nint lParam)
    {
        if (message == WM_DISPLAYCHANGE)
        {
            DisplayChanged?.Invoke();
            return false;
        }

        BroadcastEvent? evt = Translate(message, wParam);
        if (evt is null)
        {
            return false;
        }

        EventRaised?.Invoke(evt);
        return true;
    }

    public void Dispose() => _window.Dispose();
}

// Détection du bureau sécurisé (invite UAC, écran de verrouillage) : le bureau d'entrée
// n'est plus « Default », ou on ne peut pas l'ouvrir.
public static unsafe class SecureDesktopProbe
{
    // Session verrouillée ? (WTSINFOEXW niveau 1 : SessionFlags à l'octet 12.)
    // Sert à distinguer l'écran de verrouillage d'une invite UAC : les deux sont le bureau
    // « Winlogon », et la sonde peut passer avant le message WTS_SESSION_LOCK.
    public static bool IsSessionLocked()
    {
        if (!WTSQuerySessionInformation(0, WTS_CURRENT_SESSION, WTSSessionInfoEx, out nint buffer, out uint bytes) || buffer == 0)
        {
            return false;
        }

        try
        {
            return bytes >= 16
                && Marshal.ReadInt32(buffer, 0) == 1
                && Marshal.ReadInt32(buffer, 12) == WTS_SESSIONSTATE_LOCK;
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    public static bool IsSecureDesktopActive()
    {
        nint desktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
        if (desktop == 0)
        {
            return true;
        }

        try
        {
            char* name = stackalloc char[256];
            if (!GetUserObjectInformation(desktop, UOI_NAME, name, 256 * sizeof(char), out _))
            {
                return true;
            }

            return !string.Equals(new string(name), "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }
}
