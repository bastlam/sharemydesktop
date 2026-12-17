using static ShareMyDesktop.Core.Platform.NativeMethods;

namespace ShareMyDesktop.Core.Platform;

// Description d'un moniteur pour le menu « Mon écran ».
public sealed record MonitorInfo(int Index, string DeviceName, nint Handle, int Left, int Top, int Width, int Height, bool IsPrimary)
{
    public bool Contains(int x, int y) => x >= Left && x < Left + Width && y >= Top && y < Top + Height;

    // Libellé français affiché dans le menu.
    public string Label => $"Moniteur {Index} ({Width}×{Height}{(IsPrimary ? ", principal" : string.Empty)})";
}

// Liste des moniteurs par EnumDisplayMonitors. L'identifiant stable est le nom du
// périphérique (\\.\DISPLAY1) ; le HMONITOR est relu à chaque sélection.
public static unsafe class MonitorEnumerator
{
    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var handles = new List<nint>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            handles.Add(monitor);
            return true;
        }, 0);

        var raw = new List<(nint Handle, MonitorInfoEx Info, string Name)>();
        foreach (nint handle in handles)
        {
            var info = new MonitorInfoEx { Size = (uint)sizeof(MonitorInfoEx) };
            if (GetMonitorInfo(handle, ref info))
            {
                raw.Add((handle, info, new string(info.Device)));
            }
        }

        // Principal d'abord, puis de gauche à droite : numérotation stable et lisible.
        return raw
            .OrderByDescending(m => (m.Info.Flags & MONITORINFOF_PRIMARY) != 0)
            .ThenBy(m => m.Info.Monitor.Left)
            .ThenBy(m => m.Info.Monitor.Top)
            .Select((m, i) => new MonitorInfo(
                i + 1,
                m.Name,
                m.Handle,
                m.Info.Monitor.Left,
                m.Info.Monitor.Top,
                m.Info.Monitor.Right - m.Info.Monitor.Left,
                m.Info.Monitor.Bottom - m.Info.Monitor.Top,
                (m.Info.Flags & MONITORINFOF_PRIMARY) != 0))
            .ToList();
    }

    public static MonitorInfo? Find(string deviceName) =>
        GetMonitors().FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

    public static (int X, int Y)? CursorPosition() =>
        GetCursorPos(out Point p) ? (p.X, p.Y) : null;
}
