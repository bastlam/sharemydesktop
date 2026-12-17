using System.Diagnostics;
using static ShareMyDesktop.Core.Platform.NativeMethods;

namespace ShareMyDesktop.Core.Platform;

// Combinaison de touches lue depuis les réglages, par exemple « Ctrl+Alt+Shift+S ».
public readonly record struct Hotkey(uint Modifiers, uint VirtualKey, string Text)
{
    private const uint ModAlt = 0x1;
    private const uint ModControl = 0x2;
    private const uint ModShift = 0x4;
    private const uint ModWin = 0x8;
    private const uint ModNoRepeat = 0x4000;

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        uint modifiers = ModNoRepeat;
        uint vk = 0;
        foreach (string part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL":
                    modifiers |= ModControl;
                    break;
                case "ALT":
                    modifiers |= ModAlt;
                    break;
                case "SHIFT" or "MAJ":
                    modifiers |= ModShift;
                    break;
                case "WIN":
                    modifiers |= ModWin;
                    break;
                case { Length: 1 } key when char.IsAsciiLetterOrDigit(key[0]):
                    vk = key[0];
                    break;
                case { Length: >= 2 } key when key[0] == 'F' && int.TryParse(key.AsSpan(1), out int f) && f is >= 1 and <= 24:
                    vk = (uint)(0x70 + f - 1);
                    break;
                default:
                    return false;
            }
        }

        // Une touche et au moins un modificateur (hors « sans répétition »).
        if (vk == 0 || (modifiers & ~ModNoRepeat) == 0)
        {
            return false;
        }

        hotkey = new Hotkey(modifiers, vk, text.Trim());
        return true;
    }
}

// Raccourci global d'arrêt : RegisterHotKey sur une fenêtre de messages, sur un fil dédié
// qui n'est pas celui de l'interface. Le rappel est appelé sur ce fil.
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x5344; // « SD »

    private readonly MessageWindow _window;
    private readonly Action<long> _onPressed;
    private bool _registered;

    // onPressed reçoit l'heure QPC de l'appui (mesure du délai de 200 ms dans le journal).
    public HotkeyService(Action<long> onPressed)
    {
        _onPressed = onPressed;
        _window = new MessageWindow("Hotkey", HandleMessage);
    }

    public Hotkey? Current { get; private set; }

    // Renvoie faux si la combinaison est déjà prise par une autre application.
    public bool Register(Hotkey hotkey)
    {
        return _window.Invoke(() =>
        {
            if (_registered)
            {
                UnregisterHotKey(_window.Handle, HotkeyId);
                _registered = false;
            }

            _registered = RegisterHotKey(_window.Handle, HotkeyId, hotkey.Modifiers, hotkey.VirtualKey);
            Current = _registered ? hotkey : null;
            return _registered;
        });
    }

    private bool HandleMessage(uint message, nint wParam, nint lParam)
    {
        if (message == WM_HOTKEY && (int)wParam == HotkeyId)
        {
            _onPressed(Stopwatch.GetTimestamp());
            return true;
        }

        return false;
    }

    public void Dispose()
    {
        if (_registered)
        {
            _window.Invoke(() => UnregisterHotKey(_window.Handle, HotkeyId));
        }

        _window.Dispose();
    }
}
